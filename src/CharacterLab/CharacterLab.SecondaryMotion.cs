using DesktopBuddy.Animation;
using DesktopBuddy.CharacterPackages;
using Godot;

namespace DesktopBuddy.CharacterLab;

public partial class CharacterLab
{
    private SecondaryMotionSystem _secondary = null!;
    private Label _secondaryReadout = null!;

    private Control BuildSecondaryMotionInspector()
    {
        var panel = MakePanel(PanelBackground, 12);
        var margin = MakeMargin(16);
        panel.AddChild(margin);
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 9);
        margin.AddChild(stack);

        stack.AddChild(MakeLabel("SECONDARY MOTION", 11, Accent));
        var status = _secondary.Diagnostics.Count == 0
            ? $"{_secondary.GetSnapshots().Count} configured chain stages resolved"
            : string.Join("\n", _secondary.Diagnostics);
        var statusLabel = MakeLabel(status, 11, _secondary.Diagnostics.Count == 0 ? TextMuted : new Color("ff8b78"));
        statusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(statusLabel);

        var enabled = new CheckButton
        {
            Text = "Secondary Motion ON/OFF",
            ButtonPressed = _secondary.SimulationEnabled
        };
        enabled.Toggled += value => _secondary.SimulationEnabled = value;
        stack.AddChild(enabled);
        var freezeHint = MakeLabel("Off clears only spring offsets; the current direct pose remains active.", 10, TextMuted);
        freezeHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(freezeHint);
        stack.AddChild(MakeSeparator());

        stack.AddChild(MakeLabel("DIRECT POSE", 10, Accent));
        stack.AddChild(MakeButtonRow(
            ("Perk", _secondary.AntennaPerk),
            ("Droop", _secondary.AntennaDroop)));
        stack.AddChild(MakeButtonRow(
            ("Forward", _secondary.AntennaForward),
            ("Bounce", _secondary.AntennaBounce)));
        stack.AddChild(MakeButtonRow(
            ("Asymmetry Left", () => _secondary.AntennaAsymmetry(true)),
            ("Asymmetry Right", () => _secondary.AntennaAsymmetry(false))));
        stack.AddChild(MakeButton("Reset Pose", _secondary.AntennaReset));
        stack.AddChild(MakeSeparator());

        stack.AddChild(MakeLabel("LIVE TUNING MULTIPLIERS", 10, Accent));
        var strength = AddTransformRow(stack, "Spring Strength", 0.25, 2, 0.05);
        strength.Value = 1;
        strength.ValueChanged += value => _secondary.StiffnessMultiplier = (float)value;
        var damping = AddTransformRow(stack, "Damping", 0.25, 2, 0.05);
        damping.Value = 1;
        damping.ValueChanged += value => _secondary.DampingMultiplier = (float)value;
        var response = AddTransformRow(stack, "Response Strength", 0, 2, 0.05);
        response.Value = 1;
        response.ValueChanged += value => _secondary.ResponseMultiplier = (float)value;
        var tuningHint = MakeLabel("These are development multipliers. Character package values remain the source of truth.", 10, TextMuted);
        tuningHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(tuningHint);
        stack.AddChild(MakeSeparator());

