using System.Collections.Concurrent;
using DesktopBuddy.Autonomy;
using DesktopBuddy.Context;
using DesktopBuddy.Runtime;
using Godot;

namespace DesktopBuddy.Desktop;

public partial class DesktopBuddy : Control
{
    private const string ManifestPath = "res://characters/buddy-01/character.json";
    private readonly ConcurrentQueue<Action> _trayActions = new();
    private CharacterRuntime _runtime = null!;
    private DesktopSettings _settings = null!;
    private WindowsTrayService? _tray;
    private Rect2 _localCharacterBounds;
    private DesktopCharacterLayout _layout;
    private string _settingsLoadState = string.Empty;
    private bool _initialized;
    private bool _interactionMode;
    private bool _dragging;
    private Vector2I _dragOffset;
    private double _nextSave;
    private double _nextDiagnostics;
    private ContextController _contextController = null!;
    private IContextSignalProvider _contextSignals = null!;
    private double _nextContextPoll;
    private bool _contextDebug;
    private bool _applicationDebug;
    private string? _lastApplicationDebugCandidate;

    public override void _Ready()
    {
        var arguments = OS.GetCmdlineUserArgs();
        var safeMode = arguments.Contains("--safe-mode");
        _settings = DesktopSettings.Load(arguments.Contains("--reset-desktop-settings"), out _settingsLoadState);
        _runtime = CharacterRuntime.Load(ManifestPath, 18427);
        AddChild(_runtime.Rig);
        _runtime.Brain.Context = _settings.Context;
        var contextConfig = ContextDetectionConfiguration.Load();
        _contextDebug = arguments.Contains("--context-debug");
        _applicationDebug = arguments.Contains("--application-debug") || _contextDebug;
        _contextSignals = OperatingSystem.IsWindows()
            ? new WindowsContextSignalProvider(contextConfig, new WindowsMediaSessionProvider(debug: _contextDebug))
            : new NullContextSignalProvider();
        _contextController = new ContextController(contextConfig, ApplyDetectedContext, _settings.Context);
        if (_contextSignals is WindowsContextSignalProvider applicationSignals)
            applicationSignals.ApplicationController.SemanticEvent += HandleApplicationEvent;
        if (_settings.ContextSelection == ContextSelectionMode.Manual && _settings.ManualContext is { } manual) _contextController.SetManual(manual);
        _runtime.Brain.Density = _settings.Density;
        _localCharacterBounds = DesktopCharacterLayoutPolicy.MeasureUnscaledLocalBounds(_runtime.Rig);

        LogWindowDiagnostics("before_configuration", expectedHeight: null, renderedBounds: null);
        ConfigureWindow(safeMode);
        ApplyScale(safeMode ? DesktopScale.Normal : _settings.Scale,
            resetPosition: safeMode || arguments.Contains("--reset-desktop-settings") ||
                _settings.PositionX is null || _settings.PositionY is null);
        LogWindowDiagnostics("after_configuration", _layout.ExpectedRenderedHeight,
            DesktopCharacterLayoutPolicy.MeasureRenderedBounds(_runtime.Rig));

        if (_settings.Paused) _runtime.Pause(); else _runtime.Resume();
        _initialized = true;
        if (arguments.Contains("--desktop-smoke-test"))
        {
            CallDeferred(nameof(FinishDesktopSmokeTest));
            return;
        }

        _tray = WindowsTrayService.TryCreate(this,
            action => _trayActions.Enqueue(() => HandleTray(action)), out var trayDiagnostic);
        GD.Print($"BUDDY_DESKTOP_TRAY status={( _tray is null ? "unavailable" : "available")} detail={trayDiagnostic}");
        _tray?.Update(_settings.Paused, _interactionMode, _settings.Scale, _runtime.Brain.Context, _runtime.Brain.Density, _contextController.SelectionMode, _contextController.Applied);
        LogAutonomy();
        if (_tray is null)
        {
            GD.PushWarning("Windows notification-area support is unavailable in this launch context; use Esc to exit Desktop Mode.");
        }
        if (arguments.Contains("--desktop-evidence-capture"))
        {
            CallDeferred(nameof(CaptureDesktopEvidence));
        }
        if (arguments.Contains("--desktop-tray-settings-test"))
        {
            CallDeferred(nameof(VerifyTraySettings));
        }
    }

