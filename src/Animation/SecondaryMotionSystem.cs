using DesktopBuddy.CharacterLab;
using DesktopBuddy.CharacterPackages;
using Godot;

namespace DesktopBuddy.Animation;

public readonly record struct SecondaryMotionSnapshot(
    string Role,
    string NodeId,
    int Stage,
    float DirectTargetRotation,
    float DirectRotation,
    float SpringRotation,
    float SpringVelocity,
    bool Active);

/// <summary>
/// Generic secondary-expression follow chains. Character packages map semantic
/// roots and explicitly name any softer descendants; the engine never branches
/// on character-specific anatomy names.
/// </summary>
public sealed partial class SecondaryMotionSystem : Node
{
    public const string LeftRole = "secondary_expression_left";
    public const string RightRole = "secondary_expression_right";

    private sealed class StageState
    {
        public required string NodeId { get; init; }
        public required string SourceNodeId { get; init; }
        public required SecondaryMotionStageConfiguration Settings { get; init; }
        public float DirectTarget;
        public float DirectRotation;
        public float DirectVelocity;
        public float SpringRotation;
        public float SpringVelocity;
        public Vector2 PreviousSourcePosition;
        public float PreviousSourceRotation;
        public bool SourceInitialized;
    }

    private sealed class ComponentState
    {
        public required string Role { get; init; }
        public required SecondaryMotionComponentConfiguration Settings { get; init; }
        public List<StageState> Stages { get; } = new();
    }

    private readonly RuntimeRig _rig;
    private readonly SecondaryMotionConfiguration _configuration;
    private readonly List<ComponentState> _components = new();
    private readonly List<string> _diagnostics = new();
    private bool _simulationEnabled;

    public SecondaryMotionSystem(RuntimeRig rig, bool reportErrors = true)
    {
        _rig = rig;
        _configuration = rig.Package.Manifest.SecondaryMotion;
        _simulationEnabled = _configuration.Enabled;
        Name = "SecondaryMotionSystem";
        BuildChains(reportErrors);
        _rig.ResetPerformed += HandleRigReset;
        SnapToCurrentPose();
    }

    public IReadOnlyList<string> Diagnostics => _diagnostics;

    public SecondaryMotionConfiguration Configuration => _configuration;

    public bool HasComponents => _components.Any(component => component.Stages.Count > 0);

    public bool SimulationEnabled
    {
        get => _simulationEnabled;
        set
        {
            if (_simulationEnabled == value)
            {
                return;
            }

            _simulationEnabled = value;
            ClearSpringState();
            SnapSourceTransforms();
        }
    }

    public float TimeScale { get; set; } = 1f;

    public float StiffnessMultiplier { get; set; } = 1f;

    public float DampingMultiplier { get; set; } = 1f;

    public float ResponseMultiplier { get; set; } = 1f;

    public override void _Process(double delta) =>
        Advance((float)delta * Mathf.Clamp(TimeScale, 0.01f, 4f));

    public override void _ExitTree()
    {
        _rig.ResetPerformed -= HandleRigReset;
    }

