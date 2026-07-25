using DesktopBuddy.CharacterLab;
using DesktopBuddy.CharacterPackages;
using Godot;

namespace DesktopBuddy.Animation;

internal sealed record ArmPlayback(
    RigLayerTransform Start,
    RigLayerTransform Target,
    float Duration,
    MotionEasing Easing,
    float Overshoot)
{
    public float Elapsed { get; set; }
}

/// <summary>
/// Plays package-defined limb poses against generic arm semantic roles. Each
/// side owns an independent behaviour-layer track so limb acting can overlap
/// body motion without coupling the engine to character-specific node ids.
/// </summary>
public sealed partial class ArmMotionSystem : Node
{
    public const string LeftRole = "left_arm";
    public const string RightRole = "right_arm";
    public const string BothSelector = "both";
    public const string OppositeSelector = "opposite";
    public const string TargetSideSelector = "target_side";

    private readonly RuntimeRig _rig;
    private readonly MotionPrimitiveLibrary? _library;
    private readonly Dictionary<string, string> _nodeIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RigLayerTransform> _poses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ArmPlayback> _playbacks = new(StringComparer.Ordinal);
    private readonly List<string> _diagnostics = new();

    public ArmMotionSystem(RuntimeRig rig, bool reportErrors = true)
    {
        _rig = rig;
        _library = rig.Package.PrimitiveDefinitions;
        Name = "ArmMotionSystem";

        ResolveRole(LeftRole, reportErrors);
        ResolveRole(RightRole, reportErrors);
        _rig.ResetPerformed += OnRigReset;
    }

    public IReadOnlyList<string> Diagnostics => _diagnostics;

    public bool HasArms => _nodeIds.ContainsKey(LeftRole) && _nodeIds.ContainsKey(RightRole);

    public bool IsNeutral => _poses.Values.All(IsIdentity) && _playbacks.Count == 0;

    public float TimeScale { get; set; } = 1f;

    public override void _ExitTree() => _rig.ResetPerformed -= OnRigReset;

    public override void _Process(double delta) => Advance((float)delta * Mathf.Clamp(TimeScale, 0.01f, 4f));

    public bool ArmLift(
        string selector = BothSelector,
        float intensity = 1,
        float duration = -1,
        MotionEasing? easing = null,
        float? overshoot = null,
        float direction = 1) =>
        Play("armLift", selector, intensity, duration, easing, overshoot, direction);

    public bool ArmSpread(
        string selector = BothSelector,
        float intensity = 1,
        float duration = -1,
        MotionEasing? easing = null,
        float? overshoot = null,
        float direction = 1) =>
        Play("armSpread", selector, intensity, duration, easing, overshoot, direction);

    public bool ArmTuck(
        string selector = BothSelector,
        float intensity = 1,
        float duration = -1,
        MotionEasing? easing = null,
        float? overshoot = null,
        float direction = 1) =>
        Play("armTuck", selector, intensity, duration, easing, overshoot, direction);

    public bool ArmReach(
        string selector = BothSelector,
        float intensity = 1,
        float duration = -1,
        MotionEasing? easing = null,
        float? overshoot = null,
        float direction = 1) =>
        Play("armReach", selector, intensity, duration, easing, overshoot, direction);

    public bool ArmReset(
        string selector = BothSelector,
        float duration = -1,
        MotionEasing? easing = null,
        float? overshoot = null,
        float direction = 1) =>
        Play("armReset", selector, 1, duration, easing, overshoot, direction);

    public bool Play(
        string primitiveId,
        string selector,
        float intensity = 1,
        float duration = -1,
        MotionEasing? easing = null,
        float? overshoot = null,
        float direction = 1)
    {
        if (_library is null || !_library.Primitives.TryGetValue(primitiveId, out var primitive))
        {
            return false;
        }

        var roles = ResolveSelector(selector, direction).ToArray();
        if (roles.Length == 0)
        {
            return false;
        }

        var started = false;
        foreach (var role in roles)
        {
            if (!_nodeIds.ContainsKey(role) || !primitive.Poses.TryGetValue(role, out var definition))
            {
                continue;
            }

            var start = GetPose(role);
            var target = ScalePose(ToLayerTransform(definition), Mathf.Clamp(intensity, 0, 1));
            _playbacks[role] = new ArmPlayback(
                start,
                target,
                duration > 0 ? duration : primitive.Duration,
                easing ?? ParseEasing(primitive.Easing),
                Mathf.Clamp(overshoot ?? primitive.Overshoot, 0, 0.2f));
            started = true;
        }

        return started;
    }

