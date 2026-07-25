using DesktopBuddy.Animation;
using DesktopBuddy.Attention;
using DesktopBuddy.CharacterPackages;
using DesktopBuddy.Expressions;
using Godot;

namespace DesktopBuddy.CharacterLab;

public partial class CharacterLab
{
    private ExpressionManager _expressions = null!;
    private ExpressionRigDriver _expressionDriver = null!;
    private readonly Dictionary<string, HSlider> _expressionSliders = new(StringComparer.Ordinal);
    private Label _expressionReadout = null!;

    private Control BuildExpressionInspector()
    {
        var panel = MakePanel(PanelBackground, 12);
        var margin = MakeMargin(16);
        panel.AddChild(margin);
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 8);
        margin.AddChild(stack);

        stack.AddChild(MakeLabel("EXPRESSIONS", 11, Accent));
        var status = _expressionDriver.Diagnostics.Count == 0
            ? $"{_expressions.Definitions.Expressions.Count} package-defined expressions"
            : string.Join("\n", _expressionDriver.Diagnostics);
        var statusLabel = MakeLabel(status, 11,
            _expressionDriver.Diagnostics.Count == 0 ? TextMuted : new Color("ff8b78"));
        statusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(statusLabel);

        var preset = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        preset.AddItem("Choose preset…");
        foreach (var (id, definition) in _expressions.Definitions.Expressions)
        {
            preset.AddItem(definition.DisplayName);
            preset.SetItemMetadata(preset.ItemCount - 1, id);
        }

