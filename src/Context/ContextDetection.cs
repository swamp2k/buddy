using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopBuddy.Autonomy;
using Godot;

namespace DesktopBuddy.Context;

public enum MediaPlaybackStatus { Unavailable, NoSession, Stopped, Paused, Playing, Unknown }
public enum ContextSignalProviderStatus { Available, Partial, Unavailable, Failed }
public enum ContextChangeSource { Automatic, Manual, Startup }
public enum ContextSelectionMode { Automatic, Manual }

public sealed record ContextSnapshot(
    DateTimeOffset Timestamp, bool ForegroundWindowAvailable, int? ForegroundProcessId,
    string? ForegroundProcessName, bool ForegroundIsBuddy, bool ForegroundIsDesktopShell,
    bool ForegroundIsFullscreen, int? ForegroundMonitorIndex, TimeSpan UserIdleDuration,
    bool RecentInputActive, float RecentInputActivityRatio, MediaPlaybackStatus MediaPlaybackStatus,
    string? MediaSourceIdentifier, bool MediaAppearsForegroundRelevant, DateTimeOffset LocalTime,
    bool IsConfiguredNightWindow, ContextSignalProviderStatus SignalProviderStatus, string? Diagnostic = null,
    ResolvedApplicationIdentity? ApplicationIdentity = null, ForegroundApplicationSnapshot? ForegroundApplication = null);

public interface IContextSignalProvider { ContextSnapshot Capture(); }

public sealed class ContextDetectionConfiguration
{
    [JsonPropertyName("poll_seconds")] public float PollSeconds { get; init; } = .5f;
    [JsonPropertyName("active_seconds")] public float ActiveSeconds { get; init; } = 3;
    [JsonPropertyName("recent_seconds")] public float RecentSeconds { get; init; } = 15;
    [JsonPropertyName("quiet_seconds")] public float QuietSeconds { get; init; } = 30;
    [JsonPropertyName("inactive_seconds")] public float InactiveSeconds { get; init; } = 120;
    [JsonPropertyName("night_start_hour")] public int NightStartHour { get; init; } = 23;
    [JsonPropertyName("night_end_hour")] public int NightEndHour { get; init; } = 7;
    [JsonPropertyName("fullscreen_tolerance_px")] public int FullscreenTolerancePx { get; init; } = 6;
    [JsonPropertyName("score_margin")] public float ScoreMargin { get; init; } = .12f;
    [JsonPropertyName("minimum_dwell_seconds")] public float MinimumDwellSeconds { get; init; } = 12;
    [JsonPropertyName("entry_hold_seconds")] public Dictionary<string, float> EntryHoldSeconds { get; init; } = new()
    { ["ambient"] = 5, ["focused"] = 2, ["gameplay"] = 3, ["media"] = 3, ["night"] = 30 };
    [JsonPropertyName("exit_hold_seconds")] public Dictionary<string, float> ExitHoldSeconds { get; init; } = new()
    { ["ambient"] = 3, ["focused"] = 4, ["gameplay"] = 5, ["media"] = 5, ["night"] = 15 };
    public static ContextDetectionConfiguration Load()
    {
        const string path = "res://config/context-detection.json";
        try { using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read); return JsonSerializer.Deserialize<ContextDetectionConfiguration>(file.GetAsText()) ?? new(); }
        catch (Exception e) { GD.PushWarning($"Context detection configuration unavailable; using defaults. {e.Message}"); return new(); }
    }
}

public sealed record ContextCandidate(BehaviourContextMode Context, float Score, float Confidence, IReadOnlyList<string> Reasons);
public sealed record ContextDecision(BehaviourContextMode Proposed, float Confidence, IReadOnlyList<ContextCandidate> Candidates, IReadOnlyList<string> Reasons);

