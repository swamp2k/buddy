using DesktopBuddy.Animation;
using DesktopBuddy.Attention;
using DesktopBuddy.CharacterPackages;
using Godot;

namespace DesktopBuddy.CharacterLab;

public partial class CharacterLab
{
    private CoreMotionSystem _motion = null!;
    private Label _motionReadout = null!;
    private SpinBox _motionIntensity = null!;

    private Control BuildCoreMotionInspector()
    {
        var panel = MakePanel(PanelBackground, 12);
        var margin = MakeMargin(16);
        panel.AddChild(margin);
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 9);
        margin.AddChild(stack);

        stack.AddChild(MakeLabel("CORE MOTION", 11, Accent));
        var status = _motion.Diagnostics.Count == 0
            ? "Head and body motion roles resolved"
            : string.Join("\n", _motion.Diagnostics);
        var statusLabel = MakeLabel(status, 11, _motion.Diagnostics.Count == 0 ? TextMuted : new Color("ff8b78"));
        statusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(statusLabel);
        stack.AddChild(MakeSeparator());

        _motionIntensity = AddTransformRow(stack, "Motion Intensity", 0.1, 1, 0.05);
        _motionIntensity.Value = 0.75;

        var speedRow = new HBoxContainer();
        speedRow.AddThemeConstantOverride("separation", 8);
        var speedLabel = MakeLabel("Animation Speed", 11, TextMuted);
        speedLabel.CustomMinimumSize = new Vector2(118, 0);
        speedLabel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        speedRow.AddChild(speedLabel);
        var speed = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var label in new[] { "0.1x", "0.25x", "0.5x", "1x", "2x" })
        {
            speed.AddItem(label);
        }
        speed.Select(3);
        speed.ItemSelected += index =>
        {
            var value = new[] { 0.1f, 0.25f, 0.5f, 1f, 2f }[(int)index];
            _motion.TimeScale = value;
            _eyes.TimeScale = value;
            _secondary.TimeScale = value;
        };
        speedRow.AddChild(speed);
        stack.AddChild(speedRow);

        var breathing = new CheckButton { Text = "Breathing", ButtonPressed = _motion.BreathingEnabled };
        breathing.Toggled += enabled => _motion.BreathingEnabled = enabled;
        stack.AddChild(breathing);
        stack.AddChild(MakeSeparator());

        stack.AddChild(MakeLabel("HEAD / BALANCE", 10, Accent));
        stack.AddChild(MakeButtonRow(
            ("Tilt Left", () => _motion.PlayHeadTilt(-1, MotionIntensity())),
            ("Tilt Right", () => _motion.PlayHeadTilt(1, MotionIntensity()))));
        stack.AddChild(MakeButtonRow(
            ("Lean Left", () => _motion.PlayLean(-1, MotionIntensity())),
            ("Lean Right", () => _motion.PlayLean(1, MotionIntensity()))));

        stack.AddChild(MakeLabel("BODY", 10, Accent));
        stack.AddChild(MakeButtonRow(
            ("Squash", () => _motion.PlaySquash(MotionIntensity())),
            ("Stretch", () => _motion.PlayStretch(MotionIntensity()))));
        stack.AddChild(MakeButtonRow(
            ("Bounce", () => _motion.PlayBounce(MotionIntensity())),
            ("Recoil", () => _motion.PlayRecoil(1, MotionIntensity()))));
        stack.AddChild(MakeButton("Settle", () => _motion.Settle()));

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("COMPOSED TEST", 10, Accent));
        stack.AddChild(MakeButton("Run Inspect Sequence", RunInspectFromLab));
        var hint = MakeLabel("Creates a target if needed. Remove it during the lean to test graceful interruption.", 10, TextMuted);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(hint);

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("LIVE MOTION STATE", 10, Accent));
        _motionReadout = MakeLabel(string.Empty, 10, TextMuted);
        _motionReadout.CustomMinimumSize = new Vector2(0, 170);
        stack.AddChild(_motionReadout);
        return panel;
    }

    private static Control MakeButtonRow(params (string Text, Action Action)[] buttons)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        foreach (var (text, action) in buttons)
        {
            row.AddChild(MakeButton(text, action));
        }

        return row;
    }

    private float MotionIntensity() => _motionIntensity is null ? 0.75f : (float)_motionIntensity.Value;

    private void RunInspectFromLab()
    {
        if (!_simulatedTarget.IsActive)
        {
            ResetSimulatedTarget();
            _simulatedTargetToggle.SetPressedNoSignal(true);
            SetSimulatedTargetEnabled(true);
        }

        _motion.RunInspectSequence();
    }

    private void ReleaseInspectTargetFromLab()
    {
        if (_simulatedTargetToggle is not null && IsInstanceValid(_simulatedTargetToggle))
        {
            _simulatedTargetToggle.SetPressedNoSignal(false);
        }

        SetSimulatedTargetEnabled(false);
    }

    private void UpdateCoreMotionReadout()
    {
        if (_motionReadout is null || !IsInstanceValid(_motionReadout))
        {
            return;
        }

        var headFinal = ResolveMotionRoleTransform(CoreMotionSystem.HeadRole);
        var bodyFinal = ResolveMotionRoleTransform(CoreMotionSystem.BodyRole);
        _motionReadout.Text =
            $"Active  {_motion.ActivePrimitive} [{_motion.ActivePriority}]  {_motion.PrimitiveProgress:P0}\n" +
            $"Attention head  pos {FormatVector(_eyes.HeadPositionOffset)} rot {_eyes.HeadRotationOffset:+0.00;-0.00;0.00}°\n" +
            $"Behaviour head  pos {FormatVector(_motion.BehaviourHeadPositionOffset)} rot {_motion.BehaviourHeadRotationOffset:+0.00;-0.00;0.00}°\n" +
            $"Final head  pos {FormatVector(headFinal.Position)} rot {headFinal.Rotation:+0.00;-0.00;0.00}°\n" +
            $"Breathing  pos {FormatVector(_motion.BreathingPositionOffset)} scale {FormatVector(_motion.BreathingScaleOffset)}\n" +
            $"Body lean  pos {FormatVector(_motion.BodyPositionOffset)} rot {_motion.BodyRotationOffset:+0.00;-0.00;0.00}°\n" +
            $"Body scale  {FormatVector(_motion.BodyScaleOffset)}\n" +
            $"Final body  pos {FormatVector(bodyFinal.Position)} rot {bodyFinal.Rotation:+0.00;-0.00;0.00}° scale {FormatVector(bodyFinal.Scale)}";
    }

    private (Vector2 Position, float Rotation, Vector2 Scale) ResolveMotionRoleTransform(string role)
    {
        if (_rig.Package.Manifest.SemanticRoles.TryGetValue(role, out var nodeId) && _rig.TryGetNode(nodeId, out var node))
        {
            return (node.Position, node.RotationDegrees, node.Scale);
        }

        return (Vector2.Zero, 0, Vector2.One);
    }

    private static string FormatVector(Vector2 value) => $"{value.X:+0.00;-0.00;0.00}, {value.Y:+0.00;-0.00;0.00}";

    private async void CaptureMotionPreview()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _inspectorTabs.CurrentTab = 2;
        _overlay.Visible = false;
        _attentionOverlay.ShowDebug = false;
        SetSimulatedTargetEnabled(false);

        await ToSignal(GetTree().CreateTimer(1.15), SceneTreeTimer.SignalName.Timeout);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SaveViewportCapture("res://artifacts/milestone4-neutral-breathing.png");

        ResetSimulatedTarget();
        _simulatedTargetToggle.SetPressedNoSignal(true);
        SetSimulatedTargetEnabled(true);
        await ToSignal(GetTree().CreateTimer(0.18), SceneTreeTimer.SignalName.Timeout);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SaveViewportCapture("res://artifacts/milestone4-target-focused.png");

        _motion.RunInspectSequence();
        await ToSignal(GetTree().CreateTimer(1.18), SceneTreeTimer.SignalName.Timeout);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SaveViewportCapture("res://artifacts/milestone4-full-inspect.png");

        await ToSignal(GetTree().CreateTimer(3.55), SceneTreeTimer.SignalName.Timeout);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SaveViewportCapture("res://artifacts/milestone4-returned-neutral.png");
        GD.Print("BUDDY_MOTION_CAPTURE_OK files=artifacts/milestone4-neutral-breathing.png,artifacts/milestone4-target-focused.png,artifacts/milestone4-full-inspect.png,artifacts/milestone4-returned-neutral.png");
        GetTree().Quit();
    }

    private static int ValidateCoreMotion(
        LoadedCharacterPackage package,
        RuntimeRig rig,
        EyeAttentionSystem eyes,
        CoreMotionSystem motion)
    {
        var checks = 0;
        var configuration = package.Manifest.Motion;
        Require(configuration.HeadTiltMax > 0 && configuration.BodyLeanMax > 0 &&
                package.Manifest.Breathing.CycleMax >= package.Manifest.Breathing.CycleMin,
            "Motion and breathing configuration did not load valid character limits.");
        checks++;

        var fallbackManifest = new CharacterManifest
        {
            SchemaVersion = package.Manifest.SchemaVersion,
            Id = "smoke-motion-defaults",
            DisplayName = package.Manifest.DisplayName,
            Rig = package.Manifest.Rig,
            SemanticRoles = package.Manifest.SemanticRoles,
            EyeAttention = package.Manifest.EyeAttention
        };
        var fallbackRig = new RuntimeRig(new LoadedCharacterPackage(
            package.PackageDirectory,
            fallbackManifest,
            package.Rig));
        var fallbackMotion = new CoreMotionSystem(fallbackRig, reportErrors: false, randomSeed: 5);
        fallbackRig.AddChild(fallbackMotion);
        Require(fallbackMotion.Configuration.HeadTiltMax > 0 &&
                fallbackMotion.BreathingConfiguration.CycleMin > 0 &&
                fallbackMotion.Diagnostics.Count == 0,
            "Missing optional motion configuration did not use safe defaults.");
        fallbackRig.Free();
        checks++;

        motion.BreathingEnabled = false;
        motion.PlayHeadTilt(1, 1, 1);
        motion.Advance(0.34f);
        Require(Mathf.Abs(motion.BehaviourHeadRotationOffset) <= configuration.HeadTiltMax + 0.001f,
            "Head tilt exceeded its character-configured limit.");
        checks++;

        motion.Settle(0.25f);
        AdvanceMotion(motion, 0.5f);
        motion.PlayLean(-1, 1, 1);
        motion.Advance(0.34f);
        Require(Mathf.Abs(motion.BodyRotationOffset) <= configuration.BodyLeanMax + 0.001f &&
                Mathf.Abs(motion.BodyPositionOffset.X) <= configuration.BodyLeanDistance + 0.001f,
            "Body lean exceeded its character-configured angular or positional limit.");
        checks++;

        motion.Settle(0.25f);
        AdvanceMotion(motion, 0.5f);
        motion.PlaySquash(1, 1);
        motion.Advance(0.34f);
        Require(motion.BodyScaleOffset.Y >= 1 - configuration.SquashMax - 0.001f &&
                motion.BodyScaleOffset.X <= 1 + configuration.SquashMax * 0.55f + 0.001f,
            "Squash escaped configured scale safety limits.");
        motion.Settle(0.25f);
        AdvanceMotion(motion, 0.5f);
        motion.PlayStretch(1, 1);
        motion.Advance(0.34f);
        Require(motion.BodyScaleOffset.Y <= 1 + configuration.StretchMax + 0.001f &&
                motion.BodyScaleOffset.X >= 1 - configuration.StretchMax * 0.35f - 0.001f,
            "Stretch escaped configured scale safety limits.");
        checks += 2;

        AdvanceMotion(motion, 1.2f);
        Require(motion.ActivePrimitive == "None" &&
                motion.BodyPositionOffset.Length() < 0.001f &&
                Mathf.Abs(motion.BehaviourHeadRotationOffset) < 0.001f,
            "Primitive completion did not return behaviour offsets to neutral.");
        checks++;

        motion.PlayLean(1, 1, 1);
        motion.Advance(0.25f);
        motion.Settle(0.35f);
        AdvanceMotion(motion, 0.5f);
        Require(motion.BodyPositionOffset.Length() < 0.001f &&
                Mathf.Abs(motion.BodyRotationOffset) < 0.001f &&
                motion.BodyScaleOffset.IsEqualApprox(Vector2.One),
            "Settle did not damp behaviour offsets back near neutral.");
        checks++;

        var bodyId = package.Manifest.SemanticRoles[CoreMotionSystem.BodyRole];
        Require(rig.TryGetBaseTransform(bodyId, out var baseBeforeBreathing), "Body base transform is unavailable.");
        motion.BreathingEnabled = true;
        motion.Advance(package.Manifest.Breathing.CycleMin * 0.5f);
        Require(rig.TryGetBaseTransform(bodyId, out var baseAfterBreathing) && baseBeforeBreathing == baseAfterBreathing,
            "Breathing permanently altered the runtime base transform.");
        Require(!motion.BreathingScaleOffset.IsEqualApprox(Vector2.One),
            "Breathing did not produce a micro-motion scale offset.");
        motion.PlayStretch(1, 1);
        motion.Advance(0.34f);
        var finalBodyScale = rig.Nodes[bodyId].Scale / baseBeforeBreathing.Scale;
        Require(finalBodyScale.Y <= 1 + configuration.StretchMax + 0.001f &&
                finalBodyScale.X >= 1 - configuration.StretchMax * 0.35f - 0.001f,
            "Composed breathing and stretch escaped configured final scale safety limits.");
        checks += 4;

        motion.BreathingEnabled = false;
        motion.ResetMotion();
        eyes.CenterEyes();
        eyes.SetManualAttentionDirection(Vector2.Right);
        eyes.Advance(1);
        motion.PlayHeadTilt(1, 0.7f, 1);
        motion.Advance(0.3f);
        var headId = package.Manifest.SemanticRoles[CoreMotionSystem.HeadRole];
        var attentionLayer = rig.GetLayerTransform(headId, RigTransformLayer.Attention);
        var behaviourLayer = rig.GetLayerTransform(headId, RigTransformLayer.Behaviour);
        Require(rig.TryGetBaseTransform(headId, out var headBase), "Head base transform is unavailable.");
        var finalHead = rig.Nodes[headId];
        Require(Mathf.Abs(attentionLayer.RotationDegrees) > 0.01f &&
                Mathf.Abs(behaviourLayer.RotationDegrees) > 0.01f &&
                Mathf.IsEqualApprox(
                    finalHead.RotationDegrees,
                    headBase.RotationDegrees + attentionLayer.RotationDegrees + behaviourLayer.RotationDegrees),
            "Attention and behaviour head offsets overwrote rather than composed with the base transform.");
        checks += 2;

        motion.ResetMotion();
        eyes.CenterEyes();
        rig.ResetAll();
        var packageBody = package.Rig.Nodes.First(definition => definition.Id == bodyId).Transform;
        Require(rig.Nodes[bodyId].Position.IsEqualApprox(new Vector2(packageBody.X, packageBody.Y)) &&
                rig.Nodes[bodyId].Scale.IsEqualApprox(new Vector2(packageBody.ScaleX, packageBody.ScaleY)),
            "Reset Entire Rig did not restore package defaults after layered motion.");
        checks++;

        var target = new MutableAttentionTarget
        {
            IsActive = true,
            GlobalPosition = rig.GlobalPosition + new Vector2(220, -70)
        };
        motion.TargetProvider = target;
        Require(motion.RunInspectSequence(), "Inspect sequence rejected an active attention target.");
        AdvanceMotion(motion, configuration.InspectInterestDelay + configuration.InspectTiltDuration * 0.5f);
        Require(motion.InspectPhase is InspectMotionPhase.HeadTilt or InspectMotionPhase.BodyLean,
            "Inspect sequence did not progress from notice into curiosity motion.");
        target.IsActive = false;
        AdvanceMotion(motion, 2.5f);
        Require(motion.InspectPhase == InspectMotionPhase.Inactive &&
                motion.BodyPositionOffset.Length() < 0.001f &&
                Mathf.Abs(motion.BehaviourHeadRotationOffset) < 0.001f,
            "Interrupted inspect left an active phase or non-neutral motion offset.");
        checks += 3;

        motion.TargetProvider = null;
        motion.BreathingEnabled = true;
        return checks;
    }

    private static void AdvanceMotion(CoreMotionSystem motion, float duration)
    {
        var remaining = duration;
        while (remaining > 0)
        {
            var step = Mathf.Min(remaining, 0.02f);
            motion.Advance(step);
            remaining -= step;
        }
    }
}
