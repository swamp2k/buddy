using Windows.Media.Control;

namespace DesktopBuddy.Context;

public enum MediaForegroundRelevance { Unknown, Foreground, Background }

public sealed record MediaSessionSnapshot(
    bool IsAvailable, bool IsInitialized, int SessionCount, bool CurrentSessionAvailable,
    string? CurrentSourceIdentifier, MediaPlaybackStatus CurrentPlayback,
    bool AnyPlaying, bool AnyPaused, MediaForegroundRelevance ForegroundRelevance,
    DateTimeOffset LastChanged, string? Error, string? Reason)
{
    public static MediaSessionSnapshot Unavailable(string? reason = null) => new(false, false, 0, false, null, MediaPlaybackStatus.Unavailable, false, false, MediaForegroundRelevance.Unknown, DateTimeOffset.UtcNow, null, reason);
}

public interface IMediaSessionProvider : IDisposable { MediaSessionSnapshot GetSnapshot(); }
public interface IRefreshableMediaSessionProvider { void Refresh(); }

public sealed record MediaSessionInfo(string? SourceIdentifier, MediaPlaybackStatus Playback);

public static class MediaSessionSelection
{
    public static MediaSessionInfo? Select(MediaSessionInfo? current, IReadOnlyList<MediaSessionInfo> all, Func<MediaSessionInfo, bool>? foregroundMatch = null)
    {
        foregroundMatch ??= _ => false;
        return new[] { current?.Playback == MediaPlaybackStatus.Playing ? current : null,
            all.FirstOrDefault(x => x.Playback == MediaPlaybackStatus.Playing && foregroundMatch(x)),
            all.FirstOrDefault(x => x.Playback == MediaPlaybackStatus.Playing),
            current?.Playback == MediaPlaybackStatus.Paused ? current : null,
            all.FirstOrDefault(x => x.Playback == MediaPlaybackStatus.Paused),
            current?.Playback == MediaPlaybackStatus.Stopped ? current : null,
            all.FirstOrDefault(x => x.Playback == MediaPlaybackStatus.Stopped) }.FirstOrDefault(x => x is not null);
    }
}

public interface IMediaSessionWinRtAdapter : IAsyncDisposable
{
    event Action? StateChanged;
    Task InitializeAsync(CancellationToken cancellationToken);
    IReadOnlyList<MediaSessionInfo> GetSessions();
    MediaSessionInfo? GetCurrentSession();
}