    /// <summary>Deterministic update entry point shared by Godot processing and smoke tests.</summary>
    public void Advance(float delta)
    {
        if (delta <= 0 || !HasComponents)
        {
            return;
        }

        var safeDelta = Mathf.Min(delta, _configuration.MaxDelta);
        foreach (var component in _components)
        {
            foreach (var stage in component.Stages)
            {
                AdvanceDirectPose(stage, component.Settings, safeDelta);
                ApplyDirectLayer(stage);

                if (!_rig.TryGetNode(stage.SourceNodeId, out var source))
                {
                    continue;
                }

                var sourcePosition = source.GlobalPosition;
                var sourceRotation = Mathf.RadToDeg(source.GlobalRotation);
                if (!stage.SourceInitialized)
                {
                    StoreSourceTransform(stage, sourcePosition, sourceRotation);
                    ApplySpringLayer(stage);
                    continue;
                }

                var positionDelta = sourcePosition - stage.PreviousSourcePosition;
                var rotationDelta = DeltaDegrees(stage.PreviousSourceRotation, sourceRotation);
                StoreSourceTransform(stage, sourcePosition, sourceRotation);

                if (positionDelta.Length() > _configuration.TeleportDistance ||
                    Mathf.Abs(rotationDelta) > _configuration.TeleportRotation)
                {
                    ClearSpring(stage);
                    ApplySpringLayer(stage);
                    continue;
                }

                if (!_simulationEnabled)
                {
                    ClearSpring(stage);
                    ApplySpringLayer(stage);
                    continue;
                }

                if (Mathf.Abs(rotationDelta) < stage.Settings.MotionThreshold)
                {
                    rotationDelta = 0;
                }

                if (positionDelta.Length() < stage.Settings.PositionThreshold)
                {
                    positionDelta = Vector2.Zero;
                }

                var input = rotationDelta * stage.Settings.RotationResponse +
                    positionDelta.X * stage.Settings.HorizontalResponse +
                    positionDelta.Y * stage.Settings.VerticalResponse;
                input = Mathf.Clamp(
                    input * stage.Settings.ResponseStrength * Mathf.Clamp(ResponseMultiplier, 0, 3),
                    -stage.Settings.MaxInput,
                    stage.Settings.MaxInput);
                stage.SpringRotation = Mathf.Clamp(
                    stage.SpringRotation - input,
                    -stage.Settings.MaxRotation,
                    stage.Settings.MaxRotation);

                AdvanceSpring(
                    ref stage.SpringRotation,
                    ref stage.SpringVelocity,
                    0,
                    stage.Settings.Stiffness * Mathf.Clamp(StiffnessMultiplier, 0.1f, 3),
                    stage.Settings.Damping * Mathf.Clamp(DampingMultiplier, 0.1f, 3),
                    safeDelta,
                    stage.Settings.MaxRotation);
                ApplySpringLayer(stage);
            }
        }
    }

    public void AntennaPerk() => SetDirectPreset(component => component.PerkRotation);

    public void AntennaDroop() => SetDirectPreset(component => component.DroopRotation);

    public void AntennaForward() => SetDirectPreset(component => component.ForwardRotation);

    public bool SetDirectPose(string semanticRole, float rotationDegrees)
    {
        var component = _components.FirstOrDefault(candidate => candidate.Role == semanticRole);
        if (component is null)
        {
            return false;
        }

        SetComponentDirectTarget(component, rotationDegrees);
        return true;
    }

    public void AntennaAsymmetry(bool left)
    {
        var selectedRole = left ? LeftRole : RightRole;
        var found = false;
        foreach (var component in _components)
        {
            var target = component.Role == selectedRole ? component.Settings.AsymmetryRotation : 0;
            if (component.Role == selectedRole)
            {
                found = true;
            }

            SetComponentDirectTarget(component, target);
        }

        if (!found && _components.Count == 1)
        {
            SetComponentDirectTarget(_components[0], _components[0].Settings.AsymmetryRotation);
        }
    }

    public void AntennaBounce()
    {
        for (var componentIndex = 0; componentIndex < _components.Count; componentIndex++)
        {
            var component = _components[componentIndex];
            var sign = Mathf.Sign(component.Settings.PerkRotation);
            if (Mathf.IsZeroApprox(sign))
            {
                sign = componentIndex % 2 == 0 ? 1 : -1;
            }

            for (var stageIndex = 0; stageIndex < component.Stages.Count; stageIndex++)
            {
                var stage = component.Stages[stageIndex];
                stage.SpringVelocity += sign * component.Settings.BounceImpulse * (1 + stageIndex * 0.18f);
                stage.SpringVelocity = Mathf.Clamp(stage.SpringVelocity, -240, 240);
            }
        }
    }

