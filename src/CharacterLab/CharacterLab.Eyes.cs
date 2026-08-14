using DesktopBuddy.Attention;
using DesktopBuddy.Autonomy;
using Godot;

namespace DesktopBuddy.CharacterLab;

public partial class CharacterLab
{
    private EyeAttentionSystem _eyes = null!;
    private SimulatedEnvironmentSource _simulatedTarget = null!;
    private AttentionDebugOverlay _attentionOverlay = null!;
    private Control _stage = null!;
    private CheckButton _simulatedTargetToggle = null!;
    private SpinBox _eyeOpenness = null!;
    private SpinBox _pupilTargetX = null!;
    private SpinBox _pupilTargetY = null!;
    private Label _attentionReadout = null!;
    private TabContainer _inspectorTabs = null!;
    private bool _draggingTarget;
    private bool _targetPlaced;
    private bool _updatingEyeControls;

    public override void _Process(double delta)
    {
        if (_rig is not null && IsInstanceValid(_rig))
        {
            _simulatedTarget.ReferencePosition = _rig.GlobalPosition;
        }

        UpdateBrainReadout((float)delta);
        UpdateContextDiagnostics((float)delta);
        if (_attentionReadout is null || !IsInstanceValid(_attentionReadout))
        {
            return;
        }

        var target = _eyes.DesiredAttentionDirection;
        var pupil = _eyes.CurrentPupilDirection;
        var head = _eyes.CurrentHeadDirection;
        _attentionReadout.Text =
            $"Target  {target.X:+0.00;-0.00;0.00}, {target.Y:+0.00;-0.00;0.00}\n" +
            $"Pupils {pupil.X:+0.00;-0.00;0.00}, {pupil.Y:+0.00;-0.00;0.00}  [{_eyes.MotionProfile}]\n" +
            $"Head   {head.X:+0.00;-0.00;0.00}, {head.Y:+0.00;-0.00;0.00}\n" +
            $"Blink  {_eyes.BlinkPhase}  |  next {_eyes.TimeUntilNextAutonomousBlink:0.0}s\n" +
            $"Open   L {_eyes.LeftEyeOpenness:0.00}  R {_eyes.RightEyeOpenness:0.00}";
        UpdateCoreMotionReadout();
        UpdateSecondaryMotionReadout();
        UpdateExpressionReadout();
        UpdateBehaviourReadout();
    }