public sealed class ContextDetector(ContextDetectionConfiguration configuration)
{
    public ContextDecision Evaluate(ContextSnapshot s)
    {
        var c = new List<ContextCandidate>();
        var active = s.UserIdleDuration.TotalSeconds < configuration.RecentSeconds && s.RecentInputActivityRatio >= .45f;
        var identity = s.ApplicationIdentity;
        var ignored = identity?.Category is ApplicationCategory.Buddy or ApplicationCategory.Desktop or ApplicationCategory.System || identity?.Tags?.Contains("ignore-context", StringComparer.OrdinalIgnoreCase) == true;
        var knownGame = !ignored && identity?.Category == ApplicationCategory.Game;
        var knownFocused = !ignored && identity?.Category == ApplicationCategory.FocusedWork;
        var knownMedia = !ignored && identity?.Category == ApplicationCategory.Media;
        Add(BehaviourContextMode.Ambient, (s.ForegroundIsDesktopShell || !s.ForegroundWindowAvailable ? .72f : .28f) + (!active ? .16f : 0), "fallback");
        Add(BehaviourContextMode.FocusedEnvironment, !ignored && !s.ForegroundIsBuddy && s.ForegroundWindowAvailable && !s.ForegroundIsFullscreen && active &&
            (s.MediaPlaybackStatus != MediaPlaybackStatus.Playing || !s.MediaAppearsForegroundRelevant) ? knownFocused ? .90f : .82f : .08f, knownFocused ? "known_focused_application" : "normal_foreground", "sustained_input");
        Add(BehaviourContextMode.ActiveGameplay, !ignored && (knownGame || s.ForegroundIsFullscreen && active) && (s.MediaPlaybackStatus != MediaPlaybackStatus.Playing || !s.MediaAppearsForegroundRelevant) ? knownGame ? .92f : .88f : .05f, knownGame ? "known_game" : "fullscreen", "sustained_input");
        var media = s.MediaPlaybackStatus == MediaPlaybackStatus.Playing && (s.MediaAppearsForegroundRelevant || s.UserIdleDuration.TotalSeconds >= configuration.QuietSeconds);
        Add(BehaviourContextMode.MediaWatching, media && !active ? .91f : media ? .60f : knownMedia ? .10f : .04f, "media_playing", s.ForegroundIsFullscreen ? "fullscreen" : "input_quiet");
        Add(BehaviourContextMode.SleepNight, s.IsConfiguredNightWindow && s.UserIdleDuration.TotalSeconds >= configuration.QuietSeconds && !active && !media ? .78f : .03f, "night_window", "low_activity");
        var ordered = c.OrderByDescending(x => x.Score).ThenBy(x => TieBreak(x.Context)).ToList();
        return new ContextDecision(ordered[0].Context, ordered[0].Confidence, ordered, ordered[0].Reasons);
        void Add(BehaviourContextMode mode, float score, params string[] reasons) => c.Add(new(mode, Mathf.Clamp(score, 0, 1), Mathf.Clamp(score, 0, 1), reasons));
    }
    private static int TieBreak(BehaviourContextMode x) => x switch { BehaviourContextMode.ActiveGameplay => 0, BehaviourContextMode.MediaWatching => 1, BehaviourContextMode.FocusedEnvironment => 2, BehaviourContextMode.SleepNight => 3, _ => 4 };
}

