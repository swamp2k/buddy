using DesktopBuddy.Attention;
using DesktopBuddy.Animation;
using DesktopBuddy.Autonomy;
using DesktopBuddy.Behaviours;
using DesktopBuddy.CharacterPackages;
using DesktopBuddy.Expressions;
using DesktopBuddy.Runtime;
using DesktopBuddy.Desktop;
using Godot;

namespace DesktopBuddy.CharacterLab;

public partial class CharacterLab : Control
{
    private const string BuddyManifestPath = "res://characters/buddy-01/character.json";
    private static readonly Color PageBackground = new("0c0e13");
    private static readonly Color PanelBackground = new("151923");
    private static readonly Color StageBackground = new("202633");
    private static readonly Color Border = new("303849");
    private static readonly Color TextPrimary = new("eef3f2");
    private static readonly Color TextMuted = new("8e9aa8");
    private static readonly Color Accent = new("79c5bd");

    private RuntimeRig _rig = null!;
    private RigDebugOverlay _overlay = null!;
    private Tree _hierarchyTree = null!;
    private readonly Dictionary<string, TreeItem> _treeItems = new(StringComparer.Ordinal);
    private readonly List<string> _roleNodeIds = new();
    private Label _selectedName = null!;
    private Label _selectedParent = null!;
    private Label _anchorReadout = null!;
    private Label _worldReadout = null!;
    private SpinBox _positionX = null!;
    private SpinBox _positionY = null!;
    private SpinBox _rotation = null!;
    private SpinBox _scaleX = null!;
    private SpinBox _scaleY = null!;
    private SpinBox _opacity = null!;
    private bool _updatingInspector;
    private DesktopSettings _desktopSettings = null!;

    public override void _Ready()
    {
        if (OS.GetCmdlineUserArgs().Contains("--desktop"))
        {
            DesktopWindowBootstrap.Configure(GetViewport(), GetWindow());
            CallDeferred(nameof(LaunchDesktopScene));
            return;
        }

        GetViewport().TransparentBg = false;
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Transparent, false);
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
        WindowsDesktopShell.SetTaskbarVisibility(true);

        var runtime = CharacterRuntime.Load(BuddyManifestPath, 18427, ReleaseInspectTargetFromLab);
        var package = runtime.Package;
        _rig = runtime.Rig;
        _simulatedTarget = runtime.Environment;
        _expressions = runtime.Expressions;
        _eyes = runtime.Eyes;
        _motion = runtime.Motion;
        _arms = runtime.Arms;
        _secondary = runtime.Secondary;
        _expressionDriver = runtime.ExpressionDriver;
        _behaviours = runtime.Behaviours;
        _brain = runtime.Brain;

        if (OS.GetCmdlineUserArgs().Contains("--smoke-test"))
        {
            RunSmokeTest(
                package, _rig, _eyes, _motion, _arms, _secondary, _expressions,
                _expressionDriver, _behaviours, _brain, _simulatedTarget);
            return;
        }

        _desktopSettings = DesktopSettings.Load();
        _brain.Context = _desktopSettings.Context;
        _brain.Density = _desktopSettings.Density;
        InitializeContextDiagnostics();

        BuildInterface(package);
        _simulatedTarget.EnvironmentEvent += OnSimulatedEnvironmentEvent;
        _rig.SelectionChanged += OnRuntimeSelectionChanged;
        _rig.TrySelectNode(package.Rig.Nodes.FirstOrDefault(definition => definition.Asset is not null)?.Id
            ?? package.Rig.Nodes[0].Id);

        if (OS.GetCmdlineUserArgs().Any(argument =>
            argument.StartsWith("--capture", StringComparison.Ordinal) && argument != "--capture-brain"))
        {
            _brain.Enabled = false;
        }

