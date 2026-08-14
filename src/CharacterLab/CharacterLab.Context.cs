using DesktopBuddy.Autonomy;
using DesktopBuddy.Context;
using Godot;
using System.Text.Json.Nodes;

namespace DesktopBuddy.CharacterLab;

public partial class CharacterLab
{
    private ContextController _contextController = null!;
    private IContextSignalProvider _contextSignals = null!;
    private SimulatedContextSignalProvider _simulatedContext = null!;
    private SimulatedMediaSessionProvider _simulatedMedia = null!;
    private WindowsContextSignalProvider? _realContext;
    private bool _usingRealMedia;
    private ApplicationProfileRepository _applicationProfiles = null!;
    private ForegroundIdentityController _simulatedApplications = null!;
    private ForegroundApplicationSnapshot _simulatedApplication = null!;
    private ForegroundApplicationSnapshot? _lastApplication;
    private Label _applicationReadout = null!;
    private OptionButton _profileCategory = null!;
    private Label _contextReadout = null!;
    private float _contextTimer;

    private void InitializeContextDiagnostics()
    {
        var config = ContextDetectionConfiguration.Load();
        _simulatedContext = new SimulatedContextSignalProvider();
        _simulatedMedia = new SimulatedMediaSessionProvider();
        _contextSignals = _simulatedContext;
        _applicationProfiles = ApplicationProfileRepository.LoadFromGodot();
        _simulatedApplications = new ForegroundIdentityController(_applicationProfiles.Profiles, stableHold: _applicationProfiles.ForegroundHold);
        _simulatedApplication = ForegroundApplicationSnapshot.Empty();
        _contextController = new ContextController(config, (mode, _) => _brain.Context = mode, _desktopSettings.Context);
        if (_desktopSettings.ContextSelection == ContextSelectionMode.Manual && _desktopSettings.ManualContext is { } manual)
            _contextController.SetManual(manual);
    }

