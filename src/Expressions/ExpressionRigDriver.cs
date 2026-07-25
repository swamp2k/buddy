using DesktopBuddy.Animation;
using DesktopBuddy.Attention;
using DesktopBuddy.CharacterLab;
using DesktopBuddy.CharacterPackages;
using Godot;

namespace DesktopBuddy.Expressions;

/// <summary>
/// Maps generic resolved expression channels onto semantic rig roles and the
/// existing eye, core-motion, and secondary-motion composition points.
/// </summary>
public sealed partial class ExpressionRigDriver : Node
{
    public const string HeadRole = "head";
    public const string BodyRole = "body";
    public const string BrowLeftRole = "brow_left";
    public const string BrowRightRole = "brow_right";
    public const string MouthRole = "mouth";
    public const string ArmLeftRole = "left_arm";
    public const string ArmRightRole = "right_arm";

    private const float MouthTransitionDuration = 0.12f;
    private readonly RuntimeRig _rig;
    private readonly ExpressionManager _manager;
    private readonly EyeAttentionSystem _eyes;
    private readonly CoreMotionSystem _motion;
    private readonly SecondaryMotionSystem _secondary;
    private readonly List<string> _diagnostics = new();
    private string _currentMouthShape = "neutral";
    private Sprite2D? _mouthVisual;
    private Sprite2D? _previousMouthVisual;
    private float _mouthTransitionElapsed = MouthTransitionDuration;

    public ExpressionRigDriver(
        RuntimeRig rig,
        ExpressionManager manager,
        EyeAttentionSystem eyes,
        CoreMotionSystem motion,
        SecondaryMotionSystem secondary)
    {
        _rig = rig;
        _manager = manager;
        _eyes = eyes;
        _motion = motion;
        _secondary = secondary;
        Name = "ExpressionRigDriver";
        ResolveMouthVisual();
        _manager.ResolvedChanged += Apply;
        _rig.ResetPerformed += HandleRigReset;
        Apply(_manager.Resolved);
    }

    public IReadOnlyList<string> Diagnostics => _diagnostics;

    public override void _Process(double delta)
    {
        if (_previousMouthVisual is null || _mouthVisual is null)
        {
            return;
        }

        _mouthTransitionElapsed += (float)delta;
        var progress = Mathf.Clamp(_mouthTransitionElapsed / MouthTransitionDuration, 0, 1);
        var eased = progress * progress * (3 - 2 * progress);
        SetSpriteAlpha(_mouthVisual, eased);
        SetSpriteAlpha(_previousMouthVisual, 1 - eased);
        _mouthVisual.Scale = Vector2.One * Mathf.Lerp(0.88f, 1, eased);
        if (progress >= 1)
        {
            _previousMouthVisual.Free();
            _previousMouthVisual = null;
            _mouthVisual.Scale = Vector2.One;
        }
    }

    public override void _ExitTree()
    {
        _manager.ResolvedChanged -= Apply;
        _rig.ResetPerformed -= HandleRigReset;
    }

    private void Apply(ResolvedExpressionState state)
    {
        var eyeOpenness = state.GetChannel("eye_openness", 1) +
            state.GetChannel("eye_widen") - state.GetChannel("eye_squint");
        _eyes.SetEyeOpenness(Mathf.Clamp(eyeOpenness, 0, 1.2f));

        ApplyRoleTransform(
            BrowLeftRole,
            new RigLayerTransform(
                new Vector2(0, state.GetChannel("brow_left_y")),
                state.GetChannel("brow_left_rotation"),
                Vector2.One));
        ApplyRoleTransform(
            BrowRightRole,
            new RigLayerTransform(
                new Vector2(0, state.GetChannel("brow_right_y")),
                state.GetChannel("brow_right_rotation"),
                Vector2.One));
        ApplyRoleTransform(
            HeadRole,
            new RigLayerTransform(
                new Vector2(0, state.GetChannel("head_position_y")),
                state.GetChannel("head_tilt"),
                Vector2.One));
        ApplyRoleTransform(
            BodyRole,
            new RigLayerTransform(
                Vector2.Zero,
                state.GetChannel("body_lean"),
                new Vector2(
                    state.GetChannel("body_scale_x", 1),
                    state.GetChannel("body_scale_y", 1))));
        ApplyRoleTransform(
            ArmLeftRole,
            new RigLayerTransform(Vector2.Zero, state.GetChannel("arm_left_rotation"), Vector2.One));
        ApplyRoleTransform(
            ArmRightRole,
            new RigLayerTransform(Vector2.Zero, state.GetChannel("arm_right_rotation"), Vector2.One));

        _secondary.SetDirectPose(
            SecondaryMotionSystem.LeftRole,
            state.GetChannel("secondary_left_pose"));
        _secondary.SetDirectPose(
            SecondaryMotionSystem.RightRole,
            state.GetChannel("secondary_right_pose"));
        _motion.ExpressionSpeedMultiplier = state.GetChannel("motion_speed_multiplier", 1);
        _motion.ExpressionAmplitudeMultiplier = state.GetChannel("motion_amplitude_multiplier", 1);
        SetMouthShape(state.MouthShape);
    }