public sealed class WindowsMediaSessionProvider : IMediaSessionProvider, IRefreshableMediaSessionProvider
{
    private readonly object _gate = new();
    private readonly IMediaSessionWinRtAdapter _adapter;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _operations = new(1, 1);
    private readonly System.Threading.Timer _timer;
    private readonly Action _stateChangedHandler;
    private readonly TimeSpan _retryDelay;
    private readonly bool _debug;
    private MediaSessionSnapshot _snapshot = MediaSessionSnapshot.Unavailable("initializing");
    private int _ready;
    private int _initializing;
    private int _disposed;
    private DateTimeOffset _nextInitializationAttempt = DateTimeOffset.UtcNow;
    private Func<MediaSessionInfo, bool>? _foregroundMatcher;
    public WindowsMediaSessionProvider(IMediaSessionWinRtAdapter? adapter = null, bool debug = false, TimeSpan? reconciliationInterval = null, TimeSpan? retryDelay = null)
    {
        _adapter = adapter ?? new WindowsMediaSessionWinRtAdapter(); _debug = debug || string.Equals(Environment.GetEnvironmentVariable("BUDDY_MEDIA_DEBUG"), "1", StringComparison.Ordinal);
        _retryDelay = retryDelay ?? TimeSpan.FromSeconds(15);
        _stateChangedHandler = () => { try { Reconcile(); } catch { } };
        _adapter.StateChanged += _stateChangedHandler;
        _timer = new System.Threading.Timer(_ => Tick(), null, TimeSpan.Zero, reconciliationInterval ?? TimeSpan.FromSeconds(10));
    }
    public MediaSessionSnapshot GetSnapshot() { lock (_gate) return _snapshot; }
    public void Refresh() => Tick();
    /// Supplies the caller's foreground context matcher for session relevance and reconciliation.
    public void SetForegroundContext(Func<MediaSessionInfo, bool>? matcher) { lock (_gate) _foregroundMatcher = matcher; Reconcile(); }
    private void Tick()
    {
        if (Volatile.Read(ref _disposed) != 0 || _stop.IsCancellationRequested) return;
        if (Volatile.Read(ref _ready) != 0) { Reconcile(); return; }
        if (DateTimeOffset.UtcNow >= _nextInitializationAttempt) StartInitialization();
    }
    private void StartInitialization()
    {
        if (Interlocked.CompareExchange(ref _initializing, 1, 0) != 0 || Volatile.Read(ref _disposed) != 0) return;
        _ = InitializeAsync();
    }
    private async Task InitializeAsync()
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        await _operations.WaitAsync().ConfigureAwait(false);
        try
        {
            await _adapter.InitializeAsync(_stop.Token).ConfigureAwait(false);
            if (Volatile.Read(ref _disposed) == 0) { Volatile.Write(ref _ready, 1); ReconcileLocked(); }
        }
        catch (Exception e)
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                Volatile.Write(ref _ready, 0);
                _nextInitializationAttempt = DateTimeOffset.UtcNow + _retryDelay;
                Set(MediaSessionSnapshot.Unavailable("request_async_failed") with { Error = e.GetType().Name });
            }
        }
        finally { Interlocked.Exchange(ref _initializing, 0); }
        _operations.Release();
    }
    private void Reconcile()
    {
        if (!_operations.Wait(0)) return;
        try { ReconcileLocked(); } finally { _operations.Release(); }
    }
    private void ReconcileLocked()
    {
        if (_stop.IsCancellationRequested || Volatile.Read(ref _disposed) != 0 || Volatile.Read(ref _ready) == 0) return;
        try
        {
            var sessions = _adapter.GetSessions() ?? Array.Empty<MediaSessionInfo>(); var current = _adapter.GetCurrentSession();
            var playing = sessions.Any(x => x.Playback == MediaPlaybackStatus.Playing); var paused = sessions.Any(x => x.Playback == MediaPlaybackStatus.Paused);
            Func<MediaSessionInfo, bool>? matcher; lock (_gate) matcher = _foregroundMatcher;
            var selected = MediaSessionSelection.Select(current, sessions, matcher);
            var relevance = matcher is null || selected is null ? MediaForegroundRelevance.Unknown : matcher(selected) ? MediaForegroundRelevance.Foreground : MediaForegroundRelevance.Background;
            var next = new MediaSessionSnapshot(true, true, sessions.Count, current is not null, selected?.SourceIdentifier, selected?.Playback ?? (sessions.Count == 0 ? MediaPlaybackStatus.NoSession : MediaPlaybackStatus.Unknown), playing, paused, relevance, DateTimeOffset.UtcNow, null, "reconciled");
            Set(next);
        }
        catch (Exception e)
        {
            if (Volatile.Read(ref _disposed) != 0) return;
            Volatile.Write(ref _ready, 0);
            _nextInitializationAttempt = DateTimeOffset.UtcNow + _retryDelay;
            Set(MediaSessionSnapshot.Unavailable("reconcile_failed") with { Error = e.GetType().Name });
        }
    }
    private void Set(MediaSessionSnapshot next)
    {
        MediaSessionSnapshot old;
        lock (_gate)
        {
            old = _snapshot;
            if (old with { LastChanged = next.LastChanged } == next) return;
            _snapshot = next;
        }
        if (_debug) Godot.GD.Print($"BUDDY_MEDIA_PROVIDER state={next.Reason} playback={next.CurrentPlayback} count={next.SessionCount}");
    }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel(); _timer.Dispose();
        _operations.Wait();
        try { _adapter.StateChanged -= _stateChangedHandler; _adapter.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        // A queued timer callback can observe disposal just after Timer.Dispose().
        // Retain these small synchronization objects so that callback can safely return.
        finally { _operations.Release(); }
    }
}

public sealed class SimulatedMediaSessionProvider : IMediaSessionProvider
{
    public MediaSessionSnapshot Snapshot { get; set; } = MediaSessionSnapshot.Unavailable("simulated");
    public MediaSessionSnapshot GetSnapshot() => Snapshot;
    public void Dispose() { }
}