public sealed class ContextController
{
    private readonly ContextDetector _detector; private readonly ContextDetectionConfiguration _config; private readonly Action<BehaviourContextMode, ContextChangeSource> _apply;
    private BehaviourContextMode? _pending; private DateTimeOffset _pendingSince; private DateTimeOffset _appliedSince;
    public ContextSelectionMode SelectionMode { get; private set; } = ContextSelectionMode.Automatic;
    public BehaviourContextMode? ManualOverride { get; private set; }
    public BehaviourContextMode Applied { get; private set; } = BehaviourContextMode.Ambient;
    public ContextDecision? LastDecision { get; private set; }
    public ContextController(ContextDetectionConfiguration c, Action<BehaviourContextMode, ContextChangeSource> apply, BehaviourContextMode initial = BehaviourContextMode.Ambient) { _config=c; _detector=new(c); _apply=apply; Applied=initial; _appliedSince=DateTimeOffset.UtcNow; }
    public void SetManual(BehaviourContextMode mode) { SelectionMode=ContextSelectionMode.Manual; ManualOverride=mode; Apply(mode, ContextChangeSource.Manual, DateTimeOffset.UtcNow); }
    public void SetAutomatic() { SelectionMode=ContextSelectionMode.Automatic; ManualOverride=null; _pending=null; }
    public void Update(ContextSnapshot snapshot)
    {
        LastDecision = _detector.Evaluate(snapshot); if (SelectionMode == ContextSelectionMode.Manual) return;
        var proposed=LastDecision.Proposed; if (proposed == Applied) { _pending=null; return; }
        if (_pending != proposed) { _pending=proposed; _pendingSince=snapshot.Timestamp; return; }
        var hold=Math.Max(_config.EntryHoldSeconds.GetValueOrDefault(Key(proposed),3), _config.ExitHoldSeconds.GetValueOrDefault(Key(Applied),3)); var dwell=(snapshot.Timestamp-_appliedSince).TotalSeconds;
        var current=LastDecision.Candidates.First(x=>x.Context==Applied).Score;
        if ((snapshot.Timestamp-_pendingSince).TotalSeconds >= hold && dwell >= _config.MinimumDwellSeconds && LastDecision.Confidence >= current + _config.ScoreMargin) Apply(proposed, ContextChangeSource.Automatic, snapshot.Timestamp);
    }
    private void Apply(BehaviourContextMode mode, ContextChangeSource source, DateTimeOffset now) { var old=Applied; Applied=mode; _appliedSince=now; _pending=null; _apply(mode,source); GD.Print($"BUDDY_CONTEXT_APPLIED old={old} new={mode} source={source}"); }
    private static string Key(BehaviourContextMode x) => x switch { BehaviourContextMode.FocusedEnvironment=>"focused", BehaviourContextMode.ActiveGameplay=>"gameplay", BehaviourContextMode.MediaWatching=>"media", BehaviourContextMode.SleepNight=>"night", _=>"ambient" };
}

public sealed class SimulatedContextSignalProvider : IContextSignalProvider
{
    public ContextSnapshot Snapshot { get; set; } = Default(); public ContextSnapshot Capture() => Snapshot with { Timestamp=DateTimeOffset.UtcNow };
    public static ContextSnapshot Default() => new(DateTimeOffset.UtcNow,false,null,null,false,true,false,null,TimeSpan.FromSeconds(30),false,0,MediaPlaybackStatus.NoSession,null,false,DateTimeOffset.Now,false,ContextSignalProviderStatus.Available);
}
public sealed class NullContextSignalProvider : IContextSignalProvider { public ContextSnapshot Capture() => SimulatedContextSignalProvider.Default() with { SignalProviderStatus=ContextSignalProviderStatus.Unavailable, Diagnostic="platform unavailable" }; }