    public void Advance(float delta)
    {
        if (delta <= 0 || _playbacks.Count == 0)
        {
            return;
        }

        foreach (var (role, playback) in _playbacks.ToArray())
        {
            playback.Elapsed += delta;
            var progress = Mathf.Clamp(playback.Elapsed / playback.Duration, 0, 1);
            var weight = CoreMotionSystem.EvaluateEasing(progress, playback.Easing);
            if (playback.Overshoot > 0 && progress is > 0 and < 1)
            {
                weight += playback.Overshoot * Mathf.Sin(progress * Mathf.Pi);
            }

            var pose = Lerp(playback.Start, playback.Target, Mathf.Clamp(weight, -0.2f, 1.2f));
            if (progress >= 1)
            {
                pose = playback.Target;
                _playbacks.Remove(role);
            }

            ApplyPose(role, pose);
        }
    }

    public RigLayerTransform GetPose(string role) =>
        _poses.TryGetValue(role, out var pose) ? pose : RigLayerTransform.Identity;

    public void ResetMotion()
    {
        _playbacks.Clear();
        _poses.Clear();
        foreach (var nodeId in _nodeIds.Values)
        {
            _rig.ClearLayer(nodeId, RigTransformLayer.Behaviour);
        }
    }

    public static MotionEasing ParseEasing(string easing) => easing switch
    {
        "ease_out" => MotionEasing.EaseOut,
        "overshoot" => MotionEasing.Overshoot,
        "damped_spring" => MotionEasing.DampedSpring,
        _ => MotionEasing.EaseInOut
    };

    private IEnumerable<string> ResolveSelector(string selector, float direction) => selector switch
    {
        BothSelector => new[] { LeftRole, RightRole },
        LeftRole => new[] { LeftRole },
        RightRole => new[] { RightRole },
        OppositeSelector => new[] { direction >= 0 ? LeftRole : RightRole },
        TargetSideSelector => new[] { direction >= 0 ? RightRole : LeftRole },
        _ => Array.Empty<string>()
    };

    private void ResolveRole(string role, bool reportErrors)
    {
        if (_rig.Package.Manifest.SemanticRoles.TryGetValue(role, out var nodeId) && _rig.TryGetNode(nodeId, out _))
        {
            _nodeIds[role] = nodeId;
            _poses[role] = RigLayerTransform.Identity;
            return;
        }

        var message = $"Arm motion semantic role '{role}' is missing or unavailable for character '{_rig.Package.Manifest.Id}'.";
        _diagnostics.Add(message);
        if (reportErrors)
        {
            GD.PushError(message);
        }
    }

    private void ApplyPose(string role, RigLayerTransform pose)
    {
        pose = new RigLayerTransform(
            new Vector2(Mathf.Clamp(pose.Position.X, -80, 80), Mathf.Clamp(pose.Position.Y, -80, 80)),
            Mathf.Clamp(pose.RotationDegrees, -120, 120),
            Vector2.One);
        _poses[role] = pose;
        _rig.SetLayerTransform(_nodeIds[role], RigTransformLayer.Behaviour, pose);
    }

    private void OnRigReset(string? nodeId)
    {
        if (nodeId is null)
        {
            _playbacks.Clear();
            foreach (var role in _nodeIds.Keys.ToArray())
            {
                _poses[role] = RigLayerTransform.Identity;
            }
            return;
        }

        var resetRole = _nodeIds.FirstOrDefault(pair => pair.Value == nodeId).Key;
        if (resetRole is not null)
        {
            _playbacks.Remove(resetRole);
            _poses[resetRole] = RigLayerTransform.Identity;
        }
    }

    private static RigLayerTransform ToLayerTransform(LimbTransformDefinition definition) => new(
        new Vector2(definition.X ?? 0, definition.Y ?? 0),
        definition.Rotation ?? 0,
        Vector2.One);

    private static RigLayerTransform ScalePose(RigLayerTransform pose, float intensity) => new(
        pose.Position * intensity,
        pose.RotationDegrees * intensity,
        Vector2.One);

    private static RigLayerTransform Lerp(RigLayerTransform from, RigLayerTransform to, float weight) => new(
        from.Position.Lerp(to.Position, weight),
        Mathf.Lerp(from.RotationDegrees, to.RotationDegrees, weight),
        Vector2.One);

    private static bool IsIdentity(RigLayerTransform pose) =>
        pose.Position.LengthSquared() < 0.000001f && Mathf.Abs(pose.RotationDegrees) < 0.001f;
}