        if (OS.GetCmdlineUserArgs().FirstOrDefault(argument =>
            argument.StartsWith("--autonomous-test-minutes=", StringComparison.Ordinal)) is { } autonomousTest)
        {
            RunCommandLineAutonomousTest(autonomousTest);
        }
        else if (OS.GetCmdlineUserArgs().Contains("--capture-brain"))
        {
            CaptureBrainPreview();
        }
        else if (OS.GetCmdlineUserArgs().Contains("--capture-attention"))
        {
            CaptureAttentionPreview();
        }
        else if (OS.GetCmdlineUserArgs().Contains("--capture-motion"))
        {
            CaptureMotionPreview();
        }
        else if (OS.GetCmdlineUserArgs().Contains("--capture-secondary"))
        {
            CaptureSecondaryPreview();
        }
        else if (OS.GetCmdlineUserArgs().Contains("--capture-expressions"))
        {
            CaptureExpressionStills();
        }
        else if (OS.GetCmdlineUserArgs().Contains("--capture-expression-video"))
        {
            CaptureExpressionTransitionVideo();
        }
        else if (OS.GetCmdlineUserArgs().FirstOrDefault(argument =>
            argument.StartsWith("--capture-behaviour=", StringComparison.Ordinal)) is { } behaviourCapture)
        {
            CaptureBehaviourVideo(behaviourCapture[(behaviourCapture.IndexOf('=') + 1)..]);
        }
        else if (OS.GetCmdlineUserArgs().Contains("--capture-behaviour-video"))
        {
            CaptureBehaviourVideo("reel");
        }
    }

    private void LaunchDesktopScene() => GetTree().ChangeSceneToFile("res://scenes/desktop_buddy.tscn");

    private async void RunSmokeTest(
        LoadedCharacterPackage package,
        RuntimeRig rig,
        EyeAttentionSystem eyes,
        CoreMotionSystem motion,
        ArmMotionSystem arms,
        SecondaryMotionSystem secondary,
        ExpressionManager expressions,
        ExpressionRigDriver expressionDriver,
        BehaviourRunner behaviours,
        BehaviourBrain brain,
        SimulatedEnvironmentSource environment)
    {
        brain.Enabled = false;
        environment.AutomaticSimulation = false;
        AddChild(rig);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        int checks;
        try
        {
            checks = ValidateRuntime(
                package, rig, eyes, motion, arms, secondary, expressions,
                expressionDriver, behaviours, brain, environment);
        }
        catch (Exception exception)
        {
            GD.PushError(exception.ToString());
            GetTree().Quit(1);
            return;
        }

        GD.Print($"BUDDY_SMOKE_OK character={package.Manifest.Id} nodes={package.Rig.Nodes.Count} roles={package.Manifest.SemanticRoles.Count} checks={checks}");

        rig.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetTree().Quit();
    }

    private static int ValidateRuntime(
        LoadedCharacterPackage package,
        RuntimeRig rig,
        EyeAttentionSystem eyes,
        CoreMotionSystem motion,
        ArmMotionSystem arms,
        SecondaryMotionSystem secondary,
        ExpressionManager expressions,
        ExpressionRigDriver expressionDriver,
        BehaviourRunner behaviours,
        BehaviourBrain brain,
        SimulatedEnvironmentSource environment)
    {
        var checks = 0;
        Require(rig.Nodes.Count == package.Rig.Nodes.Count, "Runtime node count does not match the package.");
        checks++;

        foreach (var definition in package.Rig.Nodes)
        {
            Require(rig.TryGetNode(definition.Id, out var node), $"Runtime node '{definition.Id}' is missing.");
            var expectedParent = definition.Parent is null ? rig : rig.Nodes[definition.Parent];
            Require(ReferenceEquals(node.GetParent(), expectedParent), $"Runtime parent is incorrect for '{definition.Id}'.");
            checks += 2;

            var visual = RuntimeRig.GetVisual(node);
            if (visual is not null)
            {
                Require(visual.Position.IsEqualApprox(new Vector2(-definition.Anchor.X, -definition.Anchor.Y)),
                    $"Runtime anchor offset is incorrect for '{definition.Id}'.");
                checks++;
            }
        }

        foreach (var (role, nodeId) in package.Manifest.SemanticRoles)
        {
            Require(rig.TryGetNode(nodeId, out _), $"Semantic role '{role}' does not resolve to '{nodeId}'.");
            checks++;
        }

        var propagationNode = package.Rig.Nodes.First(definition =>
            definition.Parent is not null &&
            (Mathf.Abs(definition.Transform.X) > 0.01f || Mathf.Abs(definition.Transform.Y) > 0.01f));
        var child = rig.Nodes[propagationNode.Id];
        var parent = rig.Nodes[propagationNode.Parent!];
        var originalChildGlobalPosition = child.GlobalPosition;
        parent.RotationDegrees += 17;
        var rotatedChildGlobalPosition = child.GlobalPosition;
        Require(originalChildGlobalPosition.DistanceTo(rotatedChildGlobalPosition) > 0.01f,
            "Changing a parent transform did not move its child.");
        Require(rig.ResetNode(propagationNode.Parent!), "Reset Selected Node rejected a valid node.");
        Require(child.GlobalPosition.DistanceTo(originalChildGlobalPosition) < 0.01f,
            "Reset Selected Node did not restore hierarchical child placement.");
        checks += 3;

        var editDefinition = package.Rig.Nodes.First();
        Require(rig.ApplyLocalTransform(editDefinition.Id, 123, -45, 23, 1.5f, 0.75f, 0.4f),
            "A valid local transform edit was rejected.");
        rig.ResetAll();
        var resetNode = rig.Nodes[editDefinition.Id];
        Require(resetNode.Position.IsEqualApprox(new Vector2(editDefinition.Transform.X, editDefinition.Transform.Y)) &&
                Mathf.IsEqualApprox(resetNode.RotationDegrees, editDefinition.Transform.Rotation) &&
                resetNode.Scale.IsEqualApprox(new Vector2(editDefinition.Transform.ScaleX, editDefinition.Transform.ScaleY)) &&
                Mathf.IsEqualApprox(resetNode.Modulate.A, editDefinition.Transform.Opacity),
            "Reset Entire Rig did not restore package defaults.");
        checks += 2;

        var validSelection = package.Rig.Nodes[0].Id;
        Require(rig.TrySelectNode(validSelection), "A valid node selection was rejected.");
        Require(!rig.TrySelectNode("__missing_node__") && rig.SelectedNodeId == validSelection,
            "An invalid node selection was not rejected gracefully.");
        checks += 2;

        var definitionsWithChildren = package.Rig.Nodes
            .Where(candidate => package.Rig.Nodes.Any(childDefinition => childDefinition.Parent == candidate.Id))
            .Select(candidate => candidate.Id)
            .ToHashSet(StringComparer.Ordinal);
        var isolatedDefinition = package.Rig.Nodes.First(definition =>
            definition.Parent is not null && !definitionsWithChildren.Contains(definition.Id));
        var isolatedNode = rig.Nodes[isolatedDefinition.Id];
        var isolatedParent = rig.Nodes[isolatedDefinition.Parent!];
        var sibling = package.Rig.Nodes
            .Where(definition => definition.Parent == isolatedDefinition.Parent && definition.Id != isolatedDefinition.Id)
            .Select(definition => rig.Nodes[definition.Id])
            .FirstOrDefault();
        var parentTransform = isolatedParent.Transform;
        var siblingGlobalPosition = sibling?.GlobalPosition;
        isolatedNode.Position += new Vector2(9, -4);
        Require(isolatedParent.Transform.IsEqualApprox(parentTransform),
            "Editing a leaf node unexpectedly changed its parent.");
        Require(sibling is null || sibling.GlobalPosition.IsEqualApprox(siblingGlobalPosition!.Value),
            "Editing a leaf node unexpectedly moved a sibling.");
        Require(rig.ResetNode(isolatedDefinition.Id), "Reset Selected Node rejected the edited leaf node.");
        checks += 3;

        var lastVisualDefinition = package.Rig.Nodes.Last(definition => definition.Asset is not null);
        var lastVisual = RuntimeRig.GetVisual(rig.Nodes[lastVisualDefinition.Id])!;
        var visualCenter = lastVisual.GetGlobalTransformWithCanvas() * Vector2.Zero;
        Require(rig.TrySelectAt(visualCenter) && rig.SelectedNodeId == lastVisualDefinition.Id,
            "Bounding-box preview selection did not locate the visible rig node.");
        checks++;

        var overlay = new RigDebugOverlay(rig)
        {
            ShowAnchors = true,
            ShowNames = true,
            ShowBounds = true
        };
        rig.AddChild(overlay);
        Require(overlay.ShowAnchors && overlay.ShowNames && overlay.ShowBounds,
            "Debug overlay toggles did not retain their enabled state.");
        checks++;
        checks += ValidateEyeAttention(package, rig, eyes);
        checks += ValidateCoreMotion(package, rig, eyes, motion);
        checks += ValidateSecondaryMotion(package, rig, secondary);
        checks += ValidateExpressions(package, rig, eyes, motion, secondary, expressions, expressionDriver);
        checks += ValidateBehaviours(package, rig, eyes, motion, arms, secondary, expressions, behaviours);
        checks += ValidateAutonomy(package, brain, environment);
        checks += DesktopModeValidation.Validate(package, rig, environment, behaviours, brain, motion, arms, secondary);
        return checks;
    }

    private static int ValidateEyeAttention(LoadedCharacterPackage package, RuntimeRig rig, EyeAttentionSystem eyes)
    {
        var checks = 0;
        Require(eyes.EyesAvailable && eyes.HeadTrackingAvailable,
            "Required semantic eye, pupil, or head roles did not resolve.");
        checks++;

        var incompleteRoles = package.Manifest.SemanticRoles
            .Where(pair => pair.Key != EyeAttentionSystem.HeadRole)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var incompleteManifest = new CharacterManifest
        {
            SchemaVersion = package.Manifest.SchemaVersion,
            Id = "smoke-missing-head",
            DisplayName = package.Manifest.DisplayName,
            Rig = package.Manifest.Rig,
            SemanticRoles = incompleteRoles,
            EyeAttention = package.Manifest.EyeAttention
        };
        var incompleteRig = new RuntimeRig(new LoadedCharacterPackage(
            package.PackageDirectory,
            incompleteManifest,
            package.Rig));
        var incompleteEyes = new EyeAttentionSystem(incompleteRig, reportErrors: false, randomSeed: 3);
        incompleteRig.AddChild(incompleteEyes);
        Require(incompleteEyes.EyesAvailable && !incompleteEyes.HeadTrackingAvailable &&
                incompleteEyes.Diagnostics.Any(message => message.Contains(EyeAttentionSystem.HeadRole, StringComparison.Ordinal)),
            "A missing head mapping did not degrade to eyes-only tracking with a clear diagnostic.");
        incompleteRig.Free();
        checks++;

        eyes.AutonomousBlinking = false;
        eyes.CenterEyes();
        eyes.SetManualAttentionDirection(new Vector2(99, -99));
        eyes.Advance(1);
        Require(Mathf.Abs(eyes.CurrentPupilDirection.X) <= 1 && Mathf.Abs(eyes.CurrentPupilDirection.Y) <= 1,
            "Extreme normalized pupil targets escaped the normalized bounds.");
        Require(Mathf.Abs(eyes.LeftPupilOffset.X) <= eyes.LeftPupilLimit.X + 0.001f &&
                Mathf.Abs(eyes.LeftPupilOffset.Y) <= eyes.LeftPupilLimit.Y + 0.001f &&
                Mathf.Abs(eyes.RightPupilOffset.X) <= eyes.RightPupilLimit.X + 0.001f &&
                Mathf.Abs(eyes.RightPupilOffset.Y) <= eyes.RightPupilLimit.Y + 0.001f,
            "Extreme target values moved a pupil beyond its character-configured eye bounds.");
        checks += 2;

        eyes.SetManualAttentionDirection(Vector2.Zero);
        eyes.Advance(1);
        Require(eyes.CurrentPupilDirection.Length() < 0.002f,
            "A centered normalized target did not return pupils near center.");
        checks++;

        eyes.TriggerBlink(BlinkStyle.Normal);
        eyes.Advance(package.Manifest.EyeAttention.Blink.CloseDuration + 0.001f);
        Require(eyes.BlinkPhase == BlinkPhase.Holding && eyes.LeftEyeOpenness <= 0.001f && eyes.RightEyeOpenness <= 0.001f,
            "Normal blink did not reach its fully closed hold state.");
        eyes.Advance(package.Manifest.EyeAttention.Blink.HoldDuration + package.Manifest.EyeAttention.Blink.OpenDuration + 0.01f);
        Require(eyes.BlinkPhase == BlinkPhase.Idle && eyes.LeftEyeOpenness >= 0.999f && eyes.RightEyeOpenness >= 0.999f,
            "Normal blink did not return both eyes to open.");
        checks += 2;

        var closuresBeforeDouble = eyes.CompletedBlinkClosures;
        eyes.TriggerBlink(BlinkStyle.Double);
        var doubleDuration = 2 * (package.Manifest.EyeAttention.Blink.CloseDuration +
            package.Manifest.EyeAttention.Blink.HoldDuration + package.Manifest.EyeAttention.Blink.OpenDuration) +
            package.Manifest.EyeAttention.Blink.DoubleBlinkGap + 0.02f;
        eyes.Advance(doubleDuration);
        Require(eyes.BlinkPhase == BlinkPhase.Idle && eyes.CompletedBlinkClosures - closuresBeforeDouble == 2,
            "Double Blink did not complete exactly two closures.");
        checks++;

        var closuresWithAutonomousDisabled = eyes.CompletedBlinkClosures;
        eyes.Advance(package.Manifest.EyeAttention.Blink.IntervalMax + 1);
        Require(eyes.CompletedBlinkClosures == closuresWithAutonomousDisabled && eyes.BlinkPhase == BlinkPhase.Idle,
            "Disabling autonomous blinking did not prevent a scheduled blink.");
        checks++;

        eyes.CenterEyes();
        eyes.SetManualAttentionDirection(Vector2.Right);
        eyes.Advance(package.Manifest.EyeAttention.HeadTracking.FollowDelay * 0.45f);
        Require(eyes.CurrentPupilDirection.X > 0.1f && eyes.CurrentHeadDirection.Length() < 0.001f,
            "Eye-first timing failed: the pupils did not begin moving while the head remained delayed.");
        eyes.Advance(1);
        var headRoleNodeId = package.Manifest.SemanticRoles[EyeAttentionSystem.HeadRole];
        var headDefinition = package.Rig.Nodes.First(definition => definition.Id == headRoleNodeId);
        var headNode = rig.Nodes[headRoleNodeId];
        var headSettings = package.Manifest.EyeAttention.HeadTracking;
        Require(Mathf.Abs(headNode.Position.X - headDefinition.Transform.X) <= headSettings.HorizontalPositionLimit + 0.001f &&
                Mathf.Abs(headNode.Position.Y - headDefinition.Transform.Y) <= headSettings.VerticalPositionLimit + 0.001f &&
                Mathf.Abs(headNode.RotationDegrees - headDefinition.Transform.Rotation) <= headSettings.HorizontalRotationLimit + 0.001f,
            "Head-follow output exceeded its configured position or rotation limits.");
        Require(eyes.CurrentHeadDirection.X > 0.05f,
            "A large sustained attention shift did not recruit head follow after its delay.");
        checks += 3;

        var pupilBeforeRelease = eyes.CurrentPupilDirection;
        eyes.ClearManualAttentionDirection();
        eyes.Advance(0.01f);
        Require(eyes.CurrentPupilDirection.DistanceTo(pupilBeforeRelease) < 0.001f && eyes.CurrentPupilDirection.Length() > 0.1f,
            "Removing a target instantly reset attention despite configured persistence.");
        checks++;

        return checks;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"SMOKE ASSERTION FAILED: {message}");
        }
    }

    private void BuildInterface(LoadedCharacterPackage package)
    {
        AddChild(new ColorRect
        {
            Color = PageBackground,
            LayoutMode = 1,
            AnchorsPreset = (int)LayoutPreset.FullRect,
            AnchorRight = 1,
            AnchorBottom = 1,
            GrowHorizontal = GrowDirection.Both,
            GrowVertical = GrowDirection.Both,
            MouseFilter = MouseFilterEnum.Ignore
        });

        var page = new VBoxContainer
        {
            LayoutMode = 1,
            AnchorsPreset = (int)LayoutPreset.FullRect,
            AnchorRight = 1,
            AnchorBottom = 1,
            OffsetLeft = 22,
            OffsetTop = 16,
            OffsetRight = -22,
            OffsetBottom = -18,
            GrowHorizontal = GrowDirection.Both,
            GrowVertical = GrowDirection.Both
        };
        page.AddThemeConstantOverride("separation", 12);
        AddChild(page);

        page.AddChild(BuildHeader(package));

        var content = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        content.AddThemeConstantOverride("separation", 12);
        page.AddChild(content);

        content.AddChild(BuildRigNavigation(package));
        content.AddChild(BuildStage(package));
        content.AddChild(BuildInspectorTabs());
    }

    private static Control BuildHeader(LoadedCharacterPackage package)
    {
        var header = new HBoxContainer { CustomMinimumSize = new Vector2(0, 52) };
        header.AddThemeConstantOverride("separation", 14);

        var titleStack = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleStack.AddThemeConstantOverride("separation", 0);
        titleStack.AddChild(MakeLabel("CHARACTER LAB", 24, TextPrimary));
        titleStack.AddChild(MakeLabel("Runtime rig inspection & manual controls", 12, TextMuted));
        header.AddChild(titleStack);

        var identity = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        identity.AddChild(MakeLabel(package.Manifest.DisplayName, 15, TextPrimary, HorizontalAlignment.Right));
        identity.AddChild(MakeLabel("PACKAGE LOADED  •  MILESTONE 9", 10, Accent, HorizontalAlignment.Right));
        header.AddChild(identity);
        return header;
    }

    private Control BuildRigNavigation(LoadedCharacterPackage package)
    {
        var panel = MakePanel(PanelBackground, 12);
        panel.CustomMinimumSize = new Vector2(270, 0);
        panel.SizeFlagsVertical = SizeFlags.ExpandFill;

        var margin = MakeMargin(16);
        panel.AddChild(margin);
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 8);
        margin.AddChild(stack);

        stack.AddChild(MakeLabel("RIG HIERARCHY", 11, Accent));
        stack.AddChild(MakeLabel($"{package.Rig.Nodes.Count} package-defined nodes", 11, TextMuted));

        _hierarchyTree = new Tree
        {
            HideRoot = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 330)
        };
        _hierarchyTree.ItemSelected += OnHierarchyItemSelected;
        stack.AddChild(_hierarchyTree);

        var hiddenRoot = _hierarchyTree.CreateItem();
        foreach (var definition in package.Rig.Nodes)
        {
            var parent = definition.Parent is null ? hiddenRoot : _treeItems[definition.Parent];
            var item = _hierarchyTree.CreateItem(parent);
            item.SetText(0, definition.Id);
            item.Collapsed = false;
            _treeItems.Add(definition.Id, item);
        }

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("SEMANTIC ROLES", 11, Accent));
        stack.AddChild(MakeLabel("Select a role to locate its rig node", 11, TextMuted));

        var roleList = new ItemList
        {
            CustomMinimumSize = new Vector2(0, 180),
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        roleList.ItemSelected += index =>
        {
            if (index >= 0 && index < _roleNodeIds.Count)
            {
                _rig.TrySelectNode(_roleNodeIds[(int)index]);
            }
        };
        foreach (var (role, nodeId) in package.Manifest.SemanticRoles.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            roleList.AddItem($"{role} → {nodeId}");
            _roleNodeIds.Add(nodeId);
        }
        stack.AddChild(roleList);
        return panel;
    }

    private Control BuildStage(LoadedCharacterPackage package)
    {
        var center = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        center.AddThemeConstantOverride("separation", 10);

        var stagePanel = MakePanel(StageBackground, 12);
        stagePanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        stagePanel.SizeFlagsVertical = SizeFlags.ExpandFill;
        stagePanel.ClipContents = true;
        center.AddChild(stagePanel);

        _stage = new Control
        {
            LayoutMode = 1,
            AnchorsPreset = (int)LayoutPreset.FullRect,
            AnchorRight = 1,
            AnchorBottom = 1,
            GrowHorizontal = GrowDirection.Both,
            GrowVertical = GrowDirection.Both,
            MouseFilter = MouseFilterEnum.Stop
        };
        stagePanel.AddChild(_stage);

        var floorGlow = new GradientTexture2D
        {
            Width = 512,
            Height = 512,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 1),
            Gradient = new Gradient
            {
                Colors = new[] { new Color("34474c"), new Color("20263300") },
                Offsets = new[] { 0.0f, 1.0f }
            }
        };
        var glow = new TextureRect
        {
            Texture = floorGlow,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(500, 500),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _stage.AddChild(glow);

        _rig.Scale = new Vector2(0.92f, 0.92f);
        _stage.AddChild(_rig);
        _overlay = new RigDebugOverlay(_rig);
        _rig.AddChild(_overlay);
        _attentionOverlay = new AttentionDebugOverlay(_eyes, _simulatedTarget);
        _stage.AddChild(_attentionOverlay);

        var caption = MakeLabel("CLICK A COMPONENT TO SELECT", 10, TextMuted);
        caption.Position = new Vector2(18, 16);
        caption.MouseFilter = MouseFilterEnum.Ignore;
        _stage.AddChild(caption);

        var scaleCaption = MakeLabel($"{package.Rig.Canvas.Width:0} × {package.Rig.Canvas.Height:0} canvas", 10, TextMuted, HorizontalAlignment.Right);
        scaleCaption.AnchorLeft = 1;
        scaleCaption.AnchorRight = 1;
        scaleCaption.OffsetLeft = -210;
        scaleCaption.OffsetRight = -18;
        scaleCaption.OffsetTop = 16;
        scaleCaption.OffsetBottom = 36;
        scaleCaption.MouseFilter = MouseFilterEnum.Ignore;
        _stage.AddChild(scaleCaption);

        _stage.GuiInput += inputEvent =>
        {
            if (HandleAttentionStageInput(inputEvent))
            {
                return;
            }

            if (inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mouse)
            {
                _rig.TrySelectAt(mouse.GlobalPosition);
            }
        };

        void LayoutStage()
        {
            glow.Position = (_stage.Size - glow.CustomMinimumSize) / 2 + new Vector2(0, 65);
            _rig.Position = _stage.Size / 2 + new Vector2(0, 30);
            if (!_simulatedTarget.IsActive)
            {
                ResetSimulatedTarget();
            }
        }

        _stage.Resized += LayoutStage;
        LayoutStage();

        center.AddChild(BuildDebugControls());
        return center;
    }

    private Control BuildDebugControls()
    {
        var panel = MakePanel(PanelBackground, 10);
        panel.CustomMinimumSize = new Vector2(0, 54);
        var margin = MakeMargin(9, 14);
        panel.AddChild(margin);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 10);
        margin.AddChild(row);
        row.AddChild(MakeLabel("DEBUG", 10, Accent));

        row.AddChild(MakeDebugToggle("Anchors", true, value => _overlay.ShowAnchors = value));
        row.AddChild(MakeDebugToggle("Names", false, value => _overlay.ShowNames = value));
        row.AddChild(MakeDebugToggle("Bounds", true, value => _overlay.ShowBounds = value));
        row.AddChild(MakeDebugToggle("Attention", false, value => _attentionOverlay.ShowDebug = value));
        return panel;
    }

    private Control BuildTransformInspector()
    {
        var panel = MakePanel(PanelBackground, 12);
        panel.CustomMinimumSize = new Vector2(300, 0);
        panel.SizeFlagsVertical = SizeFlags.ExpandFill;

        var margin = MakeMargin(16);
        panel.AddChild(margin);
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 9);
        margin.AddChild(stack);

        stack.AddChild(MakeLabel("TRANSFORM INSPECTOR", 11, Accent));
        _selectedName = MakeLabel("No node selected", 20, TextPrimary);
        _selectedName.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        stack.AddChild(_selectedName);
        _selectedParent = MakeLabel("Parent: —", 11, TextMuted);
        stack.AddChild(_selectedParent);
        _anchorReadout = MakeLabel("Anchor: local origin (0, 0)", 11, TextMuted);
        stack.AddChild(_anchorReadout);
        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("LOCAL TRANSFORM", 10, Accent));

        _positionX = AddTransformRow(stack, "Position X", -2000, 2000, 0.1);
        _positionY = AddTransformRow(stack, "Position Y", -2000, 2000, 0.1);
        _rotation = AddTransformRow(stack, "Rotation °", -3600, 3600, 0.1);
        _scaleX = AddTransformRow(stack, "Scale X", -10, 10, 0.01);
        _scaleY = AddTransformRow(stack, "Scale Y", -10, 10, 0.01);
        _opacity = AddTransformRow(stack, "Opacity", 0, 1, 0.01);

        foreach (var input in new[] { _positionX, _positionY, _rotation, _scaleX, _scaleY, _opacity })
        {
            input.ValueChanged += _ => ApplyInspectorTransform();
        }

        _worldReadout = MakeLabel("World position: —", 11, TextMuted);
        stack.AddChild(_worldReadout);
        stack.AddChild(MakeSeparator());

        var resetSelected = new Button { Text = "Reset Selected Node" };
        resetSelected.Pressed += () =>
        {
            if (_rig.SelectedNodeId is { } nodeId && _rig.ResetNode(nodeId))
            {
                PopulateInspector(nodeId);
            }
        };
        stack.AddChild(resetSelected);

        var resetAll = new Button { Text = "Reset Entire Rig" };
        resetAll.Pressed += () =>
        {
            _brain.Reset(_brain.Seed);
            _expressions.ClearAllExpressionsImmediate();
            _motion.ResetMotion();
            _arms.ResetMotion();
            _eyes.CenterEyes();
            _secondary.AntennaReset();
            _rig.ResetAll();
            if (_rig.SelectedNodeId is { } nodeId)
            {
                PopulateInspector(nodeId);
            }
        };
        stack.AddChild(resetAll);

        var spacer = new Control { SizeFlagsVertical = SizeFlags.ExpandFill };
        stack.AddChild(spacer);
        var note = MakeLabel("Edits are runtime-only. Package files are unchanged.", 11, TextMuted);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(note);
        return panel;
    }

    private void OnHierarchyItemSelected()
    {
        var selected = _hierarchyTree.GetSelected();
        if (selected is not null)
        {
            _rig.TrySelectNode(selected.GetText(0));
        }
    }

    private void OnRuntimeSelectionChanged(string? nodeId)
    {
        if (nodeId is null)
        {
            return;
        }

        if (_treeItems.TryGetValue(nodeId, out var item) && !ReferenceEquals(_hierarchyTree.GetSelected(), item))
        {
            item.Select(0);
        }

        PopulateInspector(nodeId);
    }

    private void PopulateInspector(string nodeId)
    {
        if (!_rig.TryGetNode(nodeId, out var node) || !_rig.TryGetBaseTransform(nodeId, out var baseTransform))
        {
            return;
        }

        var definition = _rig.Package.Rig.Nodes.First(item => item.Id == nodeId);
        _updatingInspector = true;
        _selectedName.Text = nodeId;
        _selectedParent.Text = $"Parent: {definition.Parent ?? "(rig root)"}";
        _anchorReadout.Text = $"Anchor: {definition.Anchor.X:0.##}, {definition.Anchor.Y:0.##}";
        _positionX.SetValueNoSignal(baseTransform.Position.X);
        _positionY.SetValueNoSignal(baseTransform.Position.Y);
        _rotation.SetValueNoSignal(baseTransform.RotationDegrees);
        _scaleX.SetValueNoSignal(baseTransform.Scale.X);
        _scaleY.SetValueNoSignal(baseTransform.Scale.Y);
        _opacity.SetValueNoSignal(baseTransform.Opacity);
        _worldReadout.Text = $"World position: {node.GlobalPosition.X:0.0}, {node.GlobalPosition.Y:0.0}";
        _updatingInspector = false;
    }

    private void ApplyInspectorTransform()
    {
        if (_updatingInspector || _rig.SelectedNodeId is not { } nodeId)
        {
            return;
        }

        _rig.ApplyLocalTransform(
            nodeId,
            (float)_positionX.Value,
            (float)_positionY.Value,
            (float)_rotation.Value,
            (float)_scaleX.Value,
            (float)_scaleY.Value,
            (float)_opacity.Value);

        var node = _rig.Nodes[nodeId];
        _worldReadout.Text = $"World position: {node.GlobalPosition.X:0.0}, {node.GlobalPosition.Y:0.0}";
    }

    private static SpinBox AddTransformRow(VBoxContainer stack, string label, double minimum, double maximum, double step)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var labelControl = MakeLabel(label, 12, TextMuted);
        labelControl.CustomMinimumSize = new Vector2(90, 0);
        row.AddChild(labelControl);
        var input = new SpinBox
        {
            MinValue = minimum,
            MaxValue = maximum,
            Step = step,
            AllowGreater = true,
            AllowLesser = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        row.AddChild(input);
        stack.AddChild(row);
        return input;
    }

    private static CheckButton MakeDebugToggle(string text, bool enabled, Action<bool> onToggled)
    {
        var toggle = new CheckButton { Text = text, ButtonPressed = enabled };
        onToggled(enabled);
        toggle.Toggled += value => onToggled(value);
        return toggle;
    }

    private static MarginContainer MakeMargin(int vertical, int? horizontal = null)
    {
        var margin = new MarginContainer();
        var horizontalValue = horizontal ?? vertical;
        margin.AddThemeConstantOverride("margin_left", horizontalValue);
        margin.AddThemeConstantOverride("margin_top", vertical);
        margin.AddThemeConstantOverride("margin_right", horizontalValue);
        margin.AddThemeConstantOverride("margin_bottom", vertical);
        return margin;
    }

    private static PanelContainer MakePanel(Color color, float cornerRadius)
    {
        var style = new StyleBoxFlat
        {
            BgColor = color,
            BorderColor = Border,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = (int)cornerRadius,
            CornerRadiusTopRight = (int)cornerRadius,
            CornerRadiusBottomLeft = (int)cornerRadius,
            CornerRadiusBottomRight = (int)cornerRadius
        };
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", style);
        return panel;
    }

    private static Label MakeLabel(
        string text,
        int fontSize,
        Color color,
        HorizontalAlignment alignment = HorizontalAlignment.Left)
    {
        var label = new Label
        {
            Text = text,
            Modulate = color,
            HorizontalAlignment = alignment
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }

    private static Control MakeSeparator()
    {
        var separator = new HSeparator();
        separator.AddThemeConstantOverride("separation", 4);
        return separator;
    }
}
