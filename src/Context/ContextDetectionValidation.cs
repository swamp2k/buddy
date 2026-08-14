using DesktopBuddy.Autonomy;

namespace DesktopBuddy.Context;

public static class ContextDetectionValidation
{
    public static int Validate()
    {
        var checks = ValidateContextScoring();
        checks += ValidateMediaProvider();
        checks += ApplicationIdentityValidation.Validate();
        return checks;
    }

    private static int ValidateContextScoring()
    {
        var cfg = TestConfiguration();
        var applied = BehaviourContextMode.Ambient;
        var controller = new ContextController(cfg, (mode, _) => applied = mode);
        ContextSnapshot Snapshot(bool fullscreen = false, float activity = .8f, MediaPlaybackStatus media = MediaPlaybackStatus.NoSession, bool relevant = false, bool night = false, double idle = 1, bool desktop = false, ResolvedApplicationIdentity? application = null) =>
            new(DateTimeOffset.UtcNow.AddSeconds(20), !desktop, 17, "safe", false, desktop, fullscreen, 0, TimeSpan.FromSeconds(idle), idle < 3, activity, media, null, relevant, DateTimeOffset.Now, night, ContextSignalProviderStatus.Available, ApplicationIdentity: application);

        controller.Update(Snapshot()); controller.Update(Snapshot()); Require(applied == BehaviourContextMode.FocusedEnvironment, "Focused work was not selected.");
        controller.Update(Snapshot(true, .9f)); controller.Update(Snapshot(true, .9f)); Require(applied == BehaviourContextMode.ActiveGameplay, "Fullscreen input was not gameplay.");
        controller.Update(Snapshot(true, .9f, MediaPlaybackStatus.Playing, false)); controller.Update(Snapshot(true, .9f, MediaPlaybackStatus.Playing, false)); Require(applied == BehaviourContextMode.ActiveGameplay, "Background media suppressed fullscreen gameplay.");
        controller.Update(Snapshot(true, .1f, MediaPlaybackStatus.Playing, true, false, 40)); controller.Update(Snapshot(true, .1f, MediaPlaybackStatus.Playing, true, false, 40)); Require(applied == BehaviourContextMode.MediaWatching, "Fullscreen media was not media watching.");
        controller.Update(Snapshot(true, .1f, MediaPlaybackStatus.Paused, true, false, 40)); controller.Update(Snapshot(true, .1f, MediaPlaybackStatus.Paused, true, false, 40)); Require(applied != BehaviourContextMode.MediaWatching, "Paused media did not exit Media Watching through hysteresis.");
        controller.SetManual(BehaviourContextMode.SleepNight); controller.Update(Snapshot()); Require(applied == BehaviourContextMode.SleepNight, "Manual override did not win.");
        controller.SetAutomatic(); controller.Update(Snapshot(false, .9f, MediaPlaybackStatus.Playing, false)); controller.Update(Snapshot(false, .9f, MediaPlaybackStatus.Playing, false)); Require(applied == BehaviourContextMode.FocusedEnvironment, "Background media overrode active work.");
        var game = new ResolvedApplicationIdentity("game", "Game", ApplicationMatchKind.ProcessFileName, 500, null, ForegroundApplicationSnapshot.Empty(), false, ApplicationCategory.Game, ["game"], 1, "test");
        controller.Update(Snapshot(application:game)); controller.Update(Snapshot(application:game)); Require(applied == BehaviourContextMode.ActiveGameplay, "Known windowed game was not gameplay.");
        var work = new ResolvedApplicationIdentity("work", "Work", ApplicationMatchKind.ProcessFileName, 500, null, ForegroundApplicationSnapshot.Empty(), false, ApplicationCategory.FocusedWork, ["editor"], 1, "test");
        controller.Update(Snapshot(application:work)); controller.Update(Snapshot(application:work)); Require(applied == BehaviourContextMode.FocusedEnvironment, "Known focused application was not focused.");
        var mediaApp = new ResolvedApplicationIdentity("media", "Media", ApplicationMatchKind.ProcessFileName, 500, null, ForegroundApplicationSnapshot.Empty(), false, ApplicationCategory.Media, ["media"], 1, "test");
        controller.Update(Snapshot(application:mediaApp)); controller.Update(Snapshot(application:mediaApp)); Require(applied != BehaviourContextMode.MediaWatching, "Media category without playback forced media watching.");
        controller.Update(Snapshot(false, 0, MediaPlaybackStatus.NoSession, false, true, 90)); controller.Update(Snapshot(false, 0, MediaPlaybackStatus.NoSession, false, true, 90)); Require(applied == BehaviourContextMode.SleepNight, "Night inactivity was not selected.");
        return 11;
    }