    public override void _Process(double delta)
    {
        if (!_initialized) return;
        while (_trayActions.TryDequeue(out var action)) action();
        if (Time.GetTicksMsec() / 1000.0 >= _nextContextPoll) { var snapshot=_contextSignals.Capture(); _contextController.Update(snapshot); if(_contextDebug) GD.Print($"BUDDY_CONTEXT_SIGNAL foreground={snapshot.ForegroundProcessName ?? "none"} fullscreen={snapshot.ForegroundIsFullscreen} idle={snapshot.UserIdleDuration.TotalSeconds:0.0}s activity_ratio={snapshot.RecentInputActivityRatio:0.00} media={snapshot.MediaPlaybackStatus} media_relevant={snapshot.MediaAppearsForegroundRelevant} night={snapshot.IsConfiguredNightWindow}"); if (_applicationDebug && _contextSignals is WindowsContextSignalProvider apps) { var candidate=apps.ApplicationController.CandidateProfileId ?? "none"; if (!string.Equals(candidate, _lastApplicationDebugCandidate, StringComparison.Ordinal)) { var candidateSince=apps.ApplicationController.CandidateSince; var hold=candidateSince is null ? 0 : (snapshot.Timestamp-candidateSince.Value).TotalSeconds; GD.Print($"BUDDY_APPLICATION_CANDIDATE process={snapshot.ForegroundProcessName ?? "none"} profile={snapshot.ApplicationIdentity?.ProfileId ?? "unknown"} category={snapshot.ApplicationIdentity?.Category} confidence={snapshot.ApplicationIdentity?.Confidence:0.00} candidate={candidate} hold={hold:0.0}/{apps.ApplicationController.RequiredHold.TotalSeconds:0.0}"); _lastApplicationDebugCandidate=candidate; } } _nextContextPoll=Time.GetTicksMsec()/1000.0+.5; }
        if (Time.GetTicksMsec() / 1000.0 >= _nextSave)
        {
            SavePosition();
            _nextSave = Time.GetTicksMsec() / 1000.0 + 2;
        }
        if (Time.GetTicksMsec() / 1000.0 >= _nextDiagnostics)
        {
            LogWindowDiagnostics("periodic", _layout.ExpectedRenderedHeight,
                DesktopCharacterLayoutPolicy.MeasureRenderedBounds(_runtime.Rig));
            GD.Print($"BUDDY_DESKTOP_DIAGNOSTICS fps={Engine.GetFramesPerSecond():0.0} static_memory={OS.GetStaticMemoryUsage()} paused={_settings.Paused}");
            _nextDiagnostics = Time.GetTicksMsec() / 1000.0 + 60;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            ExitDesktop();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!_interactionMode) return;
        if (@event is InputEventMouseButton button && button.ButtonIndex == MouseButton.Left)
        {
            _dragging = button.Pressed;
            _dragOffset = ToVector2I(button.Position);
            GetViewport().SetInputAsHandled();
        }
        else if (_dragging && @event is InputEventMouseMotion motion)
        {
            var position = DisplayServer.WindowGetPosition() + ToVector2I(motion.Position) - _dragOffset;
            DisplayServer.WindowSetPosition(ClampToScreen(position));
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _ExitTree()
    {
        SavePosition();
        if (_contextSignals is IDisposable disposable) disposable.Dispose();
        _tray?.Dispose();
    }

    private async void FinishDesktopSmokeTest()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var renderedBounds = DesktopCharacterLayoutPolicy.MeasureRenderedBounds(_runtime.Rig);
        AssertNormalHeight(_settings.Scale, _layout.ExpectedRenderedHeight, renderedBounds.Size.Y);
        LogWindowDiagnostics("desktop_smoke", _layout.ExpectedRenderedHeight, renderedBounds);
        GD.Print($"BUDDY_DESKTOP_MODE_SMOKE_OK character={_runtime.Package.Manifest.Id} scale={_settings.Scale} paused={_settings.Paused} " +
            $"context={_runtime.Brain.Context} density={_runtime.Brain.Density} settings={_settingsLoadState}");
        GetTree().Quit();
    }

    private async void CaptureDesktopEvidence()
    {
        await ToSignal(GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
        if (_tray is null || !_tray.NativeMenu || _tray.IndicatorRect.Size == Vector2.Zero)
        {
            throw new InvalidDataException(
                $"Exported tray verification failed: available={_tray is not null} native_menu={_tray?.NativeMenu} indicator_rect={_tray?.IndicatorRect}.");
        }

        ToggleMove();
        if (!_interactionMode) throw new InvalidDataException("Move Buddy did not enable drag interaction.");
        GD.Print($"BUDDY_DESKTOP_MOVE_BUDDY_OK interaction_enabled={_interactionMode} click_through={!_interactionMode}");
        SaveDesktopEvidence("user://milestone10-1-move-buddy.png");
        ToggleMove();

        SaveDesktopEvidence("user://milestone10-1-exported-screen.png");
        GD.Print($"BUDDY_DESKTOP_EXPORTED_EVIDENCE_OK screenshot={ProjectSettings.GlobalizePath("user://milestone10-1-exported-screen.png")} tray_rect={_tray.IndicatorRect} native_menu={_tray.NativeMenu}");
        GetTree().Quit();
    }

    private async void VerifyTraySettings()
    {
        if (_tray is null)
        {
            throw new InvalidDataException("Tray settings verification requires an available exported Windows status indicator.");
        }

        if (_settings.Paused) Resume();

        SetContext(BehaviourContextMode.FocusedEnvironment);
        SetDensity(ActivityDensity.Calm);
        _runtime.Brain.EvaluateNow();
        var before = _runtime.Brain.DebugSnapshot.Candidates.ToDictionary(candidate => candidate.Id, candidate => candidate.Utility);

        _tray.RequestForVerification(DesktopTrayAction.ContextAmbient);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _tray.RequestForVerification(DesktopTrayAction.DensityActive);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _runtime.Brain.EvaluateNow();
        var changed = _runtime.Brain.DebugSnapshot.Candidates.Count(candidate =>
            before.TryGetValue(candidate.Id, out var utility) && !Mathf.IsEqualApprox(utility, candidate.Utility));

        if (changed == 0 || _runtime.Brain.Context != BehaviourContextMode.Ambient ||
            _runtime.Brain.Density != ActivityDensity.Active ||
            !_tray.HasExpectedSettingMenus(_runtime.Brain.Context, _runtime.Brain.Density))
        {
            throw new InvalidDataException("Tray setting selection did not update menu state and BehaviourBrain scoring.");
        }

        GD.Print($"BUDDY_TRAY_SCORING_CHANGED candidates={changed} context={_runtime.Brain.Context} density={_runtime.Brain.Density}");
        LogAutonomy();
        GetTree().Quit();
    }

    private static void SaveDesktopEvidence(string resourcePath)
    {
        var image = DisplayServer.ScreenGetImage(DisplayServer.GetPrimaryScreen());
        if (image is null)
        {
            throw new InvalidDataException("Godot could not capture the primary Windows screen for desktop evidence.");
        }
        var path = ProjectSettings.GlobalizePath(resourcePath);
        var error = image.SavePng(path);
        if (error != Error.Ok)
        {
            throw new IOException($"Could not save desktop evidence screenshot to '{path}': {error}.");
        }
    }

    private void ConfigureWindow(bool safeMode)
    {
        if (!safeMode)
        {
            DesktopWindowBootstrap.Configure(GetViewport(), GetWindow());
        }
        else
        {
            GetViewport().TransparentBg = false;
            DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Transparent, false);
            DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
            DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop, false);
            WindowsDesktopShell.SetTaskbarVisibility(true);
            GetWindow().Unresizable = true;
        }
        Engine.MaxFps = _settings.FpsCap is 60 ? 60 : 30;
    }

    private void ApplyScale(DesktopScale scale, bool resetPosition)
    {
        _settings.Scale = scale;
        _layout = DesktopCharacterLayoutPolicy.Create(_localCharacterBounds, scale);
        _runtime.Rig.Scale = _layout.RigScale;
        _runtime.Rig.Position = _layout.RigPosition;
        DisplayServer.WindowSetSize(_layout.WindowSize);
        var screens = UsableScreens();
        Vector2I? saved = resetPosition
            ? null
            : _settings.PositionX is { } x && _settings.PositionY is { } y ? new Vector2I(x, y) : null;
        DisplayServer.WindowSetPosition(DesktopPositionPolicy.Resolve(saved, _layout.WindowSize, screens));
        SetClickThrough(!_interactionMode);
        var renderedBounds = DesktopCharacterLayoutPolicy.MeasureRenderedBounds(_runtime.Rig);
        AssertNormalHeight(scale, _layout.ExpectedRenderedHeight, renderedBounds.Size.Y);
        GD.Print($"BUDDY_DESKTOP_SCALE preset={scale} expected_height_px={_layout.ExpectedRenderedHeight:0.0} measured_height_px={renderedBounds.Size.Y:0.0} window_size={_layout.WindowSize} root_scale={_runtime.Rig.Scale}");
        _tray?.Update(_settings.Paused, _interactionMode, scale, _runtime.Brain.Context, _runtime.Brain.Density, _contextController.SelectionMode, _contextController.Applied);
    }

    private void SetClickThrough(bool enabled)
    {
        if (enabled)
        {
            DisplayServer.WindowSetMousePassthrough(DesktopInteractionPolicy.MouseRegion(DisplayServer.WindowGetSize(), true));
        }
        else DisplayServer.WindowSetMousePassthrough(Array.Empty<Vector2>());
        GD.Print($"BUDDY_DESKTOP_CLICK_THROUGH enabled={enabled}");
    }

    private void ToggleMove()
    {
        _interactionMode = !_interactionMode;
        _dragging = false;
        SetClickThrough(!_interactionMode);
        _tray?.Update(_settings.Paused, _interactionMode, _settings.Scale, _runtime.Brain.Context, _runtime.Brain.Density, _contextController.SelectionMode, _contextController.Applied);
    }

    private void Pause()
    {
        _settings.Paused = true;
        _runtime.Pause();
        _tray?.Update(true, _interactionMode, _settings.Scale, _runtime.Brain.Context, _runtime.Brain.Density, _contextController.SelectionMode, _contextController.Applied);
    }

    private void Resume()
    {
        _settings.Paused = false;
        _runtime.Resume();
        _tray?.Update(false, _interactionMode, _settings.Scale, _runtime.Brain.Context, _runtime.Brain.Density, _contextController.SelectionMode, _contextController.Applied);
    }

    private void HandleTray(DesktopTrayAction action)
    {
        switch (action)
        {
            case DesktopTrayAction.ShowLab: ShowLab(); break;
            case DesktopTrayAction.Pause: Pause(); break;
            case DesktopTrayAction.Resume: Resume(); break;
            case DesktopTrayAction.Move: ToggleMove(); break;
            case DesktopTrayAction.ResetPosition: ApplyScale(_settings.Scale, true); break;
            case DesktopTrayAction.Small: ApplyScale(DesktopScale.Small, false); break;
            case DesktopTrayAction.Normal: ApplyScale(DesktopScale.Normal, false); break;
            case DesktopTrayAction.Large: ApplyScale(DesktopScale.Large, false); break;
            case DesktopTrayAction.ContextAutomatic: SetAutomaticContext(); break;
            case DesktopTrayAction.ContextAmbient: SetContext(BehaviourContextMode.Ambient); break;
            case DesktopTrayAction.ContextFocused: SetContext(BehaviourContextMode.FocusedEnvironment); break;
            case DesktopTrayAction.ContextActiveGameplay: SetContext(BehaviourContextMode.ActiveGameplay); break;
            case DesktopTrayAction.ContextMediaWatching: SetContext(BehaviourContextMode.MediaWatching); break;
            case DesktopTrayAction.ContextSleepNight: SetContext(BehaviourContextMode.SleepNight); break;
            case DesktopTrayAction.DensityVeryCalm: SetDensity(ActivityDensity.VeryCalm); break;
            case DesktopTrayAction.DensityCalm: SetDensity(ActivityDensity.Calm); break;
            case DesktopTrayAction.DensityNormal: SetDensity(ActivityDensity.Normal); break;
            case DesktopTrayAction.DensityActive: SetDensity(ActivityDensity.Active); break;
            case DesktopTrayAction.Exit: ExitDesktop(); break;
            default: throw new ArgumentOutOfRangeException(nameof(action));
        }
    }

    private void SetContext(BehaviourContextMode context)
    {
        _contextController.SetManual(context);
        _settings.ContextSelection = ContextSelectionMode.Manual; _settings.ManualContext = context;
        _settings.Save();
        _tray?.Update(_settings.Paused, _interactionMode, _settings.Scale, _runtime.Brain.Context, _runtime.Brain.Density, _contextController.SelectionMode, _contextController.Applied);
        GD.Print($"BUDDY_CONTEXT_OVERRIDE new={FormatContextDiagnostic(context)} source=tray");
        LogAutonomy();
    }
    private void SetAutomaticContext() { _contextController.SetAutomatic(); _settings.ContextSelection=ContextSelectionMode.Automatic; _settings.ManualContext=null; _settings.Save(); _tray?.Update(_settings.Paused,_interactionMode,_settings.Scale,_runtime.Brain.Context,_runtime.Brain.Density,_contextController.SelectionMode,_contextController.Applied); GD.Print("BUDDY_CONTEXT_OVERRIDE old=Manual new=Automatic source=tray"); }
    private void ApplyDetectedContext(BehaviourContextMode context, ContextChangeSource source) { _settings.Context=context; _runtime.Brain.Context=context; _runtime.Brain.EvaluateNow(); }

    private void HandleApplicationEvent(IdentitySemanticEvent applicationEvent)
    {
        if (!applicationEvent.IsNewIdentity) return;
        var signals = _contextSignals as WindowsContextSignalProvider;
        var identity = signals?.ApplicationController.Current;
        GD.Print($"BUDDY_APPLICATION_STABLE profile={applicationEvent.IdentityId} category={applicationEvent.Category} match={identity?.MatchKind} reason={identity?.DiagnosticReason}");
        if (!string.IsNullOrWhiteSpace(applicationEvent.ExitEvent)) GD.Print($"BUDDY_APPLICATION_EVENT event={applicationEvent.ExitEvent}");
        if (!string.IsNullOrWhiteSpace(applicationEvent.EnterEvent)) GD.Print($"BUDDY_APPLICATION_EVENT event={applicationEvent.EnterEvent}");
        if (!applicationEvent.AcknowledgementRequested || identity?.Profile?.AcknowledgementBehaviour is not { Length: > 0 } behaviour) return;
        if (_contextController.SelectionMode == ContextSelectionMode.Manual || !(identity.Tags?.Contains("game", StringComparer.OrdinalIgnoreCase) ?? false)) return;
        if (_runtime.Behaviours.RunBehaviour(behaviour))
        {
            signals!.ApplicationController.Acknowledge(applicationEvent.IdentityId, applicationEvent.Timestamp);
            GD.Print($"BUDDY_APPLICATION_EVENT event={applicationEvent.EnterEvent ?? "known_game_entered"} acknowledgement={behaviour}");
        }
    }

    private void SetDensity(ActivityDensity density)
    {
        var old = _runtime.Brain.Density;
        _settings.Density = density;
        _runtime.Brain.Density = density;
        _runtime.Brain.EvaluateNow();
        _settings.Save();
        _tray?.Update(_settings.Paused, _interactionMode, _settings.Scale, _runtime.Brain.Context, _runtime.Brain.Density, _contextController.SelectionMode, _contextController.Applied);
        GD.Print($"BUDDY_TRAY_SETTING type=density old={old} new={density}");
        LogAutonomy();
    }

    private void ShowLab()
    {
        _tray?.Dispose();
        GetViewport().TransparentBg = false;
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop, false);
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Transparent, false);
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
        WindowsDesktopShell.SetTaskbarVisibility(true);
        GetTree().ChangeSceneToFile("res://scenes/character_lab.tscn");
    }

    private void ExitDesktop()
    {
        _settings.Save();
        GetTree().Quit();
    }

    private void SavePosition()
    {
        if (_settings is null) return;
        var position = DisplayServer.WindowGetPosition();
        _settings.PositionX = position.X;
        _settings.PositionY = position.Y;
        _settings.Context = _runtime?.Brain.Context ?? _settings.Context;
        _settings.Density = _runtime?.Brain.Density ?? _settings.Density;
        _settings.Save();
    }

    private void LogWindowDiagnostics(string stage, float? expectedHeight, Rect2? renderedBounds)
    {
        var screenIndex = DisplayServer.WindowGetCurrentScreen();
        if (screenIndex < 0) screenIndex = DisplayServer.GetPrimaryScreen();
        var usableRect = DisplayServer.ScreenGetUsableRect(screenIndex);
        var rendered = renderedBounds?.ToString() ?? "pending";
        var expected = expectedHeight is { } height ? height.ToString("0.0") : "pending";
        var perPixelTransparency = ProjectSettings.GetSetting("display/window/per_pixel_transparency/allowed").AsBool();
        GD.Print(
            $"BUDDY_DESKTOP_WINDOW_DIAGNOSTICS stage={stage} window_size={DisplayServer.WindowGetSize()} window_position={DisplayServer.WindowGetPosition()} " +
            $"screen_index={screenIndex} screen_usable_rect={usableRect} screen_dpi={DisplayServer.ScreenGetDpi(screenIndex):0.0} screen_scale={DisplayServer.ScreenGetScale(screenIndex):0.00} " +
            $"requested_preset={_settings.Scale} character_local_bounds={_localCharacterBounds} character_rendered_bounds={rendered} " +
            $"expected_rendered_height_px={expected} character_runtime_root_scale={_runtime.Rig.Scale} viewport_transparent={GetViewport().TransparentBg} " +
            $"window_transparent={DisplayServer.WindowGetFlag(DisplayServer.WindowFlags.Transparent)} per_pixel_transparency_allowed={perPixelTransparency} " +
            $"tray_status_indicator_supported={DisplayServer.HasFeature(DisplayServer.Feature.StatusIndicator)} settings_state={_settingsLoadState}");
    }

    private void LogAutonomy() =>
        GD.Print($"BUDDY_AUTONOMY brain={_runtime.Brain.Enabled} context={FormatContextDiagnostic(_runtime.Brain.Context)} density={_runtime.Brain.Density}");

    private static string FormatContextDiagnostic(BehaviourContextMode context) => context switch
    {
        BehaviourContextMode.FocusedEnvironment => "Focused",
        BehaviourContextMode.ActiveGameplay => "Active Gameplay",
        BehaviourContextMode.MediaWatching => "Media Watching",
        BehaviourContextMode.SleepNight => "Sleep / Night",
        _ => "Ambient"
    };

    private static void AssertNormalHeight(DesktopScale scale, float expectedHeight, float measuredHeight)
    {
        if (scale != DesktopScale.Normal) return;
        if (measuredHeight is < 140 or > 170 || Mathf.Abs(measuredHeight - expectedHeight) > 3)
        {
            throw new InvalidDataException(
                $"Desktop Normal sizing failed: expected {expectedHeight:0.0}px, measured {measuredHeight:0.0}px; expected range is 140-170px.");
        }
        GD.Print($"BUDDY_DESKTOP_NORMAL_HEIGHT_OK expected_height_px={expectedHeight:0.0} measured_height_px={measuredHeight:0.0}");
    }

    private Vector2I ClampToScreen(Vector2I position) =>
        DesktopPositionPolicy.Resolve(position, DisplayServer.WindowGetSize(), UsableScreens());

    private static List<Rect2I> UsableScreens()
    {
        var primary = DisplayServer.GetPrimaryScreen();
        return Enumerable.Range(0, DisplayServer.GetScreenCount())
            .OrderBy(index => index == primary ? 0 : 1)
            .Select(DisplayServer.ScreenGetUsableRect)
            .Where(rect => rect.Size != Vector2I.Zero)
            .ToList();
    }

    private static Vector2I ToVector2I(Vector2 value) => new(Mathf.RoundToInt(value.X), Mathf.RoundToInt(value.Y));
}
