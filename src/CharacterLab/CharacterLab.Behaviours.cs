using DesktopBuddy.Animation;
using DesktopBuddy.Attention;
using DesktopBuddy.Behaviours;
using DesktopBuddy.CharacterPackages;
using DesktopBuddy.Expressions;
using Godot;

namespace DesktopBuddy.CharacterLab;

public partial class CharacterLab
{
    private BehaviourRunner _behaviours = null!;
    private ArmMotionSystem _arms = null!;
    private Label _behaviourReadout = null!;
    private OptionButton _behaviourSelection = null!;

    private Control BuildBehaviourInspector()
    {
        var panel = MakePanel(PanelBackground, 12);
        var margin = MakeMargin(16);
        panel.AddChild(margin);
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 8);
        margin.AddChild(stack);

        stack.AddChild(MakeLabel("SEMANTIC BEHAVIOURS", 11, Accent));
        stack.AddChild(MakeLabel(
            $"{_behaviours.Definitions.Behaviours.Count} package-defined sequences",
            11,
            TextMuted));

        _behaviourSelection = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var (id, definition) in _behaviours.Definitions.Behaviours)
        {
            _behaviourSelection.AddItem(definition.DisplayName);
            _behaviourSelection.SetItemMetadata(_behaviourSelection.ItemCount - 1, id);
        }
        stack.AddChild(_behaviourSelection);

        var runRow = new HBoxContainer();
        runRow.AddThemeConstantOverride("separation", 6);
        runRow.AddChild(MakeButton("Run", RunSelectedBehaviour));
        runRow.AddChild(MakeButton("Cancel", () => _behaviours.Cancel()));
        stack.AddChild(runRow);

        var deterministic = new CheckButton
        {
            Text = "Deterministic Mode",
            ButtonPressed = _behaviours.DeterministicMode
        };
        deterministic.Toggled += enabled => _behaviours.DeterministicMode = enabled;
        stack.AddChild(deterministic);

        var speedRow = new HBoxContainer();
        speedRow.AddThemeConstantOverride("separation", 8);
        var speedLabel = MakeLabel("Behaviour Speed", 11, TextMuted);
        speedLabel.CustomMinimumSize = new Vector2(118, 0);
        speedRow.AddChild(speedLabel);
        var speed = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var label in new[] { "0.25x", "0.5x", "1x", "1.5x", "2x" })
        {
            speed.AddItem(label);
        }
        speed.Select(2);
        speed.ItemSelected += index => SetBehaviourSpeed(new[] { 0.25f, 0.5f, 1f, 1.5f, 2f }[(int)index]);
        speedRow.AddChild(speed);
        stack.AddChild(speedRow);

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("DIRECT TRIGGERS", 10, Accent));
        var buttons = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        buttons.AddThemeConstantOverride("h_separation", 6);
        buttons.AddThemeConstantOverride("v_separation", 6);
        foreach (var (id, definition) in _behaviours.Definitions.Behaviours)
        {
            var capturedId = id;
            buttons.AddChild(MakeButton(definition.DisplayName, () => RunBehaviourFromLab(capturedId)));
        }
        stack.AddChild(buttons);
        stack.AddChild(MakeButton("Notice → Inspect", RunNoticeIntoInspect));

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("SEQUENCE CONTRIBUTIONS", 10, Accent));
        _behaviourReadout = MakeLabel(string.Empty, 10, TextMuted);
        _behaviourReadout.CustomMinimumSize = new Vector2(0, 245);
        _behaviourReadout.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(_behaviourReadout);
        return panel;
    }

    private void RunSelectedBehaviour()
    {
        if (_behaviourSelection.Selected < 0)
        {
            return;
        }

        RunBehaviourFromLab(_behaviourSelection.GetItemMetadata(_behaviourSelection.Selected).AsString());
    }

    private void RunBehaviourFromLab(string id)
    {
        if (_behaviours.Definitions.Behaviours.TryGetValue(id, out var definition) && definition.TargetRequired)
        {
            EnsureBehaviourTarget();
        }

        _behaviours.RunBehaviour(id);
    }

    private void RunNoticeIntoInspect()
    {
        EnsureBehaviourTarget();
        if (_behaviours.RunBehaviour("notice"))
        {
            _behaviours.QueueBehaviour("inspect");
        }
    }

    private void EnsureBehaviourTarget()
    {
        if (_simulatedTarget.IsActive)
        {
            return;
        }

        ResetSimulatedTarget();
        _simulatedTargetToggle.SetPressedNoSignal(true);
        SetSimulatedTargetEnabled(true);
    }

    private void SetBehaviourSpeed(float speed)
    {
        _behaviours.TimeScale = speed;
        _expressions.TimeScale = speed;
        _eyes.TimeScale = speed;
        _motion.TimeScale = speed;
        _arms.TimeScale = speed;
        _secondary.TimeScale = speed;
    }

    private void UpdateBehaviourReadout()
    {
        if (_behaviourReadout is null || !IsInstanceValid(_behaviourReadout))
        {
            return;
        }

        var state = _behaviours.DebugSnapshot;
        var expression = _expressions.Resolved.ActiveWeights.Count == 0
            ? "none"
            : string.Join(", ", _expressions.Resolved.ActiveWeights.Select(pair => $"{pair.Key} {pair.Value:0.00}"));
        var target = _behaviours.ActiveTarget is { IsActive: true } activeTarget
            ? $"{activeTarget.Source.ToString().ToLowerInvariant()} at " +
              $"{activeTarget.GlobalPosition.X:0},{activeTarget.GlobalPosition.Y:0}"
            : "none";
        var secondary = string.Join(", ", _secondary.GetSnapshots()
            .Where(snapshot => snapshot.Stage == 0)
            .Select(snapshot => $"{snapshot.Role} {snapshot.DirectTargetRotation:+0.0;-0.0;0.0}°"));
        var leftArm = _arms.GetPose(ArmMotionSystem.LeftRole);
        var rightArm = _arms.GetPose(ArmMotionSystem.RightRole);
        var contributions = state.Contributions.Count == 0
            ? "none"
            : string.Join("\n", state.Contributions);
        _behaviourReadout.Text =
            $"Behaviour  {state.Behaviour ?? "none"}\n" +
            $"Phase      {state.Phase}\n" +
            $"Priority   {state.Priority}\n" +
            $"Interrupt  {state.Interruptibility}\n" +
            $"Elapsed    {state.Elapsed:0.00}s\n" +
            $"Target     {(state.TargetRequired ? "required" : "optional")} / {target}\n" +
            $"Variation  duration {state.DurationScale:0.00}× intensity {state.Intensity:0.00}\n" +
            $"Expression {expression}\n" +
            $"Motion     {_motion.ActivePrimitive} headTilt {_motion.BehaviourHeadRotationOffset:+0.00;-0.00;0.00} lean {_motion.BodyRotationOffset:+0.00;-0.00;0.00}\n" +
            $"Arms       L {leftArm.RotationDegrees:+0.0;-0.0;0.0}° {leftArm.Position.X:+0.0;-0.0;0.0},{leftArm.Position.Y:+0.0;-0.0;0.0}  R {rightArm.RotationDegrees:+0.0;-0.0;0.0}° {rightArm.Position.X:+0.0;-0.0;0.0},{rightArm.Position.Y:+0.0;-0.0;0.0}\n" +
            $"Attention  {_eyes.CurrentPupilDirection.X:+0.00;-0.00;0.00}, {_eyes.CurrentPupilDirection.Y:+0.00;-0.00;0.00} speed {_eyes.TrackingSpeedMultiplier:0.00}\n" +
            $"Secondary  {secondary}\n\n{contributions}";
    }

    private async void CaptureBehaviourVideo(string id)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _inspectorTabs.CurrentTab = 5;
        _overlay.Visible = false;
        _attentionOverlay.ShowDebug = false;
        _eyes.AutonomousBlinking = false;
        _behaviours.DeterministicMode = true;
        SetBehaviourSpeed(1);

        var requested = id == "reel"
            ? new[] { "notice_inspect", "double_take", "stretch", "yawn", "startled", "microsleep" }
            : new[] { id };
        foreach (var behaviourId in requested)
        {
            _behaviours.Reset();
            _expressions.ClearAllExpressionsImmediate();
            _eyes.CenterEyes();
            _motion.ResetMotion();
            _arms.ResetMotion();
            _secondary.AntennaReset();
            await ToSignal(GetTree().CreateTimer(0.45), SceneTreeTimer.SignalName.Timeout);

            if (behaviourId == "notice_inspect")
            {
                EnsureBehaviourTarget();
                _behaviours.RunBehaviour("notice");
                _behaviours.QueueBehaviour("inspect");
            }
            else
            {
                if (!_behaviours.Definitions.Behaviours.TryGetValue(behaviourId, out var definition))
                {
                    GD.PushError($"Unknown behaviour capture id '{behaviourId}'.");
                    GetTree().Quit(1);
                    return;
                }

                if (definition.TargetRequired)
                {
                    EnsureBehaviourTarget();
                }
                else
                {
                    SetSimulatedTargetEnabled(false);
                }

                _behaviours.RunBehaviour(behaviourId);
            }

            while (_behaviours.IsRunning)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }

            await ToSignal(GetTree().CreateTimer(0.55), SceneTreeTimer.SignalName.Timeout);
        }

        GD.Print($"BUDDY_BEHAVIOUR_VIDEO_OK sequence={string.Join(',', requested)}");
        GetTree().Quit();
    }

    private static int ValidateBehaviours(
        LoadedCharacterPackage package,
        RuntimeRig rig,
        EyeAttentionSystem eyes,
        CoreMotionSystem motion,
        ArmMotionSystem arms,
        SecondaryMotionSystem secondary,
        ExpressionManager expressions,
        BehaviourRunner behaviours)
    {
        var checks = 0;
        var definitions = package.BehaviourDefinitions
            ?? throw new InvalidOperationException("Behaviour definitions did not load with the package.");
        var required = new[]
        {
            "look_around", "notice", "inspect", "double_take", "stretch", "yawn",
            "startled", "amused", "happy_bounce", "microsleep", "invisible_dot",
            "tiny_dance", "inspect_own_hand", "play_with_antenna", "watch_offscreen",
            "quiet_daydream"
        };
        Require(required.All(definitions.Behaviours.ContainsKey),
            "The package did not load the complete Milestones 7-9 behaviour set.");
        checks++;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("look_around"), "Look Around did not start.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.34f);
        Require(eyes.CurrentPupilDirection.Length() > 0.08f &&
                motion.BodyPositionOffset.Length() < 0.001f && arms.IsNeutral &&
                expressions.Resolved.ActiveWeights.Count == 0,
            "Look Around was absent or recruited body, arms, or expression instead of remaining subtle.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        checks += 3;

        var primitiveDefinitions = package.PrimitiveDefinitions
            ?? throw new InvalidOperationException("Motion primitive definitions did not load with the package.");
        var requiredArmPrimitives = new[] { "armLift", "armSpread", "armTuck", "armReach", "armReset" };
        Require(requiredArmPrimitives.All(primitiveDefinitions.Primitives.ContainsKey) &&
                primitiveDefinitions.Primitives.Values.All(primitive =>
                    primitive.Poses.ContainsKey(ArmMotionSystem.LeftRole) &&
                    primitive.Poses.ContainsKey(ArmMotionSystem.RightRole)),
            "The package did not load all reusable left/right arm motion primitives.");
        Require(arms.HasArms && arms.Diagnostics.Count == 0,
            "Generic arm semantics did not resolve cleanly for Buddy #1.");
        Require(arms.ArmLift(ArmMotionSystem.LeftRole, 0.5f, 0.2f),
            "The independent left-arm primitive track did not start.");
        arms.Advance(0.1f);
        Require(ArmPoseMagnitude(arms.GetPose(ArmMotionSystem.LeftRole)) > 1 &&
                ArmPoseMagnitude(arms.GetPose(ArmMotionSystem.RightRole)) < 0.001f,
            "A left-only arm primitive moved the wrong side or failed to move independently.");
        arms.ResetMotion();
        checks += 4;

        Require(!behaviours.RunBehaviour("__missing__") &&
                behaviours.LastError?.Contains("Unknown behaviour", StringComparison.Ordinal) == true,
            "An unknown behaviour did not fail gracefully with a diagnostic.");
        checks++;

        var target = new MutableAttentionTarget
        {
            IsActive = false,
            GlobalPosition = rig.GlobalPosition + new Vector2(215, -58)
        };
        behaviours.TargetProvider = target;
        eyes.TargetProvider = target;
        motion.TargetProvider = target;
        Require(!behaviours.RunBehaviour("inspect") &&
                behaviours.LastError?.Contains("requires an active attention target", StringComparison.Ordinal) == true,
            "A target-required behaviour accepted an unavailable target.");
        checks++;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        target.IsActive = true;
        behaviours.DeterministicMode = true;
        Require(behaviours.RunBehaviour("notice") && behaviours.CurrentPhase == BehaviourPhase.Enter,
            "Notice did not enter its Enter phase.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.32f);
        Require(behaviours.CurrentPhase == BehaviourPhase.Active && arms.IsNeutral,
            "Notice did not progress from Enter to Active with arms remaining quiet.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        Require(behaviours.CurrentPhase == BehaviourPhase.Complete,
            "Notice did not progress through Recover to Complete.");
        checks += 3;

        Require(expressions.Definitions.Expressions.Keys.All(id => Mathf.IsZeroApprox(expressions.GetTargetWeight(id))) &&
                !eyes.ManualAttentionActive && Mathf.IsEqualApprox(eyes.TrackingSpeedMultiplier, 1) &&
                motion.BodyPositionOffset.Length() < 0.001f &&
                Mathf.Abs(motion.BehaviourHeadRotationOffset) < 0.001f,
            "Completed behaviour left a temporary expression, attention override, or motion offset.");
        Require(expressions.Resolved.MouthShape == "neutral" &&
                secondary.GetSnapshots().All(snapshot => Mathf.Abs(snapshot.DirectTargetRotation) < 0.001f),
            "Completed behaviour left a mouth or antenna direct pose active.");
        checks += 2;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        target.IsActive = true;
        Require(behaviours.RunBehaviour("inspect"), "Inspect ordering test rejected a valid target.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.08f);
        Require(eyes.CurrentPupilDirection.Length() > 0.05f &&
                eyes.CurrentHeadDirection.Length() < 0.01f &&
                Mathf.IsZeroApprox(expressions.GetWeight("curious_attention")),
            "Inspect did not begin with pupils before head and curiosity.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.14f);
        Require(eyes.CurrentHeadDirection.Length() > 0.01f &&
                expressions.GetWeight("curious_attention") > 0.001f &&
                motion.BodyPositionOffset.Length() < 0.001f,
            "Inspect did not recruit head and curiosity before body lean.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.34f);
        Require(Mathf.Abs(motion.BehaviourHeadRotationOffset) > 0.01f &&
                motion.BodyPositionOffset.Length() < 0.001f,
            "Inspect did not stage deliberate head tilt before body lean.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.40f);
        Require(motion.BodyPositionOffset.Length() > 0.01f,
            "Inspect did not progress from head tilt into body lean.");
        Require(arms.IsNeutral,
            "Inspect recruited an arm before the lean became strong enough to need counterbalance.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.52f);
        Require(ArmPoseMagnitude(arms.GetPose(ArmMotionSystem.LeftRole)) > 0.5f &&
                ArmPoseMagnitude(arms.GetPose(ArmMotionSystem.RightRole)) < 0.001f,
            "Strong rightward Inspect lean did not recruit only the opposite arm for counterbalance.");
        behaviours.Reset();
        checks += 7;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        target.IsActive = true;
        Require(behaviours.RunBehaviour("inspect"), "Inspect rejected a valid target.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.94f);
        Require(motion.InspectPhase != InspectMotionPhase.Inactive && behaviours.Cancel() &&
                behaviours.CurrentPhase == BehaviourPhase.Recover,
            "Cancelling Inspect during its lean did not enter natural recovery.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        Require(motion.BodyPositionOffset.Length() < 0.001f &&
                Mathf.Abs(motion.BehaviourHeadRotationOffset) < 0.001f &&
                expressions.Definitions.Expressions.Keys.All(id => Mathf.IsZeroApprox(expressions.GetTargetWeight(id))) &&
                arms.IsNeutral,
            "Cancelled Inspect left a temporary body, arm, or expression layer active.");
        checks += 3;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("stretch") && behaviours.CurrentPriority == BehaviourPriority.Ambient &&
                behaviours.RunBehaviour("startled") && behaviours.CurrentBehaviour == "startled" &&
                behaviours.CurrentPriority == BehaviourPriority.Reaction,
            "A Reaction behaviour did not interrupt an Ambient behaviour.");
        Require(!behaviours.RunBehaviour("amused") &&
                behaviours.LastError?.Contains("higher-priority", StringComparison.Ordinal) == true,
            "A lower-priority behaviour interrupted an active Reaction.");
        Require(!behaviours.Cancel() && behaviours.CurrentPhase == BehaviourPhase.Enter,
            "Startled was interrupted during its protected phase.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.28f);
        Require(behaviours.CurrentPhase == BehaviourPhase.Recover,
            "A protected cancellation did not recover after the short protection window.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        checks += 4;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("stretch"), "Stretch arm-readability test did not start.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.82f);
        var stretchLeft = arms.GetPose(ArmMotionSystem.LeftRole);
        var stretchRight = arms.GetPose(ArmMotionSystem.RightRole);
        Require(Mathf.Abs(stretchLeft.RotationDegrees) > 30 && Mathf.Abs(stretchRight.RotationDegrees) > 30 &&
                stretchLeft.Position.Y < -5 && stretchRight.Position.Y < -5,
            "Stretch did not visibly raise and extend both arms during the body stretch.");
        Require(Mathf.Abs(Mathf.Abs(stretchLeft.RotationDegrees) - Mathf.Abs(stretchRight.RotationDegrees)) > 1,
            "Stretch maximum extension did not retain the package's slight arm asymmetry.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        Require(arms.IsNeutral, "Stretch arms did not return cleanly to neutral.");
        checks += 4;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("yawn"), "Yawn arm-readability test did not start.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.88f);
        Require(Mathf.Abs(arms.GetPose(ArmMotionSystem.LeftRole).RotationDegrees) > 24 &&
                Mathf.Abs(arms.GetPose(ArmMotionSystem.RightRole).RotationDegrees) > 24,
            "Yawn did not slowly recruit both arms into its stretch.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        checks += 3;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("startled"), "Startled arm-reaction test did not start.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.08f);
        Require(Mathf.Abs(arms.GetPose(ArmMotionSystem.LeftRole).RotationDegrees) > 40 &&
                Mathf.Abs(arms.GetPose(ArmMotionSystem.RightRole).RotationDegrees) > 40,
            "Startled did not snap both arms outward immediately.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        checks += 3;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("happy_bounce"), "Happy Bounce arm-energy test did not start.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.36f);
        Require(Mathf.Abs(arms.GetPose(ArmMotionSystem.LeftRole).RotationDegrees) > 28 &&
                Mathf.Abs(arms.GetPose(ArmMotionSystem.RightRole).RotationDegrees) > 28,
            "Happy Bounce did not open and lift both arms around the bounce.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        checks += 3;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("amused"), "Amused arm-subtlety test did not start.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.20f);
        var amusedMagnitude = ArmPoseMagnitude(arms.GetPose(ArmMotionSystem.LeftRole));
        Require(amusedMagnitude is > 0.3f and < 8,
            "Amused arm contribution was absent or too large for a subtle tuck.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        checks += 3;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("microsleep"), "Microsleep arm-weight test did not start.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.62f);
        Require(arms.GetPose(ArmMotionSystem.LeftRole).Position.Y > 0.25f &&
                arms.GetPose(ArmMotionSystem.RightRole).Position.Y > 0.25f,
            "Microsleep onset did not let both arms become subtly heavier.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        checks += 3;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        expressions.SetExpressionImmediate("sleepy", 0.5f);
        Require(behaviours.RunBehaviour("startled"), "Startled did not start over a Sleepy baseline.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        Require(Mathf.IsEqualApprox(expressions.GetTargetWeight("sleepy"), 0.5f) &&
                Mathf.IsEqualApprox(expressions.GetWeight("sleepy"), 0.5f) &&
                Mathf.IsZeroApprox(expressions.GetTargetWeight("startled")),
            "Startled did not restore the previous Sleepy expression state.");
        checks += 2;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        target.IsActive = true;
        Require(behaviours.RunBehaviour("inspect"), "Target-loss Inspect setup failed.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.76f);
        target.IsActive = false;
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.03f);
        Require(behaviours.CurrentPhase == BehaviourPhase.Recover,
            "Inspect did not recover when its required target disappeared.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        Require(!eyes.ManualAttentionActive && motion.BodyPositionOffset.Length() < 0.001f,
            "Target loss during Inspect left attention or motion stuck.");
        checks += 3;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        target.IsActive = true;
        behaviours.DeterministicMode = true;
        Require(behaviours.RunBehaviour("notice"), "First deterministic Notice did not start.");
        var firstVariation = behaviours.DebugSnapshot;
        behaviours.Reset();
        Require(behaviours.RunBehaviour("notice"), "Second deterministic Notice did not start.");
        var secondVariation = behaviours.DebugSnapshot;
        Require(Mathf.IsEqualApprox(firstVariation.DurationScale, secondVariation.DurationScale) &&
                Mathf.IsEqualApprox(firstVariation.Intensity, secondVariation.Intensity),
            "Deterministic mode did not reproduce behaviour timing and intensity variation.");
        behaviours.Reset();
        checks += 3;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        behaviours.TargetProvider = target;
        behaviours.DeterministicMode = true;
        Require(behaviours.RunBehaviour("invisible_dot") &&
                behaviours.HasInternalTarget &&
                behaviours.InternalTargetSource == AttentionTargetSource.Imaginary &&
                ReferenceEquals(eyes.TargetProvider, behaviours.ActiveTarget),
            "Invisible Dot did not route an imaginary target through the generic attention system.");
        var dotStart = behaviours.ActiveTarget!.GlobalPosition;
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.76f);
        Require(behaviours.ActiveTarget is { IsActive: true, Source: AttentionTargetSource.Imaginary } &&
                behaviours.ActiveTarget.GlobalPosition.DistanceTo(dotStart) > 12 &&
                eyes.CurrentPupilDirection.Length() > 0.05f,
            "Invisible Dot's internal waypoint did not move naturally through the eye/head target contract.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        Require(!behaviours.HasInternalTarget && ReferenceEquals(eyes.TargetProvider, target) &&
                ReferenceEquals(motion.TargetProvider, target),
            "Invisible Dot completion did not release its internal target and restore the environment provider.");
        checks += 3;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("invisible_dot") && behaviours.HasInternalTarget &&
                behaviours.RunBehaviour("startled") && !behaviours.HasInternalTarget,
            "A reaction interruption did not clean up Invisible Dot's internal target.");
        Require(ReferenceEquals(eyes.TargetProvider, target) && ReferenceEquals(motion.TargetProvider, target),
            "Internal-target interruption did not restore both attention consumers.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        checks += 2;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("inspect_own_hand") &&
                behaviours.InternalTargetSource == AttentionTargetSource.Self &&
                behaviours.InternalTargetAttachedRole is ArmMotionSystem.LeftRole or ArmMotionSystem.RightRole,
            "Inspect Own Hand did not attach a self target to a semantic arm role.");
        var handBefore = behaviours.ActiveTarget!.GlobalPosition;
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.92f);
        var handAfter = behaviours.ActiveTarget!.GlobalPosition;
        Require(handAfter.DistanceTo(handBefore) > 1.0f,
            "A self-attached attention target did not follow the rig role's animated movement.");
        behaviours.Cancel();
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        Require(!behaviours.HasInternalTarget && arms.IsNeutral,
            "Inspect Own Hand recovery left its self target or arm pose active.");
        checks += 3;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("watch_offscreen") &&
                behaviours.InternalTargetSource == AttentionTargetSource.Offscreen &&
                Mathf.Abs(behaviours.ActiveTarget!.GlobalPosition.X - eyes.AttentionReferenceGlobalPosition.X) >
                    eyes.Configuration.Attention.NormalizationDistanceX,
            "Watch Off-Screen did not create a valid target beyond the visible attention boundary.");
        behaviours.Cancel();
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        checks++;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        Require(behaviours.RunBehaviour("invisible_dot"), "Invisible Dot arm-limit test did not start.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 1.82f);
        Require(new[] { arms.GetPose(ArmMotionSystem.LeftRole), arms.GetPose(ArmMotionSystem.RightRole) }
                .All(pose => Mathf.Abs(pose.RotationDegrees) <= 120.001f &&
                    Mathf.Abs(pose.Position.X) <= 80.001f && Mathf.Abs(pose.Position.Y) <= 80.001f),
            "Target-relative Arm Reach exceeded the generic configured runtime limits.");
        behaviours.Reset();
        checks += 2;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        behaviours.DeterministicMode = false;
        behaviours.SetRandomSeed(92841);
        Require(behaviours.RunBehaviour("invisible_dot"), "First fixed-seed Invisible Dot did not start.");
        var firstDotStart = behaviours.ActiveTarget!.GlobalPosition;
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 1.24f);
        var firstDotWaypoint = behaviours.ActiveTarget!.GlobalPosition;
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        behaviours.DeterministicMode = false;
        behaviours.SetRandomSeed(92841);
        Require(behaviours.RunBehaviour("invisible_dot"), "Second fixed-seed Invisible Dot did not start.");
        var secondDotStart = behaviours.ActiveTarget!.GlobalPosition;
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 1.24f);
        var secondDotWaypoint = behaviours.ActiveTarget!.GlobalPosition;
        Require(firstDotStart.DistanceTo(secondDotStart) < 0.001f &&
                firstDotWaypoint.DistanceTo(secondDotWaypoint) < 0.001f,
            $"Invisible Dot variation did not reproduce under the same fixed seed: " +
            $"start_delta={firstDotStart.DistanceTo(secondDotStart):0.0000}, " +
            $"waypoint_delta={firstDotWaypoint.DistanceTo(secondDotWaypoint):0.0000}.");
        AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions);
        behaviours.DeterministicMode = true;
        checks += 3;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        target.IsActive = true;
        motion.BreathingEnabled = false;
        var basesBefore = package.Rig.Nodes.ToDictionary(
            definition => definition.Id,
            definition => rig.TryGetBaseTransform(definition.Id, out var transform) ? transform : default,
            StringComparer.Ordinal);
        foreach (var id in required)
        {
            for (var iteration = 0; iteration < 50; iteration++)
            {
                Require(behaviours.RunBehaviour(id), $"Stress run rejected behaviour '{id}' iteration {iteration}.");
                AdvanceBehaviourUntilComplete(behaviours, eyes, motion, secondary, expressions, 8f);
                Require(arms.IsNeutral, $"Behaviour '{id}' iteration {iteration} did not clean up its arm layer.");
            }
        }

        Require(package.Rig.Nodes.All(definition =>
                rig.TryGetBaseTransform(definition.Id, out var after) && after == basesBefore[definition.Id]),
            "Repeated behaviours accumulated drift in runtime base transforms.");
        Require(motion.BodyPositionOffset.Length() < 0.001f &&
                motion.BehaviourHeadPositionOffset.Length() < 0.001f &&
                Mathf.Abs(motion.BehaviourHeadRotationOffset) < 0.001f &&
                !behaviours.HasInternalTarget &&
                !eyes.ManualAttentionActive &&
                arms.IsNeutral &&
                expressions.Resolved.MouthShape == "neutral" &&
                secondary.GetSnapshots().All(snapshot => Mathf.Abs(snapshot.DirectTargetRotation) < 0.001f),
            "Repeated behaviours left final body, arm, mouth, or antenna state outside neutral.");
        checks += 2;

        ResetBehaviourTestState(rig, eyes, motion, secondary, expressions, behaviours);
        target.IsActive = true;
        behaviours.DeterministicMode = true;
        Require(behaviours.RunBehaviour("double_take"), "Double Take did not start.");
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.52f);
        var firstLookSpeed = eyes.TrackingSpeedMultiplier;
        AdvanceBehaviourSystems(behaviours, eyes, motion, secondary, expressions, 0.58f);
        var secondLookSpeed = eyes.TrackingSpeedMultiplier;
        Require(secondLookSpeed > firstLookSpeed * 1.5f,
            "Double Take's second attention shift was not measurably faster than its first.");
        Require(arms.IsNeutral, "Double Take introduced deliberate arm motion despite its eye/head-only design.");
        behaviours.Reset();
        checks += 3;

        eyes.TargetProvider = target;
        motion.TargetProvider = target;
        behaviours.TargetProvider = target;
        motion.BreathingEnabled = true;
        return checks;
    }

    private static float ArmPoseMagnitude(RigLayerTransform pose) =>
        pose.Position.Length() + Mathf.Abs(pose.RotationDegrees);

    private static void ResetBehaviourTestState(
        RuntimeRig rig,
        EyeAttentionSystem eyes,
        CoreMotionSystem motion,
        SecondaryMotionSystem secondary,
        ExpressionManager expressions,
        BehaviourRunner behaviours)
    {
        behaviours.Reset();
        expressions.ClearAllExpressionsImmediate();
        eyes.TrackingSpeedMultiplier = 1;
        eyes.CenterEyes();
        motion.ResetMotion();
        rig.GetNodeOrNull<ArmMotionSystem>("ArmMotionSystem")?.ResetMotion();
        secondary.AntennaReset();
        rig.ResetAll();
    }

    private static void AdvanceBehaviourUntilComplete(
        BehaviourRunner behaviours,
        EyeAttentionSystem eyes,
        CoreMotionSystem motion,
        SecondaryMotionSystem secondary,
        ExpressionManager expressions,
        float timeout = 8f)
    {
        var elapsed = 0f;
        while (behaviours.IsRunning && elapsed < timeout)
        {
            const float step = 0.04f;
            behaviours.Advance(step);
            expressions.Advance(step);
            eyes.Advance(step);
            motion.Advance(step);
            motion.GetParent()?.GetNodeOrNull<ArmMotionSystem>("ArmMotionSystem")?.Advance(step);
            secondary.Advance(step);
            elapsed += step;
        }

        Require(!behaviours.IsRunning, $"Behaviour '{behaviours.CurrentBehaviour}' exceeded the {timeout:0.0}s smoke-test timeout.");
    }

    private static void AdvanceBehaviourSystems(
        BehaviourRunner behaviours,
        EyeAttentionSystem eyes,
        CoreMotionSystem motion,
        SecondaryMotionSystem secondary,
        ExpressionManager expressions,
        float duration)
    {
        var remaining = duration;
        while (remaining > 0)
        {
            var step = Mathf.Min(remaining, 0.02f);
            behaviours.Advance(step);
            expressions.Advance(step);
            eyes.Advance(step);
            motion.Advance(step);
            motion.GetParent()?.GetNodeOrNull<ArmMotionSystem>("ArmMotionSystem")?.Advance(step);
            secondary.Advance(step);
            remaining -= step;
        }
    }
}