    private static int ValidateMediaProvider()
    {
        var adapter = new FakeMediaSessionAdapter { Sessions = [new("background", MediaPlaybackStatus.Playing)], Current = new("paused", MediaPlaybackStatus.Paused) };
        using var provider = new WindowsMediaSessionProvider(adapter, reconciliationInterval: TimeSpan.FromMilliseconds(10), retryDelay: TimeSpan.FromMilliseconds(10));
        Require(SpinWait.SpinUntil(() => provider.GetSnapshot().IsAvailable, 500), "Media provider did not initialize.");
        Require(provider.GetSnapshot().CurrentPlayback == MediaPlaybackStatus.Playing && provider.GetSnapshot().AnyPlaying, "Any playing session did not outrank a current paused session.");
        Require(adapter.SubscriberCount == 1, "Media provider created duplicate adapter subscriptions.");

        adapter.Sessions = []; adapter.Current = null; adapter.Raise();
        Require(provider.GetSnapshot().CurrentPlayback == MediaPlaybackStatus.NoSession && provider.GetSnapshot().SessionCount == 0, "Zero sessions did not map to NoSession.");
        adapter.Sessions = [new("current", MediaPlaybackStatus.Playing), new("other", MediaPlaybackStatus.Playing)]; adapter.Current = adapter.Sessions[0]; adapter.Raise();
        Require(provider.GetSnapshot().CurrentSourceIdentifier == "current", "Current playing session did not win selection.");
        adapter.Sessions = [new("stopped", MediaPlaybackStatus.Stopped)]; adapter.Current = new("current-stopped", MediaPlaybackStatus.Stopped); adapter.Raise();
        Require(provider.GetSnapshot().CurrentPlayback == MediaPlaybackStatus.Stopped, "Stopped session was not reconciled.");
        Require(MediaSessionSelection.Select(new("cur", MediaPlaybackStatus.Paused), [new("fg", MediaPlaybackStatus.Playing)], x => x.SourceIdentifier == "fg")?.SourceIdentifier == "fg", "Foreground playing priority failed.");
        Require(MediaSessionSelection.Select(new("cur", MediaPlaybackStatus.Paused), [new("other", MediaPlaybackStatus.Playing)])?.SourceIdentifier == "other", "Any playing priority failed.");
        Require(MediaSessionSelection.Select(new("cur", MediaPlaybackStatus.Paused), [])?.SourceIdentifier == "cur", "Current paused priority failed.");
        Require(MediaSessionSelection.Select(null, [new("stopped", MediaPlaybackStatus.Stopped)])?.Playback == MediaPlaybackStatus.Stopped, "Any stopped priority failed.");
        adapter.Sessions = [new("foreground", MediaPlaybackStatus.Paused), new("background", MediaPlaybackStatus.Playing)]; adapter.Current = adapter.Sessions[0];
        provider.SetForegroundContext(x => x.SourceIdentifier == "foreground");
        Require(provider.GetSnapshot().CurrentSourceIdentifier == "background" && provider.GetSnapshot().ForegroundRelevance == MediaForegroundRelevance.Background, "Background playing media was marked foreground because a paused session matched.");
        Require(WindowsMediaSessionWinRtAdapter.MapPlaybackStatus("Paused") == MediaPlaybackStatus.Paused && WindowsMediaSessionWinRtAdapter.MapPlaybackStatus("Stopped") == MediaPlaybackStatus.Stopped && WindowsMediaSessionWinRtAdapter.MapPlaybackStatus("Closed") == MediaPlaybackStatus.Stopped && WindowsMediaSessionWinRtAdapter.MapPlaybackStatus("Opened") == MediaPlaybackStatus.Unknown && WindowsMediaSessionWinRtAdapter.MapPlaybackStatus("Changing") == MediaPlaybackStatus.Unknown, "WinRT playback status mapping is incomplete.");

        adapter.ThrowOnQuery = true; adapter.Raise(); Require(provider.GetSnapshot().CurrentPlayback == MediaPlaybackStatus.Unavailable, "Query exceptions did not degrade to Unavailable.");
        adapter.ThrowOnQuery = false; Require(SpinWait.SpinUntil(() => provider.GetSnapshot().IsAvailable, 500), "Provider did not recover after a temporary query failure.");
        provider.Dispose(); var afterDispose = provider.GetSnapshot(); Require(adapter.SubscriberCount == 0, "Provider disposal retained adapter subscription."); adapter.Sessions = [new("late", MediaPlaybackStatus.Playing)]; adapter.Raise(); Require(provider.GetSnapshot() == afterDispose, "Disposed provider accepted a later callback.");

        var retryAdapter = new FakeMediaSessionAdapter { InitializationFailuresRemaining = 1 };
        using var retryProvider = new WindowsMediaSessionProvider(retryAdapter, reconciliationInterval: TimeSpan.FromMilliseconds(10), retryDelay: TimeSpan.FromMilliseconds(10));
        Require(SpinWait.SpinUntil(() => retryProvider.GetSnapshot().IsAvailable && retryAdapter.InitializeCalls >= 2, 500), "Provider did not retry a failed initialization.");
        return 10;
    }

    private static ContextDetectionConfiguration TestConfiguration() => new()
    {
        MinimumDwellSeconds = 0, ScoreMargin = .01f,
        EntryHoldSeconds = new() { ["ambient"] = 0, ["focused"] = 0, ["gameplay"] = 0, ["media"] = 0, ["night"] = 0 },
        ExitHoldSeconds = new() { ["ambient"] = 0, ["focused"] = 0, ["gameplay"] = 0, ["media"] = 0, ["night"] = 0 }
    };
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    private sealed class FakeMediaSessionAdapter : IMediaSessionWinRtAdapter
    {
        private Action? _stateChanged;
        public event Action? StateChanged { add => _stateChanged += value; remove => _stateChanged -= value; }
        public List<MediaSessionInfo> Sessions { get; set; } = [];
        public MediaSessionInfo? Current { get; set; }
        public int InitializationFailuresRemaining { get; set; }
        public int InitializeCalls { get; private set; }
        public bool ThrowOnQuery { get; set; }
        public int SubscriberCount => _stateChanged?.GetInvocationList().Length ?? 0;
        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            InitializeCalls++;
            if (InitializationFailuresRemaining-- > 0) return Task.FromException(new InvalidOperationException("fake initialization failure"));
            return Task.CompletedTask;
        }
        public IReadOnlyList<MediaSessionInfo> GetSessions() => ThrowOnQuery ? throw new InvalidOperationException("fake callback failure") : Sessions;
        public MediaSessionInfo? GetCurrentSession() => ThrowOnQuery ? throw new InvalidOperationException("fake callback failure") : Current;
        public void Raise() => _stateChanged?.Invoke();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