        preset.ItemSelected += index =>
        {
            if (index > 0)
            {
                _expressions.SetPreset(preset.GetItemMetadata((int)index).AsString());
            }
        };
        stack.AddChild(preset);

        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 6);
        actionRow.AddChild(MakeButton("Clear All", _expressions.ClearAllExpressions));
        var holdNeutral = new CheckButton { Text = "Hold Neutral", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        holdNeutral.Toggled += held => _expressions.HoldNeutral = held;
        actionRow.AddChild(holdNeutral);
        stack.AddChild(actionRow);

        var smallScale = new CheckButton { Text = "120 px preview" };
        smallScale.Toggled += enabled => _rig.Scale = Vector2.One * (enabled ? 0.24f : 0.92f);
        stack.AddChild(smallScale);
        stack.AddChild(MakeSeparator());

        foreach (var (id, definition) in _expressions.Definitions.Expressions)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            var label = MakeLabel(definition.DisplayName, 11, TextMuted);
            label.CustomMinimumSize = new Vector2(76, 0);
            row.AddChild(label);
            var slider = new HSlider
            {
                MinValue = 0,
                MaxValue = 1,
                Step = 0.01,
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            slider.ValueChanged += value => _expressions.SetExpression(id, (float)value);
            row.AddChild(slider);
            _expressionSliders[id] = slider;
            stack.AddChild(row);
        }

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("RESOLVED STATE", 10, Accent));
        _expressionReadout = MakeLabel(string.Empty, 10, TextMuted);
        _expressionReadout.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _expressionReadout.CustomMinimumSize = new Vector2(0, 250);
        stack.AddChild(_expressionReadout);

        var note = MakeLabel(
            "Sliders blend. Presets transition all other targets to zero. Hold Neutral preserves weights while showing the package base pose.",
            10,
            TextMuted);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(note);
        return panel;
    }

    private void UpdateExpressionReadout()
    {
        if (_expressionReadout is null || !IsInstanceValid(_expressionReadout))
        {
            return;
        }

        foreach (var (id, slider) in _expressionSliders)
        {
            slider.SetValueNoSignal(_expressions.GetWeight(id));
        }

        var state = _expressions.Resolved;
        var active = state.ActiveWeights.Count == 0
            ? "none"
            : string.Join(", ", state.ActiveWeights
                .OrderByDescending(pair => pair.Value)
                .Select(pair => $"{pair.Key} {pair.Value:0.00}"));
        var eye = state.GetChannel("eye_openness", 1) +
            state.GetChannel("eye_widen") - state.GetChannel("eye_squint");
        _expressionReadout.Text =
            $"Active  {active}\n" +
            $"Eyes    openness {Mathf.Clamp(eye, 0, 1.2f):0.00}  widen {state.GetChannel("eye_widen"):0.00}  squint {state.GetChannel("eye_squint"):0.00}\n" +
            $"Brows   L y {state.GetChannel("brow_left_y"):+0.0;-0.0;0.0} r {state.GetChannel("brow_left_rotation"):+0.0;-0.0;0.0}°  R y {state.GetChannel("brow_right_y"):+0.0;-0.0;0.0} r {state.GetChannel("brow_right_rotation"):+0.0;-0.0;0.0}°\n" +
            $"Mouth   {state.MouthShape}\n" +
            $"Head    y {state.GetChannel("head_position_y"):+0.0;-0.0;0.0}  tilt {state.GetChannel("head_tilt"):+0.0;-0.0;0.0}°\n" +
            $"Body    lean {state.GetChannel("body_lean"):+0.0;-0.0;0.0}°  scale {state.GetChannel("body_scale_x"):0.00}, {state.GetChannel("body_scale_y"):0.00}\n" +
            $"Arms    L {state.GetChannel("arm_left_rotation"):+0.0;-0.0;0.0}°  R {state.GetChannel("arm_right_rotation"):+0.0;-0.0;0.0}°\n" +
            $"Antenna L {state.GetChannel("secondary_left_pose"):+0.0;-0.0;0.0}°  R {state.GetChannel("secondary_right_pose"):+0.0;-0.0;0.0}°\n" +
            $"Motion  speed {state.GetChannel("motion_speed_multiplier", 1):0.00}×  amplitude {state.GetChannel("motion_amplitude_multiplier", 1):0.00}×";
    }

    private async void CaptureExpressionStills()
    {
        await PrepareExpressionCapture();
        var ids = new[]
        {
            "neutral", "curious", "sleepy", "focused", "amused",
            "excited", "startled", "confused", "playful"
        };
        foreach (var id in ids)
        {
            _expressions.ClearAllExpressionsImmediate();
            if (id == "neutral")
            {
                await ToSignal(GetTree().CreateTimer(0.12), SceneTreeTimer.SignalName.Timeout);
            }
            else
            {
                _expressions.SetExpressionImmediate(id, 1);
                await ToSignal(GetTree().CreateTimer(0.28), SceneTreeTimer.SignalName.Timeout);
            }

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SaveViewportCapture($"res://artifacts/milestone6-{id}.png");
        }

        _rig.Scale = Vector2.One * 0.24f;
        foreach (var id in new[] { "curious", "sleepy", "focused", "excited", "startled" })
        {
            _expressions.ClearAllExpressionsImmediate();
            _expressions.SetExpressionImmediate(id, 1);
            await ToSignal(GetTree().CreateTimer(0.28), SceneTreeTimer.SignalName.Timeout);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SaveViewportCapture($"res://artifacts/milestone6-{id}-120px.png");
        }

        GD.Print("BUDDY_EXPRESSION_CAPTURE_OK full_size=9 small_scale=5");
        GetTree().Quit();
    }

    private async void CaptureExpressionTransitionVideo()
    {
        await PrepareExpressionCapture();
        _expressions.ClearAllExpressionsImmediate();
        await ToSignal(GetTree().CreateTimer(0.7), SceneTreeTimer.SignalName.Timeout);
        foreach (var (id, hold) in new[]
        {
            ("curious", 1.1),
            ("sleepy", 1.35),
            ("excited", 1.05)
        })
        {
            _expressions.SetPreset(id);
            await ToSignal(GetTree().CreateTimer(hold), SceneTreeTimer.SignalName.Timeout);
        }

        _expressions.ClearAllExpressions();
        await ToSignal(GetTree().CreateTimer(1.25), SceneTreeTimer.SignalName.Timeout);
        GD.Print("BUDDY_EXPRESSION_VIDEO_OK sequence=neutral,curious,sleepy,excited,neutral");
        GetTree().Quit();
    }

    private async Task PrepareExpressionCapture()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _inspectorTabs.CurrentTab = 4;
        _overlay.Visible = false;
        _attentionOverlay.ShowDebug = false;
        _eyes.AutonomousBlinking = false;
        _eyes.CenterEyes();
        _motion.ResetMotion();
        _arms.ResetMotion();
        _secondary.SnapToCurrentPose(resetDirectPose: true);
    }

    private static int ValidateExpressions(
        LoadedCharacterPackage package,
        RuntimeRig rig,
        EyeAttentionSystem eyes,
        CoreMotionSystem motion,
        SecondaryMotionSystem secondary,
        ExpressionManager expressions,
        ExpressionRigDriver expressionDriver)
    {
        var checks = 0;
        var definitions = package.ExpressionDefinitions
            ?? throw new InvalidOperationException("Expression definitions did not load with the package.");
        var required = new[]
        {
            "neutral", "relaxed", "curious", "curious_attention", "focused", "sleepy", "amused",
            "happy", "excited", "startled", "confused", "playful", "stretching", "yawning", "dozing"
        };
        Require(required.All(definitions.Expressions.ContainsKey),
            "The package did not load all required expression definitions generically.");
        checks++;

        var requiredMouthShapes = new[]
        {
            "neutral", "smile_small", "smile_large", "open_happy",
            "surprise", "focus", "uncertain", "yawn"
        };
        Require(requiredMouthShapes.All(shape => definitions.MouthShapes.TryGetValue(shape, out var path) &&
                ResourceLoader.Load<Texture2D>(CharacterPackageLoader.CombineResourcePath(
                    package.PackageDirectory,
                    path)) is not null),
            "One or more required package mouth shapes could not be loaded as rig-compatible textures.");
        checks++;

        Require(!expressions.SetExpression("__unknown_expression__", 1),
            "An unknown expression was not rejected gracefully.");
        checks++;

        Require(expressions.SetExpressionImmediate("curious", 4) &&
                Mathf.IsEqualApprox(expressions.GetWeight("curious"), 1),
            "Expression intensity was not clamped to one.");
        expressions.SetExpressionImmediate("curious", -2);
        Require(Mathf.IsZeroApprox(expressions.GetWeight("curious")),
            "Expression intensity was not clamped to zero.");
        checks += 2;

        expressions.ClearAllExpressionsImmediate();
        expressions.SetExpression("curious", 0.8f);
        var curiousDuration = definitions.Expressions["curious"].EnterDuration;
        expressions.Advance(curiousDuration * 0.5f);
        Require(expressions.GetWeight("curious") is > 0 and < 0.8f,
            "Expression transition did not interpolate between its start and target.");
        expressions.Advance(curiousDuration * 0.5f + 0.001f);
        Require(Mathf.IsEqualApprox(expressions.GetWeight("curious"), 0.8f),
            "Expression transition did not reach its expected target state.");
        checks += 2;

        var tilted = expressions.Resolved.GetChannel("head_tilt");
        expressions.ClearExpression("curious");
        expressions.Advance(definitions.Expressions["curious"].ExitDuration * 0.5f);
        Require(Mathf.Abs(expressions.Resolved.GetChannel("head_tilt")) < Mathf.Abs(tilted) &&
                Mathf.Abs(expressions.Resolved.GetChannel("head_tilt")) > 0.01f,
            "Clearing an expression did not transition toward baseline.");
        expressions.Advance(definitions.Expressions["curious"].ExitDuration * 0.5f + 0.001f);
        Require(Mathf.Abs(expressions.Resolved.GetChannel("head_tilt")) < 0.001f,
            "Clearing an expression did not reach baseline.");
        checks += 2;

        expressions.SetExpressionImmediate("curious", 0.8f);
        expressions.SetExpressionImmediate("sleepy", 0.3f);
        Require(expressions.Resolved.ActiveWeights.Count == 2 &&
                expressions.Resolved.ActiveWeights.ContainsKey("curious") &&
                expressions.Resolved.ActiveWeights.ContainsKey("sleepy"),
            "Two expression influences did not coexist.");
        checks++;

        foreach (var (channel, value) in expressions.Resolved.Channels)
        {
            var rule = definitions.ChannelRules[channel];
            Require(value >= rule.Minimum - 0.0001f && value <= rule.Maximum + 0.0001f,
                $"Blended expression channel '{channel}' escaped its configured limits.");
            checks++;
        }

        expressions.ClearAllExpressionsImmediate();
        expressions.SetExpressionImmediate("sleepy", 1);
        Require(Mathf.IsEqualApprox(expressions.Resolved.GetChannel("eye_openness"), 0.55f),
            "Sleepy did not establish its configured eye baseline.");
        expressions.SetExpressionImmediate("startled", 1);
        Require(Mathf.IsEqualApprox(expressions.Resolved.GetChannel("eye_openness"), 1.15f),
            "Reaction-priority Startled did not override Sleepy eye openness.");
        expressions.ClearExpressionImmediate("startled");
        Require(Mathf.IsEqualApprox(expressions.Resolved.GetChannel("eye_openness"), 0.55f),
            "Clearing the reaction override did not reveal the underlying Sleepy state.");
        checks += 3;

        eyes.AutonomousBlinking = false;
        eyes.TriggerBlink(BlinkStyle.Normal);
        eyes.Advance(package.Manifest.EyeAttention.Blink.CloseDuration + 0.001f);
        Require(eyes.LeftEyeOpenness <= 0.001f && eyes.RightEyeOpenness <= 0.001f,
            "Blinking did not close expression-baseline eyes.");
        eyes.Advance(package.Manifest.EyeAttention.Blink.HoldDuration +
            package.Manifest.EyeAttention.Blink.OpenDuration + 0.01f);
        Require(Mathf.Abs(eyes.LeftEyeOpenness - 0.55f) < 0.001f &&
                Mathf.Abs(eyes.RightEyeOpenness - 0.55f) < 0.001f,
            "Blink reopening discarded the expression-defined eye baseline.");
        checks += 2;

        eyes.CenterEyes();
        eyes.SetManualAttentionDirection(Vector2.Right);
        eyes.Advance(1);
        Require(eyes.CurrentPupilDirection.X > 0.2f && eyes.LeftEyeOpenness < 0.6f,
            "Attention and an expression-defined eye baseline did not compose.");
        checks++;

        expressions.ClearAllExpressionsImmediate();
        expressions.SetExpressionImmediate("curious", 1);
        AdvanceSecondary(secondary, 0.8f);
        var curiousSnapshots = secondary.GetSnapshots();
        Require(curiousSnapshots.Any(snapshot => snapshot.Stage == 0 && Mathf.Abs(snapshot.DirectRotation) > 2),
            "Expression direct antenna pose did not reach the secondary-motion system.");
        var headId = package.Manifest.SemanticRoles[CoreMotionSystem.HeadRole];
        rig.SetLayerTransform(
            headId,
            RigTransformLayer.Behaviour,
            new RigLayerTransform(Vector2.Zero, 5, Vector2.One));
        secondary.Advance(0.016f);
        var movedSnapshots = secondary.GetSnapshots();
        Require(movedSnapshots.Any(snapshot => snapshot.Stage == 0 &&
                Mathf.Abs(snapshot.DirectRotation) > 2 && Mathf.Abs(snapshot.SpringRotation) > 0.01f),
            "Direct antenna expression pose and reactive spring motion did not compose.");
        rig.ClearLayer(headId, RigTransformLayer.Behaviour);
        checks += 2;

        expressions.ClearAllExpressionsImmediate();
        AdvanceSecondary(secondary, 3f);
        var roleIds = new[]
        {
            ExpressionRigDriver.HeadRole, ExpressionRigDriver.BodyRole,
            ExpressionRigDriver.BrowLeftRole, ExpressionRigDriver.BrowRightRole,
            ExpressionRigDriver.ArmLeftRole, ExpressionRigDriver.ArmRightRole
        };
        Require(roleIds.All(role =>
        {
            var nodeId = package.Manifest.SemanticRoles[role];
            var layer = rig.GetLayerTransform(nodeId, RigTransformLayer.Expression);
            return layer.Position.Length() < 0.001f && Mathf.Abs(layer.RotationDegrees) < 0.001f &&
                layer.Scale.IsEqualApprox(Vector2.One);
        }), "Clearing expressions left an expression transform offset behind.");
        Require(secondary.GetSnapshots().All(snapshot =>
                Mathf.Abs(snapshot.DirectRotation) < 0.05f && Mathf.Abs(snapshot.SpringRotation) < 0.15f),
            "Clearing expressions left direct or spring antenna drift behind.");
        Require(Mathf.IsEqualApprox(motion.ExpressionSpeedMultiplier, 1) &&
                Mathf.IsEqualApprox(motion.ExpressionAmplitudeMultiplier, 1),
            "Clearing expressions did not restore motion multipliers.");
        checks += 3;

        var incompleteRoles = package.Manifest.SemanticRoles
            .Where(pair => pair.Key != ExpressionRigDriver.MouthRole &&
                pair.Key != ExpressionRigDriver.BrowLeftRole &&
                pair.Key != ExpressionRigDriver.BrowRightRole &&
                pair.Key != SecondaryMotionSystem.LeftRole &&
                pair.Key != SecondaryMotionSystem.RightRole)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var incompleteManifest = new CharacterManifest
        {
            SchemaVersion = package.Manifest.SchemaVersion,
            Id = "smoke-missing-expression-anatomy",
            DisplayName = package.Manifest.DisplayName,
            Rig = package.Manifest.Rig,
            Expressions = package.Manifest.Expressions,
            SemanticRoles = incompleteRoles,
            EyeAttention = package.Manifest.EyeAttention,
            Motion = package.Manifest.Motion,
            Breathing = package.Manifest.Breathing,
            SecondaryMotion = package.Manifest.SecondaryMotion
        };
        var incompleteRig = new RuntimeRig(new LoadedCharacterPackage(
            package.PackageDirectory,
            incompleteManifest,
            package.Rig,
            definitions));
        var incompleteEyes = new EyeAttentionSystem(incompleteRig, reportErrors: false, randomSeed: 9);
        var incompleteMotion = new CoreMotionSystem(incompleteRig, reportErrors: false, randomSeed: 9);
        var incompleteSecondary = new SecondaryMotionSystem(incompleteRig, reportErrors: false);
        var incompleteExpressions = new ExpressionManager(definitions);
        var incompleteDriver = new ExpressionRigDriver(
            incompleteRig,
            incompleteExpressions,
            incompleteEyes,
            incompleteMotion,
            incompleteSecondary);
        incompleteRig.AddChild(incompleteExpressions);
        incompleteRig.AddChild(incompleteEyes);
        incompleteRig.AddChild(incompleteMotion);
        incompleteRig.AddChild(incompleteSecondary);
        incompleteRig.AddChild(incompleteDriver);
        Require(incompleteExpressions.SetExpressionImmediate("excited", 1) &&
                incompleteDriver.Diagnostics.Any(message => message.Contains("mouth", StringComparison.OrdinalIgnoreCase)) &&
                !incompleteSecondary.HasComponents,
            "Missing mouth, brow, or secondary components did not degrade gracefully.");
        incompleteRig.Free();
        checks++;

        expressions.ClearAllExpressionsImmediate();
        eyes.CenterEyes();
        secondary.SnapToCurrentPose(resetDirectPose: true);
        Require(expressionDriver.Diagnostics.Count == 0,
            "The complete Buddy package reported unexpected expression rig diagnostics.");
        checks++;
        return checks;
    }
}