public sealed class UnavailableMediaSessionProvider : IMediaSessionProvider
{
    public MediaSessionSnapshot GetSnapshot() => MediaSessionSnapshot.Unavailable("platform_unavailable");
    public void Dispose() { }
}

internal sealed class WindowsMediaSessionWinRtAdapter : IMediaSessionWinRtAdapter
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSessionManager, SessionsChangedEventArgs>? _sessionsHandler;
    private Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSessionManager, CurrentSessionChangedEventArgs>? _currentHandler;
    private readonly Dictionary<GlobalSystemMediaTransportControlsSession, Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs>> _sessionHandlers = new(ReferenceEqualityComparer.Instance);
    private readonly object _stateGate = new();
    public event Action? StateChanged;
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await DisposeCore().ConfigureAwait(false);
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(cancellationToken).ConfigureAwait(false);
            _manager = manager;
            _sessionsHandler = (_, _) => { try { RebuildSubscriptions(); } catch { } };
            _currentHandler = (_, _) => { try { StateChanged?.Invoke(); } catch { } };
            manager.SessionsChanged += _sessionsHandler; manager.CurrentSessionChanged += _currentHandler; RebuildSubscriptions();
        }
        finally { _gate.Release(); }
    }
    public IReadOnlyList<MediaSessionInfo> GetSessions() => Query(false);
    public MediaSessionInfo? GetCurrentSession() => Query(true).FirstOrDefault();
    private List<MediaSessionInfo> Query(bool current)
    {
        lock (_stateGate) { if (_manager is null) return new(); var value = current ? _manager.GetCurrentSession() : null; if (current) { var info = value is null ? null : Map(value); return info is null ? new List<MediaSessionInfo>() : new[] { info }.ToList(); }
            return _manager.GetSessions().Select(Map).Where(x => x is not null).Cast<MediaSessionInfo>().ToList(); }
    }
    private static MediaSessionInfo? Map(GlobalSystemMediaTransportControlsSession session)
    {
        var id = session.SourceAppUserModelId; var status = session.GetPlaybackInfo().PlaybackStatus.ToString();
        return new(id, MapPlaybackStatus(status));
    }
    internal static MediaPlaybackStatus MapPlaybackStatus(string? status) => status?.Trim().ToLowerInvariant() switch
    {
        "closed" or "stopped" => MediaPlaybackStatus.Stopped,
        "paused" => MediaPlaybackStatus.Paused,
        "playing" => MediaPlaybackStatus.Playing,
        "opened" or "changing" => MediaPlaybackStatus.Unknown,
        _ => MediaPlaybackStatus.Unknown
    };
    private void RebuildSubscriptions()
    { lock (_stateGate) { if (_manager is null) return; var live = _manager.GetSessions().ToList(); foreach (var old in _sessionHandlers.Keys.Where(x => !live.Contains(x, ReferenceEqualityComparer.Instance)).ToList()) { old.PlaybackInfoChanged -= _sessionHandlers[old]; _sessionHandlers.Remove(old); } foreach (var session in live) if (!_sessionHandlers.ContainsKey(session)) { Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> h = (_, _) => { try { StateChanged?.Invoke(); } catch { } }; _sessionHandlers[session] = h; session.PlaybackInfoChanged += h; } }
      try { StateChanged?.Invoke(); } catch { } }
    public async ValueTask DisposeAsync() { await _gate.WaitAsync().ConfigureAwait(false); try { await DisposeCore().ConfigureAwait(false); } finally { _gate.Release(); } }
    private ValueTask DisposeCore() { lock (_stateGate) { if (_manager is not null) { if (_sessionsHandler is not null) _manager.SessionsChanged -= _sessionsHandler; if (_currentHandler is not null) _manager.CurrentSessionChanged -= _currentHandler; foreach (var pair in _sessionHandlers.ToList()) pair.Key.PlaybackInfoChanged -= pair.Value; _sessionHandlers.Clear(); _manager = null; _sessionsHandler = null; _currentHandler = null; } } return ValueTask.CompletedTask; }
}