public sealed class WindowsContextSignalProvider : IContextSignalProvider, IDisposable
{
    private readonly ContextDetectionConfiguration _c; private readonly Queue<(DateTimeOffset time,bool active)> _samples=new(); private readonly uint _ownPid=(uint)System.Environment.ProcessId; private readonly IMediaSessionProvider _media; private readonly ForegroundIdentityController _applications; private readonly BoundedMetadataCache<(string? product, string? description, string? company, string? path)> _metadata = new(96); private string? _lastForegroundMediaName = "\0";
    public WindowsContextSignalProvider(ContextDetectionConfiguration c, IMediaSessionProvider? media = null, ApplicationProfileRepository? profiles = null) { _c=c; _media=media ?? (OperatingSystem.IsWindows() ? new WindowsMediaSessionProvider() : new UnavailableMediaSessionProvider()); Profiles = profiles ?? ApplicationProfileRepository.LoadFromGodot(); _applications = new ForegroundIdentityController(Profiles.Profiles, stableHold: Profiles.ForegroundHold); }
    public MediaSessionSnapshot MediaSnapshot => _media.GetSnapshot();
    public ApplicationProfileRepository Profiles { get; }
    public ForegroundIdentityController ApplicationController => _applications;
    public IdentitySemanticEvent? LastApplicationEvent { get; private set; }
    public void RefreshMedia() { if (_media is IRefreshableMediaSessionProvider refreshable) refreshable.Refresh(); }
    public void Dispose() => _media.Dispose();
    public ContextSnapshot Capture()
    {
        if (!OperatingSystem.IsWindows()) return new NullContextSignalProvider().Capture(); var now=DateTimeOffset.Now;
        try { var hwnd=GetForegroundWindow(); var ok=hwnd!=0 && IsWindow(hwnd) && !IsIconic(hwnd); uint pid=0; if(ok) GetWindowThreadProcessId(hwnd,out pid); var buddy=pid==_ownPid;
            var raw = ResolveForeground(now, hwnd, ok, pid, buddy); var name = raw.ProcessFileName;
            var idle=Idle(); var recent=idle.TotalSeconds<_c.RecentSeconds; _samples.Enqueue((now,recent)); while(_samples.Count>0&&(now-_samples.Peek().time).TotalSeconds>30)_samples.Dequeue(); var ratio=_samples.Count==0?0:_samples.Count(x=>x.active)/(float)_samples.Count;
            var shell=raw.IsDesktopShell; int? monitor = null; var full=ok&&!buddy&&IsFullscreen(hwnd,_c.FullscreenTolerancePx,out monitor); raw = raw with { IsFullscreen = full };
            LastApplicationEvent = _applications.Update(raw); var identity = _applications.Current; raw = raw with { ExecutablePath = null };
            var night=now.Hour>=_c.NightStartHour||now.Hour<_c.NightEndHour;
            if (_media is WindowsMediaSessionProvider liveMedia && !string.Equals(_lastForegroundMediaName, name, StringComparison.OrdinalIgnoreCase))
            {
                _lastForegroundMediaName = name;
                liveMedia.SetForegroundContext(session => SourceMatchesForeground(session.SourceIdentifier, name));
            }
            var media = _media.GetSnapshot(); var relevance = ResolveRelevance(media, full, idle.TotalSeconds < _c.ActiveSeconds);
            return new(now,ok,pid==0?null:(int)pid,name,buddy,shell,full,monitor,idle,idle.TotalSeconds<_c.ActiveSeconds,ratio,media.CurrentPlayback,media.CurrentSourceIdentifier,relevance,now,night,media.IsAvailable ? ContextSignalProviderStatus.Available : ContextSignalProviderStatus.Partial,media.Error,identity,raw); }
        catch(Exception e) { return new NullContextSignalProvider().Capture() with { SignalProviderStatus=ContextSignalProviderStatus.Failed, Diagnostic=e.GetType().Name }; }
    }
    private static bool ResolveRelevance(MediaSessionSnapshot media, bool fullscreen, bool active)
    {
        if (media.CurrentPlayback != MediaPlaybackStatus.Playing) return false;
        return media.ForegroundRelevance == MediaForegroundRelevance.Foreground && (!active || fullscreen);
    }
    private ForegroundApplicationSnapshot ResolveForeground(DateTimeOffset now, nint hwnd, bool available, uint pid, bool buddy)
    {
        if (!available || pid == 0) return ForegroundApplicationSnapshot.Empty(now) with { WindowHandle = hwnd, ResolutionStatus = "no_foreground_window" };
        string? processName = null, path = null, product = null, description = null, company = null, error = null; DateTime? started = null;
        try
        {
            using var process = Process.GetProcessById((int)pid); processName = process.ProcessName; started = process.StartTime;
            var key = $"{pid}:{started?.Ticks.ToString() ?? "unknown"}";
            if (!_metadata.TryGet(key, out var cached))
            {
                try { path = process.MainModule?.FileName; if (!string.IsNullOrWhiteSpace(path)) { var info = FileVersionInfo.GetVersionInfo(path); product = info.ProductName; description = info.FileDescription; company = info.CompanyName; } }
                catch (Exception e) { error = e.GetType().Name; }
                cached = (product, description, company, path); _metadata.Set(key, cached);
            }
            else (product, description, company, path) = cached;
        }
        catch (Exception e) { error = e.GetType().Name; }
        var fileName = buddy ? "DesktopBuddy" : !string.IsNullOrWhiteSpace(path) ? Path.GetFileName(path) : processName;
        var shell = string.Equals(processName, "explorer", StringComparison.OrdinalIgnoreCase);
        return new ForegroundApplicationSnapshot(now, hwnd, (int)pid, null, fileName, TryGetApplicationUserModelId((int)pid), product, description, WindowClass(hwnd), company, false, buddy, shell, false, error is null ? "resolved" : "partial", error, path);
    }
    private static string? WindowClass(nint hwnd) { var value = new System.Text.StringBuilder(256); return GetClassName(hwnd, value, value.Capacity) > 0 ? value.ToString() : null; }
    private static string? TryGetApplicationUserModelId(int pid)
    {
        try { using var process = Process.GetProcessById(pid); uint length = 0; var first = GetApplicationUserModelId(process.Handle, ref length, null); if (length < 2) return null; var value = new System.Text.StringBuilder((int)length); return GetApplicationUserModelId(process.Handle, ref length, value) == 0 ? value.ToString() : null; } catch { return null; }
    }
    private static bool SourceMatchesForeground(string? source, string? foreground)
    {
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(foreground)) return false;
        var sourceId = source.Replace(".exe", "", StringComparison.OrdinalIgnoreCase).Trim();
        var foregroundId = foreground.Replace(".exe", "", StringComparison.OrdinalIgnoreCase).Trim();
        return sourceId.Equals(foregroundId, StringComparison.OrdinalIgnoreCase) ||
            sourceId.Contains(foregroundId, StringComparison.OrdinalIgnoreCase) ||
            foregroundId.Contains(sourceId, StringComparison.OrdinalIgnoreCase);
    }
    private static TimeSpan Idle(){ var info=new LASTINPUTINFO{cbSize=(uint)Marshal.SizeOf<LASTINPUTINFO>()}; if(!GetLastInputInfo(ref info)) return TimeSpan.Zero; var now=unchecked((uint)System.Environment.TickCount); return TimeSpan.FromMilliseconds(unchecked(now-info.dwTime)); }
    private static bool IsFullscreen(nint hwnd,int tolerance,out int? monitorIndex) { monitorIndex=null; if(!TryBounds(hwnd,out var r))return false; var mi=new MONITORINFO { cbSize=Marshal.SizeOf<MONITORINFO>() }; if(!GetMonitorInfo(MonitorFromWindow(hwnd,2),ref mi))return false; var m=mi.rcMonitor; return Math.Abs(r.Left-m.Left)<=tolerance&&Math.Abs(r.Top-m.Top)<=tolerance&&Math.Abs(r.Right-m.Right)<=tolerance&&Math.Abs(r.Bottom-m.Bottom)<=tolerance; }
    private static bool TryBounds(nint hwnd,out RECT r){ r=default; if(DwmGetWindowAttribute(hwnd,9,out r,Marshal.SizeOf<RECT>())==0)return true; return GetWindowRect(hwnd,out r); }
    [StructLayout(LayoutKind.Sequential)] private struct LASTINPUTINFO { public uint cbSize,dwTime; } [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left,Top,Right,Bottom; } [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor,rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow(); [DllImport("user32.dll")] private static extern bool IsWindow(nint h); [DllImport("user32.dll")] private static extern bool IsIconic(nint h); [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint h,out uint p); [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO i); [DllImport("user32.dll")] private static extern bool GetWindowRect(nint h,out RECT r); [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint h,uint f); [DllImport("user32.dll",CharSet=CharSet.Auto)] private static extern bool GetMonitorInfo(nint h,ref MONITORINFO i); [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(nint h,System.Text.StringBuilder value,int max); [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern int GetApplicationUserModelId(nint process, ref uint length, System.Text.StringBuilder? value); [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint h,int a,out RECT r,int s);
}