    public void AntennaReset() => SnapToCurrentPose(resetDirectPose: true);

    /// <summary>Clears accumulated velocity without deriving an impulse from the snap.</summary>
    public void SnapToCurrentPose(bool resetDirectPose = false)
    {
        foreach (var component in _components)
        {
            foreach (var stage in component.Stages)
            {
                if (resetDirectPose)
                {
                    stage.DirectTarget = 0;
                    stage.DirectRotation = 0;
                    stage.DirectVelocity = 0;
                }

                ClearSpring(stage);
                ApplyDirectLayer(stage);
                ApplySpringLayer(stage);
            }
        }

        SnapSourceTransforms();
    }

    public IReadOnlyList<SecondaryMotionSnapshot> GetSnapshots()
    {
        var result = new List<SecondaryMotionSnapshot>();
        foreach (var component in _components)
        {
            for (var index = 0; index < component.Stages.Count; index++)
            {
                var stage = component.Stages[index];
                result.Add(new SecondaryMotionSnapshot(
                    component.Role,
                    stage.NodeId,
                    index,
                    stage.DirectTarget,
                    stage.DirectRotation,
                    stage.SpringRotation,
                    stage.SpringVelocity,
                    Mathf.Abs(stage.DirectTarget - stage.DirectRotation) > 0.01f ||
                    Mathf.Abs(stage.DirectVelocity) > 0.02f || Mathf.Abs(stage.SpringRotation) > 0.01f ||
                    Mathf.Abs(stage.SpringVelocity) > 0.02f));
            }
        }

        return result;
    }

    private void BuildChains(bool reportErrors)
    {
        foreach (var (role, settings) in _configuration.Components)
        {
            if (!_rig.Package.Manifest.SemanticRoles.TryGetValue(role, out var rootNodeId) ||
                !_rig.TryGetNode(rootNodeId, out _))
            {
                AddDiagnostic(
                    $"Secondary motion semantic role '{role}' is missing or unavailable for character '{_rig.Package.Manifest.Id}'.",
                    reportErrors);
                continue;
            }

            if (!_rig.Package.Manifest.SemanticRoles.TryGetValue(settings.SourceRole, out var sourceNodeId) ||
                !_rig.TryGetNode(sourceNodeId, out _))
            {
                AddDiagnostic(
                    $"Secondary motion source role '{settings.SourceRole}' for '{role}' is missing or unavailable.",
                    reportErrors);
                continue;
            }

            var component = new ComponentState { Role = role, Settings = settings };
            component.Stages.Add(new StageState
            {
                NodeId = rootNodeId,
                SourceNodeId = sourceNodeId,
                Settings = settings
            });

            var previousNodeId = rootNodeId;
            foreach (var descendant in settings.Descendants)
            {
                if (descendant.Node is null || !_rig.TryGetNode(descendant.Node, out var descendantNode))
                {
                    AddDiagnostic($"Secondary motion descendant for '{role}' is unavailable.", reportErrors);
                    break;
                }

                if (descendantNode.GetParent() is not Node2D parent || parent.Name != previousNodeId)
                {
                    AddDiagnostic(
                        $"Secondary motion descendant '{descendant.Node}' for '{role}' is not a direct child of '{previousNodeId}'.",
                        reportErrors);
                    break;
                }

                component.Stages.Add(new StageState
                {
                    NodeId = descendant.Node,
                    SourceNodeId = previousNodeId,
                    Settings = descendant
                });
                previousNodeId = descendant.Node;
            }

            _components.Add(component);
        }
    }

    private void SetDirectPreset(Func<SecondaryMotionComponentConfiguration, float> targetSelector)
    {
        foreach (var component in _components)
        {
            SetComponentDirectTarget(component, targetSelector(component.Settings));
        }
    }