        stack.AddChild(MakeLabel("LIVE CHAIN STATE", 10, Accent));
        _secondaryReadout = MakeLabel(string.Empty, 10, TextMuted);
        _secondaryReadout.CustomMinimumSize = new Vector2(0, 140);
        stack.AddChild(_secondaryReadout);
        return panel;
    }

    private void UpdateSecondaryMotionReadout()
    {
        if (_secondaryReadout is null || !IsInstanceValid(_secondaryReadout))
        {
            return;
        }

        var lines = _secondary.GetSnapshots().Select(snapshot =>
            $"{snapshot.Role.Replace("secondary_expression_", string.Empty)}[{snapshot.Stage}] " +
            $"pose {snapshot.DirectRotation:+0.00;-0.00;0.00}°→{snapshot.DirectTargetRotation:+0.00;-0.00;0.00}°  " +
            $"spring {snapshot.SpringRotation:+0.00;-0.00;0.00}°  vel {snapshot.SpringVelocity:+0.0;-0.0;0.0}  " +
            (snapshot.Active ? "ACTIVE" : "calm"));
        _secondaryReadout.Text = $"Simulation {(_secondary.SimulationEnabled ? "ON" : "OFF")}\n" + string.Join("\n", lines);
    }

    private async void CaptureSecondaryPreview()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _inspectorTabs.CurrentTab = 3;
        _overlay.Visible = false;
        _attentionOverlay.ShowDebug = false;
        _motion.BreathingEnabled = false;
        _secondary.SimulationEnabled = true;
        SetSimulatedTargetEnabled(false);

        _secondary.AntennaReset();
        await ToSignal(GetTree().CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);
        SaveViewportCapture("res://artifacts/milestone5-neutral.png");

        _secondary.AntennaPerk();
        await ToSignal(GetTree().CreateTimer(0.8), SceneTreeTimer.SignalName.Timeout);
        SaveViewportCapture("res://artifacts/milestone5-perk.png");

        _secondary.AntennaDroop();
        await ToSignal(GetTree().CreateTimer(0.8), SceneTreeTimer.SignalName.Timeout);
        SaveViewportCapture("res://artifacts/milestone5-droop.png");

        _secondary.AntennaAsymmetry(true);
        await ToSignal(GetTree().CreateTimer(0.8), SceneTreeTimer.SignalName.Timeout);
        SaveViewportCapture("res://artifacts/milestone5-asymmetric.png");

        _secondary.AntennaReset();
        _simulatedTarget.GlobalPosition = _rig.GlobalPosition + new Vector2(-260, -55);
        _targetPlaced = true;
        _simulatedTargetToggle.SetPressedNoSignal(true);
        SetSimulatedTargetEnabled(true);
        await ToSignal(GetTree().CreateTimer(0.75), SceneTreeTimer.SignalName.Timeout);
        _simulatedTarget.GlobalPosition = _rig.GlobalPosition + new Vector2(260, -55);
        await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        _motion.RunInspectSequence();
        await ToSignal(GetTree().CreateTimer(4.4), SceneTreeTimer.SignalName.Timeout);

        GD.Print("BUDDY_SECONDARY_CAPTURE_OK files=artifacts/milestone5-neutral.png,artifacts/milestone5-perk.png,artifacts/milestone5-droop.png,artifacts/milestone5-asymmetric.png");
        GetTree().Quit();
    }

    private static int ValidateSecondaryMotion(
        LoadedCharacterPackage package,
        RuntimeRig rig,
        SecondaryMotionSystem secondary)
    {
        var checks = 0;
        var configuration = package.Manifest.SecondaryMotion;
        Require(configuration.Enabled && configuration.Components.Count >= 2 &&
                configuration.Components.Values.All(component => component.Descendants.Count > 0),
            "Secondary motion configuration or its two-stage chains did not load.");
        Require(secondary.HasComponents && secondary.Diagnostics.Count == 0 && secondary.GetSnapshots().Count >= 4,
            "Configured semantic secondary roles did not resolve into root and descendant stages.");
        checks += 2;

        var missingRoles = package.Manifest.SemanticRoles
            .Where(pair => pair.Key != SecondaryMotionSystem.LeftRole && pair.Key != SecondaryMotionSystem.RightRole)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var incompleteManifest = new CharacterManifest
        {
            SchemaVersion = package.Manifest.SchemaVersion,
            Id = "smoke-missing-secondary",
            DisplayName = package.Manifest.DisplayName,
            Rig = package.Manifest.Rig,
            SemanticRoles = missingRoles,
            EyeAttention = package.Manifest.EyeAttention,
            Motion = package.Manifest.Motion,
            Breathing = package.Manifest.Breathing,
            SecondaryMotion = configuration
        };
        var incompleteRig = new RuntimeRig(new LoadedCharacterPackage(
            package.PackageDirectory,
            incompleteManifest,
            package.Rig));
        var incompleteSecondary = new SecondaryMotionSystem(incompleteRig, reportErrors: false);
        incompleteRig.AddChild(incompleteSecondary);
        incompleteSecondary.Advance(0.02f);
        Require(!incompleteSecondary.HasComponents && incompleteSecondary.Diagnostics.Count >= 2,
            "Missing secondary roles did not degrade safely with diagnostics.");
        incompleteRig.Free();
        checks++;

        secondary.SimulationEnabled = true;
        secondary.AntennaReset();
        var headId = package.Manifest.SemanticRoles[CoreMotionSystem.HeadRole];
        rig.SetLayerTransform(
            headId,
            RigTransformLayer.Behaviour,
            new RigLayerTransform(new Vector2(4, -1), 7, Vector2.One));
        secondary.Advance(0.02f);
        var response = secondary.GetSnapshots();
        Require(response.Any(snapshot => Mathf.Abs(snapshot.SpringRotation) > 0.05f),
            "Parent motion above threshold did not produce a secondary response.");
        Require(response.Any(snapshot => snapshot.Stage == 1 && Mathf.Abs(snapshot.SpringRotation) > 0.02f),
            "A configured descendant did not react after its root stage.");
        Require(response.All(snapshot =>
        {
            var component = configuration.Components[snapshot.Role];
            var limit = snapshot.Stage == 0
                ? component.MaxRotation
                : component.Descendants[snapshot.Stage - 1].MaxRotation;
            return float.IsFinite(snapshot.SpringRotation) && float.IsFinite(snapshot.SpringVelocity) &&
                Mathf.Abs(snapshot.SpringRotation) <= limit + 0.001f;
        }), "Secondary spring response escaped a configured limit or became non-finite.");
        checks += 3;

        rig.ClearLayer(headId, RigTransformLayer.Behaviour);
        secondary.Advance(0.02f);
        AdvanceSecondary(secondary, 2.2f);
        Require(secondary.GetSnapshots().All(snapshot =>
                Mathf.Abs(snapshot.SpringRotation) < 0.03f && Mathf.Abs(snapshot.SpringVelocity) < 0.2f),
            "Secondary simulation did not converge toward rest after parent motion stopped.");
        checks++;

        secondary.AntennaReset();
        rig.SetLayerTransform(
            headId,
            RigTransformLayer.Behaviour,
            new RigLayerTransform(new Vector2(0.04f, 0.02f), 0.04f, Vector2.One));
        secondary.Advance(0.02f);
        Require(secondary.GetSnapshots().All(snapshot => Mathf.Abs(snapshot.SpringRotation) < 0.001f),
            "Parent motion below configured thresholds produced a significant response.");
        rig.ClearLayer(headId, RigTransformLayer.Behaviour);
        secondary.SnapToCurrentPose();
        checks++;

        secondary.AntennaPerk();
        AdvanceSecondary(secondary, 0.45f);
        var perkRoot = secondary.GetSnapshots().First(snapshot => snapshot.Stage == 0);
        Require(Mathf.Abs(perkRoot.DirectRotation) > 1 &&
                Mathf.Abs(rig.GetLayerTransform(perkRoot.NodeId, RigTransformLayer.DirectPose).RotationDegrees) > 1,
            "Perk did not create an independent direct-pose layer.");
        secondary.AntennaBounce();
        secondary.Advance(0.02f);
        Require(secondary.GetSnapshots().Any(snapshot => Mathf.Abs(snapshot.SpringRotation) > 0.01f),
            "The impulse-based secondary bounce produced no spring response.");
        secondary.SimulationEnabled = false;
        Require(secondary.GetSnapshots().All(snapshot => Mathf.Abs(snapshot.SpringRotation) < 0.001f) &&
                Mathf.Abs(rig.GetLayerTransform(perkRoot.NodeId, RigTransformLayer.DirectPose).RotationDegrees) > 1,
            "Disabling simulation did not clear spring offsets while preserving direct pose.");
        checks += 3;

        secondary.SimulationEnabled = true;
        secondary.AntennaReset();
        rig.SetLayerTransform(
            headId,
            RigTransformLayer.Behaviour,
            new RigLayerTransform(new Vector2(10000, -10000), 1000, Vector2.One));
        secondary.Advance(0.5f);
        Require(secondary.GetSnapshots().All(snapshot =>
                float.IsFinite(snapshot.DirectRotation) && float.IsFinite(snapshot.SpringRotation) &&
                float.IsFinite(snapshot.SpringVelocity)),
            "A teleport-sized input or clamped delta produced an invalid transform.");
        rig.ClearLayer(headId, RigTransformLayer.Behaviour);
        secondary.SnapToCurrentPose();
        checks++;

        secondary.TimeScale = 0.25f;
        secondary.AntennaBounce();
        secondary.Advance(0.02f * secondary.TimeScale);
        secondary.TimeScale = 2f;
        AdvanceSecondary(secondary, 0.8f);
        Require(secondary.GetSnapshots().All(snapshot =>
                float.IsFinite(snapshot.SpringRotation) && float.IsFinite(snapshot.SpringVelocity)),
            "Changing secondary time scale left invalid spring state.");
        checks++;

        secondary.AntennaPerk();
        secondary.AntennaBounce();
        secondary.Advance(0.02f);
        rig.ResetAll();
        Require(secondary.GetSnapshots().All(snapshot =>
                Mathf.Abs(snapshot.DirectRotation) < 0.001f && Mathf.Abs(snapshot.DirectTargetRotation) < 0.001f &&
                Mathf.Abs(snapshot.SpringRotation) < 0.001f && Mathf.Abs(snapshot.SpringVelocity) < 0.001f),
            "Rig reset did not clear direct pose, spring offset, and secondary velocity.");
        checks++;

        secondary.TimeScale = 1;
        secondary.SimulationEnabled = configuration.Enabled;
        return checks;
    }

    private static void AdvanceSecondary(SecondaryMotionSystem secondary, float duration)
    {
        var remaining = duration;
        while (remaining > 0)
        {
            var step = Mathf.Min(remaining, 0.01f);
            secondary.Advance(step);
            remaining -= step;
        }
    }
}