    private Control BuildInspectorTabs()
    {
        _inspectorTabs = new TabContainer
        {
            CustomMinimumSize = new Vector2(330, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill
        };

        var rigScroll = new ScrollContainer
        {
            Name = "Rig",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var transformInspector = BuildTransformInspector();
        transformInspector.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rigScroll.AddChild(transformInspector);
        _inspectorTabs.AddChild(rigScroll);

        var eyeScroll = new ScrollContainer
        {
            Name = "Eyes",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var eyePanel = BuildEyeAttentionInspector();
        eyePanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        eyeScroll.AddChild(eyePanel);
        _inspectorTabs.AddChild(eyeScroll);

        var motionScroll = new ScrollContainer
        {
            Name = "Motion",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var motionPanel = BuildCoreMotionInspector();
        motionPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        motionScroll.AddChild(motionPanel);
        _inspectorTabs.AddChild(motionScroll);

        var secondaryScroll = new ScrollContainer
        {
            Name = "Secondary",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var secondaryPanel = BuildSecondaryMotionInspector();
        secondaryPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        secondaryScroll.AddChild(secondaryPanel);
        _inspectorTabs.AddChild(secondaryScroll);

        var expressionScroll = new ScrollContainer
        {
            Name = "Expressions",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var expressionPanel = BuildExpressionInspector();
        expressionPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        expressionScroll.AddChild(expressionPanel);
        _inspectorTabs.AddChild(expressionScroll);

        var behaviourScroll = new ScrollContainer
        {
            Name = "Behaviours",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var behaviourPanel = BuildBehaviourInspector();
        behaviourPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        behaviourScroll.AddChild(behaviourPanel);
        _inspectorTabs.AddChild(behaviourScroll);

        var brainScroll = new ScrollContainer
        {
            Name = "Brain",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var brainPanel = BuildBrainInspector();
        brainPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        brainScroll.AddChild(brainPanel);
        _inspectorTabs.AddChild(brainScroll);

        var desktopScroll = new ScrollContainer
        {
            Name = "Desktop",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var desktopPanel = BuildDesktopModeInspector();
        desktopPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        desktopScroll.AddChild(desktopPanel);
        _inspectorTabs.AddChild(desktopScroll);
        var contextScroll = new ScrollContainer { Name = "Context", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        var contextPanel = BuildContextInspector(); contextPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill; contextScroll.AddChild(contextPanel); _inspectorTabs.AddChild(contextScroll);
        return _inspectorTabs;
    }

    private async void CaptureAttentionPreview()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _inspectorTabs.CurrentTab = 1;
        _overlay.Visible = false;
        _attentionOverlay.ShowDebug = true;
        ResetSimulatedTarget();
        _simulatedTargetToggle.SetPressedNoSignal(true);
        SetSimulatedTargetEnabled(true);

        await ToSignal(GetTree().CreateTimer(0.075), SceneTreeTimer.SignalName.Timeout);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SaveViewportCapture("res://artifacts/milestone3-eye-first.png");

        await ToSignal(GetTree().CreateTimer(0.55), SceneTreeTimer.SignalName.Timeout);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SaveViewportCapture("res://artifacts/milestone3-watching.png");
        GD.Print("BUDDY_CAPTURE_OK files=artifacts/milestone3-eye-first.png,artifacts/milestone3-watching.png");
        GetTree().Quit();
    }

    private void SaveViewportCapture(string resourcePath)
    {
        var image = GetViewport().GetTexture().GetImage();
        var error = image.SavePng(ProjectSettings.GlobalizePath(resourcePath));
        if (error != Error.Ok)
        {
            throw new IOException($"Failed to save Character Lab capture '{resourcePath}': {error}.");
        }
    }

    private Control BuildEyeAttentionInspector()
    {
        var panel = MakePanel(PanelBackground, 12);
        var margin = MakeMargin(16);
        panel.AddChild(margin);
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 9);
        margin.AddChild(stack);

        stack.AddChild(MakeLabel("EYE / ATTENTION", 11, Accent));
        var status = _eyes.Diagnostics.Count == 0
            ? "All semantic eye and head roles resolved"
            : string.Join("\n", _eyes.Diagnostics);
        var statusLabel = MakeLabel(status, 11, _eyes.Diagnostics.Count == 0 ? TextMuted : new Color("ff8b78"));
        statusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(statusLabel);
        stack.AddChild(MakeSeparator());

        _eyeOpenness = AddTransformRow(stack, "Eye Openness", 0, 1.2, 0.01);
        _eyeOpenness.Value = 1;
        _eyeOpenness.ValueChanged += value =>
        {
            if (!_updatingEyeControls)
            {
                _eyes.SetEyeOpenness((float)value);
            }
        };

        _pupilTargetX = AddTransformRow(stack, "Pupil Target X", -1, 1, 0.01);
        _pupilTargetY = AddTransformRow(stack, "Pupil Target Y", -1, 1, 0.01);
        _pupilTargetX.ValueChanged += _ => ApplyManualPupilTarget();
        _pupilTargetY.ValueChanged += _ => ApplyManualPupilTarget();

        var blinkRow = new HBoxContainer();
        blinkRow.AddThemeConstantOverride("separation", 6);
        blinkRow.AddChild(MakeButton("Blink", () => _eyes.TriggerBlink(BlinkStyle.Normal)));
        blinkRow.AddChild(MakeButton("Slow Blink", () => _eyes.TriggerBlink(BlinkStyle.Slow)));
        stack.AddChild(blinkRow);

        var secondBlinkRow = new HBoxContainer();
        secondBlinkRow.AddThemeConstantOverride("separation", 6);
        secondBlinkRow.AddChild(MakeButton("Double Blink", () => _eyes.TriggerBlink(BlinkStyle.Double)));
        secondBlinkRow.AddChild(MakeButton("Center Eyes", CenterEyesFromLab));
        stack.AddChild(secondBlinkRow);
        stack.AddChild(MakeSeparator());

        var autonomous = new CheckButton
        {
            Text = "Autonomous Blinking",
            ButtonPressed = _eyes.AutonomousBlinking
        };
        autonomous.Toggled += enabled => _eyes.AutonomousBlinking = enabled;
        stack.AddChild(autonomous);

        _simulatedTargetToggle = new CheckButton
        {
            Text = "Enable Simulated Target",
            ButtonPressed = false
        };
        _simulatedTargetToggle.Toggled += SetSimulatedTargetEnabled;
        stack.AddChild(_simulatedTargetToggle);

        var targetButtons = new HBoxContainer();
        targetButtons.AddThemeConstantOverride("separation", 6);
        targetButtons.AddChild(MakeButton("Reset Target", ResetSimulatedTarget));
        var dragHint = MakeLabel("Drag gold target in preview", 10, TextMuted);
        dragHint.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        targetButtons.AddChild(dragHint);
        stack.AddChild(targetButtons);

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("LIVE STATE", 10, Accent));
        _attentionReadout = MakeLabel(string.Empty, 11, TextMuted);
        _attentionReadout.CustomMinimumSize = new Vector2(0, 104);
        stack.AddChild(_attentionReadout);

        var note = MakeLabel(
            "Target coordinates are normalized before they reach the eye system. The marker is a Character Lab aid, not part of Buddy.",
            10,
            TextMuted);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(note);
        return panel;
    }

    private void ApplyManualPupilTarget()
    {
        if (_updatingEyeControls)
        {
            return;
        }

        if (_simulatedTarget.IsActive)
        {
            _simulatedTargetToggle.SetPressedNoSignal(false);
            SetSimulatedTargetEnabled(false);
        }

        _eyes.SetManualAttentionDirection(new Vector2(
            (float)_pupilTargetX.Value,
            (float)_pupilTargetY.Value));
    }

    private void CenterEyesFromLab()
    {
        _updatingEyeControls = true;
        _pupilTargetX.SetValueNoSignal(0);
        _pupilTargetY.SetValueNoSignal(0);
        _updatingEyeControls = false;
        if (_simulatedTarget.IsActive)
        {
            _simulatedTargetToggle.SetPressedNoSignal(false);
            SetSimulatedTargetEnabled(false);
        }

        _eyes.CenterEyes();
    }

    private void SetSimulatedTargetEnabled(bool enabled)
    {
        if (enabled && !_targetPlaced)
        {
            ResetSimulatedTarget();
        }

        if (enabled)
        {
            _eyes.ClearManualAttentionDirection();
        }

        _simulatedTarget.IsActive = enabled;
        if (_attentionOverlay is not null)
        {
            _attentionOverlay.ShowTarget = enabled;
        }
    }

    private void OnSimulatedEnvironmentEvent(SimulatedEnvironmentEvent environmentEvent)
    {
        if (environmentEvent.Type is not (
            SimulatedEnvironmentEventType.InterestingTargetAppeared or
            SimulatedEnvironmentEventType.TargetDisappeared))
        {
            return;
        }

        var enabled = _simulatedTarget.IsActive;
        if (_simulatedTargetToggle is not null && IsInstanceValid(_simulatedTargetToggle))
        {
            _simulatedTargetToggle.SetPressedNoSignal(enabled);
        }
        if (_attentionOverlay is not null && IsInstanceValid(_attentionOverlay))
        {
            _attentionOverlay.ShowTarget = enabled;
        }
    }

    private void ResetSimulatedTarget()
    {
        if (_stage is null || !IsInstanceValid(_stage))
        {
            return;
        }

        var localPosition = _stage.Size * 0.5f + new Vector2(185, -105);
        _simulatedTarget.GlobalPosition = _stage.GetGlobalTransformWithCanvas() * localPosition;
        _targetPlaced = true;
    }

    private bool HandleAttentionStageInput(InputEvent inputEvent)
    {
        if (!_simulatedTarget.IsActive)
        {
            _draggingTarget = false;
            return false;
        }

        if (inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            if (button.Pressed && button.GlobalPosition.DistanceTo(_simulatedTarget.GlobalPosition) <= 24)
            {
                _draggingTarget = true;
                AcceptEvent();
                return true;
            }

            if (!button.Pressed && _draggingTarget)
            {
                _draggingTarget = false;
                AcceptEvent();
                return true;
            }
        }

        if (inputEvent is InputEventMouseMotion motion && _draggingTarget)
        {
            _simulatedTarget.GlobalPosition = motion.GlobalPosition;
            AcceptEvent();
            return true;
        }

        return false;
    }

    private static Button MakeButton(string text, Action onPressed)
    {
        var button = new Button { Text = text, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        button.Pressed += onPressed;
        return button;
    }
}