    private void ApplyRoleTransform(string role, RigLayerTransform transform)
    {
        if (!_rig.Package.Manifest.SemanticRoles.TryGetValue(role, out var nodeId) ||
            !_rig.SetLayerTransform(nodeId, RigTransformLayer.Expression, transform))
        {
            AddDiagnosticOnce($"Expression semantic role '{role}' is missing or unavailable for character '{_rig.Package.Manifest.Id}'.");
        }
    }

    private void ResolveMouthVisual()
    {
        if (!_rig.Package.Manifest.SemanticRoles.TryGetValue(MouthRole, out var nodeId) ||
            !_rig.TryGetNode(nodeId, out var mouthNode))
        {
            AddDiagnosticOnce($"Expression semantic role '{MouthRole}' is missing or unavailable for character '{_rig.Package.Manifest.Id}'.");
            return;
        }

        _mouthVisual = RuntimeRig.GetVisual(mouthNode);
        if (_mouthVisual is null)
        {
            AddDiagnosticOnce($"Expression mouth role '{MouthRole}' has no visual component.");
        }
    }

    private void SetMouthShape(string shape)
    {
        if (_mouthVisual is null || shape == _currentMouthShape)
        {
            return;
        }

        var definitions = _manager.Definitions;
        if (!definitions.MouthShapes.TryGetValue(shape, out var relativePath))
        {
            AddDiagnosticOnce($"Expression mouth shape '{shape}' is not configured.");
            return;
        }

        var resourcePath = CharacterPackageLoader.CombineResourcePath(
            _rig.Package.PackageDirectory,
            relativePath);
        var texture = ResourceLoader.Load<Texture2D>(resourcePath);
        if (texture is null)
        {
            AddDiagnosticOnce($"Expression mouth asset could not be loaded: {resourcePath}");
            return;
        }

        if (_previousMouthVisual is not null)
        {
            _previousMouthVisual.Free();
        }

        _previousMouthVisual = new Sprite2D
        {
            Name = "PreviousMouthVisual",
            Texture = _mouthVisual.Texture,
            Centered = _mouthVisual.Centered,
            Position = _mouthVisual.Position,
            Offset = _mouthVisual.Offset,
            ZIndex = _mouthVisual.ZIndex
        };
        _mouthVisual.GetParent().AddChild(_previousMouthVisual);
        _mouthVisual.Texture = texture;
        _mouthVisual.Scale = Vector2.One * 0.88f;
        SetSpriteAlpha(_mouthVisual, 0);
        _mouthTransitionElapsed = 0;
        _currentMouthShape = shape;
    }

    private void HandleRigReset(string? _) => Apply(_manager.Resolved);

    private void AddDiagnosticOnce(string message)
    {
        if (!_diagnostics.Contains(message, StringComparer.Ordinal))
        {
            _diagnostics.Add(message);
        }
    }

    private static void SetSpriteAlpha(Sprite2D sprite, float alpha) =>
        sprite.Modulate = new Color(sprite.Modulate.R, sprite.Modulate.G, sprite.Modulate.B, alpha);
}