    private static void SetComponentDirectTarget(ComponentState component, float rootTarget)
    {
        foreach (var stage in component.Stages)
        {
            stage.DirectTarget = Mathf.Clamp(
                rootTarget * stage.Settings.PoseInfluence,
                -stage.Settings.MaxRotation,
                stage.Settings.MaxRotation);
        }
    }

    private void AdvanceDirectPose(
        StageState stage,
        SecondaryMotionComponentConfiguration component,
        float delta)
    {
        AdvanceSpring(
            ref stage.DirectRotation,
            ref stage.DirectVelocity,
            stage.DirectTarget,
            component.PoseStiffness,
            component.PoseDamping,
            delta,
            stage.Settings.MaxRotation);
    }

    private void AdvanceSpring(
        ref float position,
        ref float velocity,
        float target,
        float stiffness,
        float damping,
        float delta,
        float limit)
    {
        var remaining = delta;
        var stepLimit = _configuration.FixedStep;
        while (remaining > 0.000001f)
        {
            var step = Mathf.Min(remaining, stepLimit);
            var acceleration = stiffness * (target - position) - damping * velocity;
            velocity += acceleration * step;
            position += velocity * step;
            position = Mathf.Clamp(position, -limit, limit);
            if ((position <= -limit && velocity < 0) || (position >= limit && velocity > 0))
            {
                velocity = 0;
            }

            remaining -= step;
        }

        if (!float.IsFinite(position) || !float.IsFinite(velocity))
        {
            position = Mathf.Clamp(target, -limit, limit);
            velocity = 0;
        }
    }

    private void ClearSpringState()
    {
        foreach (var component in _components)
        {
            foreach (var stage in component.Stages)
            {
                ClearSpring(stage);
                ApplySpringLayer(stage);
            }
        }
    }

    private static void ClearSpring(StageState stage)
    {
        stage.SpringRotation = 0;
        stage.SpringVelocity = 0;
    }

    private void ApplyDirectLayer(StageState stage) => _rig.SetLayerTransform(
        stage.NodeId,
        RigTransformLayer.DirectPose,
        new RigLayerTransform(Vector2.Zero, stage.DirectRotation, Vector2.One));

    private void ApplySpringLayer(StageState stage) => _rig.SetLayerTransform(
        stage.NodeId,
        RigTransformLayer.SecondaryMotion,
        new RigLayerTransform(Vector2.Zero, stage.SpringRotation, Vector2.One));

    private void SnapSourceTransforms()
    {
        foreach (var component in _components)
        {
            foreach (var stage in component.Stages)
            {
                if (_rig.TryGetNode(stage.SourceNodeId, out var source))
                {
                    StoreSourceTransform(stage, source.GlobalPosition, Mathf.RadToDeg(source.GlobalRotation));
                }
                else
                {
                    stage.SourceInitialized = false;
                }
            }
        }
    }

    private static void StoreSourceTransform(StageState stage, Vector2 position, float rotation)
    {
        stage.PreviousSourcePosition = position;
        stage.PreviousSourceRotation = rotation;
        stage.SourceInitialized = true;
    }

    private void HandleRigReset(string? nodeId)
    {
        if (nodeId is null)
        {
            SnapToCurrentPose(resetDirectPose: true);
            return;
        }

        foreach (var component in _components)
        {
            foreach (var stage in component.Stages.Where(stage => stage.NodeId == nodeId))
            {
                stage.DirectTarget = 0;
                stage.DirectRotation = 0;
                stage.DirectVelocity = 0;
            }
        }

        SnapToCurrentPose();
    }

    private void AddDiagnostic(string message, bool reportErrors)
    {
        _diagnostics.Add(message);
        if (reportErrors)
        {
            GD.PushError(message);
        }
    }

    private static float DeltaDegrees(float previous, float current)
    {
        var delta = (current - previous) % 360f;
        if (delta > 180)
        {
            delta -= 360;
        }
        else if (delta < -180)
        {
            delta += 360;
        }

        return delta;
    }
}