    private Control BuildContextInspector()
    {
        var panel=MakePanel(PanelBackground,12); var margin=MakeMargin(16); panel.AddChild(margin); var stack=new VBoxContainer(); stack.AddThemeConstantOverride("separation",8); margin.AddChild(stack);
        stack.AddChild(MakeLabel("WINDOWS CONTEXT DIAGNOSTICS",11,Accent));
        stack.AddChild(MakeButton("Use Simulated Media", UseSimulatedMedia));
        stack.AddChild(MakeButton("Use Real Windows Media", UseRealMedia));
        stack.AddChild(MakeButton("Refresh Media", RefreshMedia));
        var buttons=new GridContainer{Columns=2};
        buttons.AddChild(MakeButton("Active Work",()=>SetScenario(false,.9f,MediaPlaybackStatus.NoSession,false,1,false)));
        buttons.AddChild(MakeButton("Fullscreen Game",()=>SetScenario(true,.9f,MediaPlaybackStatus.NoSession,false,1,false)));
        buttons.AddChild(MakeButton("Fullscreen Video",()=>SetScenario(true,.1f,MediaPlaybackStatus.Playing,true,40,false)));
        buttons.AddChild(MakeButton("Background Music",()=>SetScenario(false,.9f,MediaPlaybackStatus.Playing,false,1,false)));
        buttons.AddChild(MakeButton("Night Idle",()=>SetScenario(false,0,MediaPlaybackStatus.NoSession,false,90,true)));
        buttons.AddChild(MakeButton("Desktop Idle",()=>SetScenario(false,0,MediaPlaybackStatus.NoSession,false,45,false,true)));
        stack.AddChild(buttons);
        stack.AddChild(MakeLabel("APPLICATION IDENTITY", 10, Accent));
        var appButtons=new GridContainer{Columns=2};
        appButtons.AddChild(MakeButton("Unknown App",()=>SetApplicationScenario("unknown")));
        appButtons.AddChild(MakeButton("Known Work",()=>SetApplicationScenario("work")));
        appButtons.AddChild(MakeButton("Roblox",()=>SetApplicationScenario("roblox")));
        appButtons.AddChild(MakeButton("Buddy Window",()=>SetApplicationScenario("buddy")));
        appButtons.AddChild(MakeButton("Desktop Shell",()=>SetApplicationScenario("desktop")));
        stack.AddChild(appButtons);
        _profileCategory = new OptionButton(); foreach (var item in new[] { "Ignore", "Focused application", "Game", "Media application" }) _profileCategory.AddItem(item); _profileCategory.Select(2); stack.AddChild(_profileCategory);
        stack.AddChild(MakeButton("Create Profile From Current App", CreateProfileFromCurrentApplication));
        stack.AddChild(MakeButton("Reload Profiles", ReloadApplicationProfiles));
        _applicationReadout=MakeLabel("Application diagnostics unavailable.",10,TextMuted); _applicationReadout.AutowrapMode=TextServer.AutowrapMode.WordSmart; stack.AddChild(_applicationReadout);
        stack.AddChild(MakeButton("Automatic",()=>{_contextController.SetAutomatic(); PersistContext();}));
        stack.AddChild(MakeButton("Manual Ambient",()=>{_contextController.SetManual(BehaviourContextMode.Ambient); PersistContext();}));
        _contextReadout=MakeLabel("Waiting for context signals...",10,TextMuted); _contextReadout.AutowrapMode=TextServer.AutowrapMode.WordSmart; stack.AddChild(_contextReadout); return panel;
    }
    private void SetScenario(bool fullscreen,float ratio,MediaPlaybackStatus media,bool relevant,double idle,bool night,bool desktop=false)
    {
        _simulatedMedia.Snapshot = new MediaSessionSnapshot(true, true, media is MediaPlaybackStatus.NoSession or MediaPlaybackStatus.Unavailable ? 0 : 1,
            media is not (MediaPlaybackStatus.NoSession or MediaPlaybackStatus.Unavailable), media is MediaPlaybackStatus.NoSession or MediaPlaybackStatus.Unavailable ? null : "simulated",
            media, media == MediaPlaybackStatus.Playing, media == MediaPlaybackStatus.Paused,
            relevant ? MediaForegroundRelevance.Foreground : MediaForegroundRelevance.Background,
            DateTimeOffset.UtcNow, null, "scenario");
        _simulatedContext.Snapshot = SimulatedContextSignalProvider.Default() with { ForegroundWindowAvailable=!desktop, ForegroundIsDesktopShell=desktop, ForegroundIsFullscreen=fullscreen, RecentInputActivityRatio=ratio, UserIdleDuration=TimeSpan.FromSeconds(idle), MediaPlaybackStatus=media, MediaSourceIdentifier=_simulatedMedia.Snapshot.CurrentSourceIdentifier, MediaAppearsForegroundRelevant=relevant, IsConfiguredNightWindow=night };
    }
    private void SetApplicationScenario(string scenario)
    {
        var now=DateTimeOffset.UtcNow;
        _simulatedApplication = scenario switch
        {
            "work" => new(now, ProcessId: 77, ProcessFileName: "devenv.exe", ProductName: "Microsoft Visual Studio", ResolutionStatus: "simulated"),
            "roblox" => new(now, ProcessId: 88, ProcessFileName: "RobloxPlayerBeta.exe", ResolutionStatus: "simulated"),
            "buddy" => new(now, ProcessId: 99, ProcessFileName: "DesktopBuddy.exe", IsBuddyProcess: true, ResolutionStatus: "simulated"),
            "desktop" => new(now, ProcessId: 100, ProcessFileName: "explorer.exe", IsDesktopShell: true, ResolutionStatus: "simulated"),
            _ => new(now, ProcessId: 66, ProcessFileName: "UnconfiguredExample.exe", ResolutionStatus: "simulated")
        };
    }
    private void ReloadApplicationProfiles()
    {
        _applicationProfiles=ApplicationProfileRepository.LoadFromGodot(); _simulatedApplications=new ForegroundIdentityController(_applicationProfiles.Profiles,stableHold:_applicationProfiles.ForegroundHold);
        if (_usingRealMedia) UseRealMedia();
    }
    private void CreateProfileFromCurrentApplication()
    {
        var process=_lastApplication?.ProcessFileName; if (string.IsNullOrWhiteSpace(process)) { GD.PushWarning("No foreground process is available to save."); return; }
        var category=_profileCategory.Selected switch { 0 => ApplicationCategory.System, 1 => ApplicationCategory.FocusedWork, 2 => ApplicationCategory.Game, _ => ApplicationCategory.Media };
        var id="user-"+string.Concat(process.Where(char.IsLetterOrDigit)).ToLowerInvariant(); var path="user://application-profiles.user.json";
        try { JsonObject root; using (var input=Godot.FileAccess.Open(path,Godot.FileAccess.ModeFlags.Read)) root=JsonNode.Parse(input?.GetAsText() ?? "{}") as JsonObject ?? new JsonObject(); root["schema_version"]=1; var profiles=root["profiles"] as JsonArray ?? new JsonArray(); root["profiles"]=profiles; for(var i=profiles.Count-1;i>=0;i--) if (profiles[i]?["id"]?.GetValue<string>()==id) profiles.RemoveAt(i); profiles.Add(new JsonObject { ["id"]=id,["display_name"]=process,["category"]=category.ToString(),["tags"]=new JsonArray(category==ApplicationCategory.Game ? "game" : category==ApplicationCategory.System ? "ignore-context" : "user"),["matchers"]=new JsonArray(new JsonObject { ["process_name"]=process }),["context_hint"]=category==ApplicationCategory.Game ? "ActiveGameplay" : category==ApplicationCategory.FocusedWork ? "FocusedEnvironment" : category==ApplicationCategory.Media ? "MediaWatching" : "Ignore",["context_weight"]=0.9,["acknowledgement_enabled"]=false }); using var output=Godot.FileAccess.Open(path,Godot.FileAccess.ModeFlags.Write); output.StoreString(root.ToJsonString()); GD.Print($"BUDDY_APPLICATION_PROFILE_SAVED id={id} process={process}"); ReloadApplicationProfiles(); }
        catch(Exception e) { GD.PushWarning($"Could not save application profile: {e.GetType().Name}"); }
    }
    private void UseSimulatedMedia()
    {
        _realContext?.Dispose(); _realContext = null; _contextSignals = _simulatedContext; _usingRealMedia = false; RefreshMedia();
    }
    private void UseRealMedia()
    {
        _realContext?.Dispose();
        _realContext = OperatingSystem.IsWindows() ? new WindowsContextSignalProvider(ContextDetectionConfiguration.Load(), new WindowsMediaSessionProvider()) : null;
        _contextSignals = _realContext is not null ? _realContext : new NullContextSignalProvider(); _usingRealMedia = _realContext is not null; RefreshMedia();
    }
    private void RefreshMedia()
    {
        _realContext?.RefreshMedia();
        var snapshot = _usingRealMedia && _realContext is not null ? _realContext.MediaSnapshot : _simulatedMedia.GetSnapshot();
        GD.Print($"BUDDY_CONTEXT_MEDIA_REFRESH provider={(_usingRealMedia ? "real" : "simulated")} available={snapshot.IsAvailable} reason={snapshot.Reason ?? "none"}");
    }
    public override void _ExitTree()
    {
        _realContext?.Dispose();
        _simulatedMedia?.Dispose();
    }
    private void PersistContext(){_desktopSettings.ContextSelection=_contextController.SelectionMode;_desktopSettings.ManualContext=_contextController.ManualOverride;_desktopSettings.Context=_contextController.Applied;_desktopSettings.Save();}
    private void UpdateContextDiagnostics(float delta)
    {
        if(_contextController is null)return; _contextTimer-=delta; if(_contextTimer>0)return; _contextTimer=.5f; var s=_contextSignals.Capture(); if (!_usingRealMedia) { _simulatedApplications.Update(_simulatedApplication with { Timestamp=s.Timestamp, IsFullscreen=s.ForegroundIsFullscreen }); s=s with { ApplicationIdentity=_simulatedApplications.Current, ForegroundApplication=_simulatedApplication }; } _lastApplication=s.ForegroundApplication; _contextController.Update(s); PersistContext(); var d=_contextController.LastDecision;
        if(_contextReadout is not null&&IsInstanceValid(_contextReadout)) { var media = _usingRealMedia && _realContext is not null ? _realContext.MediaSnapshot : _simulatedMedia.GetSnapshot(); _contextReadout.Text=$"Detection mode: {_contextController.SelectionMode}\nManual override: {_contextController.ManualOverride?.ToString() ?? "None"}\nApplied context: {_contextController.Applied}\nProposed: {d?.Proposed}  confidence {d?.Confidence:0.00}\nForeground: {s.ForegroundProcessName ?? "none"}  fullscreen {s.ForegroundIsFullscreen}  monitor {s.ForegroundMonitorIndex}\nIdle: {s.UserIdleDuration.TotalSeconds:0.0}s  activity ratio {s.RecentInputActivityRatio:0.00}\nMedia provider: {(_usingRealMedia ? "real" : "simulated")} state {(media.IsAvailable ? "available" : "unavailable")} initialized {media.IsInitialized}\nMedia reason: {media.Reason ?? "none"}\nSessions: {media.SessionCount}  current present {media.CurrentSessionAvailable}\nCurrent playback: {media.CurrentPlayback}  any playing {media.AnyPlaying}\nSource id: {media.CurrentSourceIdentifier ?? "none"}\nForeground relevance: {media.ForegroundRelevance}\nLast update: {media.LastChanged:O}\nLast error: {media.Error ?? "none"}\nMedia: {s.MediaPlaybackStatus} relevant {s.MediaAppearsForegroundRelevant}\nNight window: {s.IsConfiguredNightWindow}\nScores: {string.Join(", ",d?.Candidates.Select(x=>$"{x.Context}:{x.Score:0.00}")??Array.Empty<string>())}\nReasons: {string.Join(",",d?.Reasons??Array.Empty<string>())}"; }
        if(_applicationReadout is not null&&IsInstanceValid(_applicationReadout)) { var app=s.ApplicationIdentity; var controller=_usingRealMedia && _realContext is not null ? _realContext.ApplicationController : _simulatedApplications; var candidateSince=controller.CandidateSince; _applicationReadout.Text=$"Foreground process: {s.ForegroundProcessName ?? "none"}\nMetadata: {s.ForegroundApplication?.ResolutionStatus ?? "unavailable"}\nAppUserModelId: {s.ForegroundApplication?.ApplicationUserModelId ?? "none"}\nWindow class: {s.ForegroundApplication?.WindowClass ?? "none"}\nProfile: {app?.ProfileId ?? "unknown"}  {app?.DisplayName ?? "Unknown application"}\nCategory: {app?.Category}  Tags: {string.Join(",",app?.Tags??Array.Empty<string>())}\nMatch: {app?.MatchKind}  confidence {app?.Confidence:0.00}\nReason: {app?.DiagnosticReason ?? "none"}\nCandidate: {controller.CandidateProfileId ?? "none"}  hold {(candidateSince is null ? 0 : (s.Timestamp-candidateSince.Value).TotalSeconds):0.0}/{controller.RequiredHold.TotalSeconds:0.0}s\nStable: {controller.Current.ProfileId}  since {controller.StableSince:O}\nSession acknowledgement: {(controller.Current.Profile?.AcknowledgementEnabled == true ? "enabled" : "disabled")}\nContext contribution: {string.Join(",",d?.Reasons??Array.Empty<string>())}"; }
    }
}
