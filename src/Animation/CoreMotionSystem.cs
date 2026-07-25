using DesktopBuddy.Attention;
using DesktopBuddy.CharacterLab;
using DesktopBuddy.CharacterPackages;
using Godot;

namespace DesktopBuddy.Animation;

public enum MotionPriority
{
    Micro,
    Normal,
    Reaction
}

public enum MotionEasing
{
    EaseInOut,
    EaseOut,
    Overshoot,
    DampedSpring
}

public enum InspectMotionPhase
{
    Inactive,
    Notice,
    HeadTilt,
    BodyLean,
    Watching,
    ReleaseDelay,
    BodyRelease,
    HeadRelease,
    Settling
}

internal enum PrimitiveKind
{
    HeadTilt,
    HeadTurn,
    HeadBob,
    Lean,
    Squash,
    Stretch,
    Bounce,
    Recoil,
    Settle
}

internal readonly record struct MotionPose(
    Vector2 HeadPosition,
    float HeadRotation,
    Vector2 BodyPosition,
    float BodyRotation,
    Vector2 BodyScale)
{
    public static MotionPose Neutral => new(Vector2.Zero, 0, Vector2.Zero, 0, Vector2.One);

    public static MotionPose Lerp(MotionPose from, MotionPose to, float weight) => new(
        from.HeadPosition.Lerp(to.HeadPosition, weight),
        Mathf.Lerp(from.HeadRotation, to.HeadRotation, weight),
        from.BodyPosition.Lerp(to.BodyPosition, weight),
        Mathf.Lerp(from.BodyRotation, to.BodyRotation, weight),
        from.BodyScale.Lerp(to.BodyScale, weight));
}

internal sealed record PrimitivePlayback(
    PrimitiveKind Kind,
    string Name,
    MotionPriority Priority,
    float Direction,
    float Intensity,
    float Duration,
    MotionEasing Easing,
    float Overshoot,
    MotionPose StartPose);

/// <summary>
/// Generic, semantic-role-driven core motion. Runtime transforms are written only
/// to behaviour and micro-motion layers owned by RuntimeRig.
/// </summary>
public sealed partial class CoreMotionSystem : Node
{
    public const string HeadRole = "head";
    public const string BodyRole = "body";

    private readonly RuntimeRig _rig;
    private readonly CoreMotionConfiguration _configuration;
    private readonly BreathingConfiguration _breathing;
    private readonly RandomNumberGenerator _random = new();
    private readonly List<string> _diagnostics = new();
    private readonly string? _headNodeId;
    private readonly string? _bodyNodeId;
    private PrimitivePlayback? _primitive;
    private MotionPose _behaviourPose = MotionPose.Neutral;
    private MotionPose _phaseStartPose = MotionPose.Neutral;
    private float _primitiveElapsed;
    private float _inspectElapsed;
    private float _inspectDirection = 1;
    private bool _interestFadeRaised;
    private float _breathingElapsed;
    private float _breathingDuration;
    private float _breathingPauseRemaining;
    private MotionPose _microPose = MotionPose.Neutral;

    public CoreMotionSystem(RuntimeRig rig, bool reportErrors = true, ulong? randomSeed = null)
    {
        _rig = rig;
        _configuration = rig.Package.Manifest.Motion;
        _breathing = rig.Package.Manifest.Breathing;
        Name = "CoreMotionSystem";

        if (randomSeed is { } seed)
        {
            _random.Seed = seed;
        }
        else
        {
            _random.Randomize();
        }

        _headNodeId = ResolveRole(HeadRole, reportErrors);
        _bodyNodeId = ResolveRole(BodyRole, reportErrors);
        _breathingDuration = RandomBreathingDuration();
        ApplyLayers();
    }

    public event Action? InspectInterestFaded;

    public IAttentionTarget? TargetProvider { get; set; }

    public IReadOnlyList<string> Diagnostics => _diagnostics;

    public CoreMotionConfiguration Configuration => _configuration;

    public BreathingConfiguration BreathingConfiguration => _breathing;

    public bool BreathingEnabled { get; set; } = true;

    public float TimeScale { get; set; } = 1f;

    public float ExpressionSpeedMultiplier { get; set; } = 1f;

    public float ExpressionAmplitudeMultiplier { get; set; } = 1f;

    public InspectMotionPhase InspectPhase { get; private set; } = InspectMotionPhase.Inactive;

    public string ActivePrimitive => InspectPhase != InspectMotionPhase.Inactive
        ? $"Inspect/{InspectPhase}"
        : _primitive?.Name ?? (BreathingEnabled ? "Breathe" : "None");

    public MotionPriority ActivePriority => InspectPhase != InspectMotionPhase.Inactive
        ? MotionPriority.Normal
        : _primitive?.Priority ?? MotionPriority.Micro;

    public float PrimitiveProgress => InspectPhase != InspectMotionPhase.Inactive
        ? InspectProgress()
        : _primitive is null ? 0 : Mathf.Clamp(_primitiveElapsed / _primitive.Duration, 0, 1);

    public Vector2 BehaviourHeadPositionOffset => _behaviourPose.HeadPosition;

    public float BehaviourHeadRotationOffset => _behaviourPose.HeadRotation;

    public Vector2 BodyPositionOffset => _behaviourPose.BodyPosition;

    public float BodyRotationOffset => _behaviourPose.BodyRotation;

    public Vector2 BodyScaleOffset => _behaviourPose.BodyScale;

    public Vector2 BreathingPositionOffset => _microPose.BodyPosition;

    public Vector2 BreathingScaleOffset => _microPose.BodyScale;

    public override void _Process(double delta) => Advance((float)delta * Mathf.Clamp(TimeScale, 0.01f, 4f));

    public void Advance(float delta)
    {
        if (delta <= 0)
        {
            return;
        }

        AdvanceBreathing(delta);
        if (InspectPhase != InspectMotionPhase.Inactive)
        {
            AdvanceInspect(delta);
        }
        else
        {
            AdvancePrimitive(delta);
        }

        ApplyLayers();
    }

    public bool PlayHeadTilt(
        float direction,
        float intensity = 1,
        float duration = 1.15f,
        MotionEasing easing = MotionEasing.EaseInOut,
        float overshoot = 0.04f) =>
        StartPrimitive(PrimitiveKind.HeadTilt, "Head Tilt", MotionPriority.Normal, direction, intensity, duration, easing, overshoot);

    public bool PlayHeadTurn(float direction, float intensity = 1, float duration = 0.9f) =>
        StartPrimitive(PrimitiveKind.HeadTurn, "Head Turn", MotionPriority.Normal, direction, intensity, duration, MotionEasing.EaseInOut, 0);

    public bool PlayHeadBob(float direction = -1, float intensity = 1, float duration = 0.8f) =>
        StartPrimitive(PrimitiveKind.HeadBob, "Head Bob", MotionPriority.Normal, direction, intensity, duration, MotionEasing.EaseOut, 0);

    public bool PlayLean(float direction, float intensity = 1, float duration = 1.25f) =>
        StartPrimitive(PrimitiveKind.Lean, "Body Lean", MotionPriority.Normal, direction, intensity, duration, MotionEasing.EaseInOut, 0.04f);

    public bool PlaySquash(float intensity = 1, float duration = 0.8f) =>
        StartPrimitive(PrimitiveKind.Squash, "Squash", MotionPriority.Normal, 1, intensity, duration, MotionEasing.EaseOut, 0);

    public bool PlayStretch(float intensity = 1, float duration = 0.8f) =>
        StartPrimitive(PrimitiveKind.Stretch, "Stretch", MotionPriority.Normal, 1, intensity, duration, MotionEasing.EaseOut, 0);

    public bool PlayBounce(float intensity = 1, float duration = 1.05f) =>
        StartPrimitive(PrimitiveKind.Bounce, "Bounce", MotionPriority.Normal, 1, intensity, duration, MotionEasing.DampedSpring, 0.04f);

    public bool PlayRecoil(float stimulusDirection, float intensity = 1, float duration = 0.82f) =>
        StartPrimitive(PrimitiveKind.Recoil, "Recoil", MotionPriority.Reaction, stimulusDirection, intensity, duration, MotionEasing.Overshoot, 0.08f);

    public bool Settle(float duration = -1) => StartPrimitive(
        PrimitiveKind.Settle,
        "Settle",
        MotionPriority.Reaction,
        1,
        1,
        duration > 0 ? duration : _configuration.SettleDuration,
        MotionEasing.DampedSpring,
        0.04f);

    public bool RunInspectSequence()
    {
        if (TargetProvider is not { IsActive: true } target)
        {
            return false;
        }

        _primitive = null;
        _primitiveElapsed = 0;
        _inspectDirection = Mathf.Sign(target.GlobalPosition.X - _rig.GlobalPosition.X);
        if (Mathf.IsZeroApprox(_inspectDirection))
        {
            _inspectDirection = 1;
        }

        _behaviourPose = MotionPose.Neutral;
        _phaseStartPose = MotionPose.Neutral;
        _inspectElapsed = 0;
        _interestFadeRaised = false;
        InspectPhase = InspectMotionPhase.Notice;
        ApplyLayers();
        return true;
    }

    public void InterruptInspect()
    {
        if (InspectPhase == InspectMotionPhase.Inactive || InspectPhase >= InspectMotionPhase.ReleaseDelay)
        {
            return;
        }

        BeginInspectPhase(InspectMotionPhase.ReleaseDelay);
    }

    public void ResetMotion()
    {
        _primitive = null;
        InspectPhase = InspectMotionPhase.Inactive;
        _behaviourPose = MotionPose.Neutral;
        _microPose = MotionPose.Neutral;
        _primitiveElapsed = 0;
        _inspectElapsed = 0;
        if (_headNodeId is not null)
        {
            _rig.ClearLayer(_headNodeId, RigTransformLayer.Behaviour);
        }

        if (_bodyNodeId is not null)
        {
            _rig.ClearLayer(_bodyNodeId, RigTransformLayer.Behaviour);
            _rig.ClearLayer(_bodyNodeId, RigTransformLayer.MicroMotion);
        }
    }

    private bool StartPrimitive(
        PrimitiveKind kind,
        string name,
        MotionPriority priority,
        float direction,
        float intensity,
        float duration,
        MotionEasing easing,
        float overshoot)
    {
        if (duration <= 0 || (_primitive is not null && _primitive.Priority > priority))
        {
            return false;
        }

        if (InspectPhase != InspectMotionPhase.Inactive)
        {
            if (priority < MotionPriority.Reaction)
            {
                return false;
            }

            InspectPhase = InspectMotionPhase.Inactive;
        }

        _primitive = new PrimitivePlayback(
            kind,
            name,
            priority,
            Mathf.Sign(direction) == 0 ? 1 : Mathf.Sign(direction),
            Mathf.Clamp(intensity, 0, 1),
            duration,
            easing,
            Mathf.Clamp(overshoot, 0, 0.2f),
            _behaviourPose);
        _primitiveElapsed = 0;
        return true;
    }

    private void AdvancePrimitive(float delta)
    {
        if (_primitive is null)
        {
            _behaviourPose = MotionPose.Neutral;
            return;
        }

        _primitiveElapsed += delta;
        var progress = Mathf.Clamp(_primitiveElapsed / _primitive.Duration, 0, 1);
        var sampledPose = SamplePrimitive(_primitive, progress);
        _behaviourPose = _primitive.Kind == PrimitiveKind.Lean
            ? ClampLeanPose(sampledPose)
            : ClampPose(sampledPose);
        if (progress >= 1)
        {
            _behaviourPose = MotionPose.Neutral;
            _primitive = null;
            _primitiveElapsed = 0;
        }
    }

    private MotionPose SamplePrimitive(PrimitivePlayback primitive, float progress)
    {
        if (primitive.Kind == PrimitiveKind.Settle)
        {
            return MotionPose.Lerp(primitive.StartPose, MotionPose.Neutral, DampedSpring(progress));
        }

        if (primitive.Kind == PrimitiveKind.Bounce)
        {
            return SampleBounce(primitive, progress);
        }

        if (primitive.Kind == PrimitiveKind.Recoil)
        {
            return SampleRecoil(primitive, progress);
        }

        var pulse = Pulse(progress, primitive.Easing, primitive.Overshoot);
        var target = primitive.Kind switch
        {
            PrimitiveKind.HeadTilt => new MotionPose(
                Vector2.Zero,
                primitive.Direction * _configuration.HeadTiltMax * primitive.Intensity,
                Vector2.Zero,
                0,
                Vector2.One),
            PrimitiveKind.HeadTurn => new MotionPose(
                new Vector2(primitive.Direction * 2.5f * primitive.Intensity, 0),
                primitive.Direction * _configuration.HeadTiltMax * 0.55f * primitive.Intensity,
                Vector2.Zero,
                0,
                Vector2.One),
            PrimitiveKind.HeadBob => new MotionPose(
                new Vector2(0, primitive.Direction * 6f * primitive.Intensity),
                0,
                Vector2.Zero,
                0,
                Vector2.One),
            PrimitiveKind.Lean => LeanPose(primitive.Direction, primitive.Intensity),
            PrimitiveKind.Squash => ScalePose(_configuration.SquashMax * primitive.Intensity, squash: true),
            PrimitiveKind.Stretch => ScalePose(_configuration.StretchMax * primitive.Intensity, squash: false),
            _ => MotionPose.Neutral
        };
        return MotionPose.Lerp(primitive.StartPose, target, pulse);
    }

    private MotionPose SampleBounce(PrimitivePlayback primitive, float progress)
    {
        var intensity = primitive.Intensity;
        if (progress < 0.2f)
        {
            return MotionPose.Lerp(primitive.StartPose, ScalePose(_configuration.SquashMax * 0.65f * intensity, true), EaseInOut(progress / 0.2f));
        }

        if (progress < 0.5f)
        {
            var rise = EaseOut((progress - 0.2f) / 0.3f);
            var pose = ScalePose(_configuration.StretchMax * 0.45f * intensity, false);
            pose = pose with { BodyPosition = pose.BodyPosition + new Vector2(0, -_configuration.BounceHeight * intensity * rise) };
            return pose;
        }

        if (progress < 0.68f)
        {
            var fall = EaseInOut((progress - 0.5f) / 0.18f);
            var landing = ScalePose(_configuration.SquashMax * 0.42f * intensity, true);
            return MotionPose.Lerp(
                landing with { BodyPosition = new Vector2(0, -_configuration.BounceHeight * intensity) },
                landing,
                fall);
        }

        var settle = DampedSpring((progress - 0.68f) / 0.32f);
        return MotionPose.Lerp(ScalePose(_configuration.SquashMax * 0.42f * intensity, true), MotionPose.Neutral, settle);
    }

    private MotionPose SampleRecoil(PrimitivePlayback primitive, float progress)
    {
        var away = -primitive.Direction;
        var peak = new MotionPose(
            new Vector2(away * 3f * primitive.Intensity, 2f * primitive.Intensity),
            away * _configuration.HeadTiltMax * 0.35f * primitive.Intensity,
            new Vector2(away * _configuration.RecoilStrength * primitive.Intensity, 2f * primitive.Intensity),
            away * _configuration.BodyLeanMax * 0.55f * primitive.Intensity,
            ScalePose(_configuration.SquashMax * 0.55f * primitive.Intensity, true).BodyScale);
        if (progress < 0.22f)
        {
            return MotionPose.Lerp(primitive.StartPose, peak, EaseOut(progress / 0.22f));
        }

        return MotionPose.Lerp(peak, MotionPose.Neutral, DampedSpring((progress - 0.22f) / 0.78f));
    }

    private void AdvanceInspect(float delta)
    {
        if (InspectPhase < InspectMotionPhase.ReleaseDelay && TargetProvider is not { IsActive: true })
        {
            BeginInspectPhase(InspectMotionPhase.ReleaseDelay);
        }

        _inspectElapsed += delta;
        switch (InspectPhase)
        {
            case InspectMotionPhase.Notice:
                _behaviourPose = MotionPose.Neutral;
                if (_inspectElapsed >= _configuration.InspectInterestDelay)
                {
                    BeginInspectPhase(InspectMotionPhase.HeadTilt);
                }
                break;
            case InspectMotionPhase.HeadTilt:
                var tiltProgress = Mathf.Clamp(_inspectElapsed / _configuration.InspectTiltDuration, 0, 1);
                _behaviourPose = MotionPose.Lerp(
                    _phaseStartPose,
                    new MotionPose(Vector2.Zero, _inspectDirection * _configuration.HeadTiltMax * 0.68f, Vector2.Zero, 0, Vector2.One),
                    EaseInOut(tiltProgress));
                if (tiltProgress >= 1)
                {
                    BeginInspectPhase(InspectMotionPhase.BodyLean);
                }
                break;
            case InspectMotionPhase.BodyLean:
                var leanProgress = Mathf.Clamp(_inspectElapsed / _configuration.InspectLeanDuration, 0, 1);
                var inspectPose = LeanPose(_inspectDirection, 0.68f) with
                {
                    HeadRotation = _inspectDirection * _configuration.HeadTiltMax * 0.68f
                };
                _behaviourPose = MotionPose.Lerp(_phaseStartPose, inspectPose, EaseInOut(leanProgress));
                if (leanProgress >= 1)
                {
                    BeginInspectPhase(InspectMotionPhase.Watching);
                }
                break;
            case InspectMotionPhase.Watching:
                var baseWatch = LeanPose(_inspectDirection, 0.68f) with
                {
                    HeadRotation = _inspectDirection * _configuration.HeadTiltMax * 0.68f
                };
                var watchDrift = Mathf.Sin(_inspectElapsed * 2.15f);
                _behaviourPose = baseWatch with
                {
                    HeadPosition = new Vector2(0, watchDrift * 0.45f),
                    HeadRotation = baseWatch.HeadRotation + watchDrift * 0.18f
                };
                if (_inspectElapsed >= 1.65f && !_interestFadeRaised)
                {
                    _interestFadeRaised = true;
                    InspectInterestFaded?.Invoke();
                    BeginInspectPhase(InspectMotionPhase.ReleaseDelay);
                }
                break;
            case InspectMotionPhase.ReleaseDelay:
                _behaviourPose = _phaseStartPose;
                if (_inspectElapsed >= _configuration.InspectReleaseDelay)
                {
                    BeginInspectPhase(InspectMotionPhase.BodyRelease);
                }
                break;
            case InspectMotionPhase.BodyRelease:
                var bodyRelease = Mathf.Clamp(_inspectElapsed / 0.34f, 0, 1);
                _behaviourPose = _phaseStartPose with
                {
                    BodyPosition = _phaseStartPose.BodyPosition.Lerp(Vector2.Zero, EaseInOut(bodyRelease)),
                    BodyRotation = Mathf.Lerp(_phaseStartPose.BodyRotation, 0, EaseInOut(bodyRelease)),
                    BodyScale = _phaseStartPose.BodyScale.Lerp(Vector2.One, EaseInOut(bodyRelease))
                };
                if (bodyRelease >= 1)
                {
                    BeginInspectPhase(InspectMotionPhase.HeadRelease);
                }
                break;
            case InspectMotionPhase.HeadRelease:
                var headRelease = Mathf.Clamp(_inspectElapsed / 0.3f, 0, 1);
                _behaviourPose = _phaseStartPose with
                {
                    HeadPosition = _phaseStartPose.HeadPosition.Lerp(Vector2.Zero, EaseInOut(headRelease)),
                    HeadRotation = Mathf.Lerp(_phaseStartPose.HeadRotation, 0, EaseInOut(headRelease))
                };
                if (headRelease >= 1)
                {
                    BeginInspectPhase(InspectMotionPhase.Settling);
                }
                break;
            case InspectMotionPhase.Settling:
                var settling = Mathf.Clamp(_inspectElapsed / _configuration.SettleDuration, 0, 1);
                _behaviourPose = MotionPose.Lerp(_phaseStartPose, MotionPose.Neutral, DampedSpring(settling));
                if (settling >= 1)
                {
                    _behaviourPose = MotionPose.Neutral;
                    InspectPhase = InspectMotionPhase.Inactive;
                    _inspectElapsed = 0;
                }
                break;
        }
    }

    private void BeginInspectPhase(InspectMotionPhase phase)
    {
        _phaseStartPose = _behaviourPose;
        _inspectElapsed = 0;
        InspectPhase = phase;
    }

    private void AdvanceBreathing(float delta)
    {
        if (!BreathingEnabled)
        {
            _microPose = MotionPose.Neutral;
            return;
        }

        var speedMultiplier = Mathf.Clamp(ExpressionSpeedMultiplier, 0.4f, 1.8f);
        var amplitudeMultiplier = Mathf.Clamp(ExpressionAmplitudeMultiplier, 0.35f, 1.8f);
        delta *= speedMultiplier;

        if (_breathingPauseRemaining > 0)
        {
            _breathingPauseRemaining = Mathf.Max(0, _breathingPauseRemaining - delta);
            _microPose = MotionPose.Neutral;
            return;
        }

        _breathingElapsed += delta;
        if (_breathingElapsed >= _breathingDuration)
        {
            _breathingElapsed %= _breathingDuration;
            _breathingDuration = RandomBreathingDuration();
            _breathingPauseRemaining = _random.RandfRange(0, _breathing.PauseMax);
        }

        var phase = _breathingElapsed / _breathingDuration;
        var wave = (1 - Mathf.Cos(phase * Mathf.Tau)) * 0.5f;
        wave = EaseInOut(wave);
        var verticalScale = 1 + _breathing.Amplitude * amplitudeMultiplier * wave;
        _microPose = MotionPose.Neutral with
        {
            BodyPosition = new Vector2(
                0,
                _configuration.GroundingPivotY * (1 - verticalScale) -
                    _breathing.VerticalOffset * amplitudeMultiplier * wave * 0.25f),
            BodyScale = new Vector2(
                1 - _breathing.Amplitude * amplitudeMultiplier * wave * 0.18f,
                verticalScale)
        };
    }

    private MotionPose LeanPose(float direction, float intensity) => new(
        new Vector2(direction * 1.4f * intensity, -0.5f * intensity),
        direction * _configuration.HeadTiltMax * 0.12f * intensity,
        new Vector2(direction * _configuration.BodyLeanDistance * intensity, 0),
        direction * _configuration.BodyLeanMax * intensity,
        Vector2.One);

    private MotionPose ScalePose(float amount, bool squash)
    {
        var scale = squash
            ? new Vector2(1 + amount * 0.55f, 1 - amount)
            : new Vector2(1 - amount * 0.35f, 1 + amount);
        return MotionPose.Neutral with
        {
            BodyPosition = new Vector2(0, _configuration.GroundingPivotY * (1 - scale.Y)),
            BodyScale = scale
        };
    }

    private void ApplyLayers()
    {
        _behaviourPose = ClampPose(_behaviourPose);
        if (_headNodeId is not null)
        {
            _rig.SetLayerTransform(
                _headNodeId,
                RigTransformLayer.Behaviour,
                new RigLayerTransform(_behaviourPose.HeadPosition, _behaviourPose.HeadRotation, Vector2.One));
        }

        if (_bodyNodeId is not null)
        {
            var safeMicroScale = ClampComposedMicroScale(_behaviourPose.BodyScale, _microPose.BodyScale);
            _microPose = _microPose with { BodyScale = safeMicroScale };
            _rig.SetLayerTransform(
                _bodyNodeId,
                RigTransformLayer.Behaviour,
                new RigLayerTransform(_behaviourPose.BodyPosition, _behaviourPose.BodyRotation, _behaviourPose.BodyScale));
            _rig.SetLayerTransform(
                _bodyNodeId,
                RigTransformLayer.MicroMotion,
                new RigLayerTransform(_microPose.BodyPosition, 0, _microPose.BodyScale));
        }
    }

    private MotionPose ClampPose(MotionPose pose) => pose with
    {
        HeadRotation = Mathf.Clamp(pose.HeadRotation, -_configuration.HeadTiltMax, _configuration.HeadTiltMax),
        BodyPosition = new Vector2(
            Mathf.Clamp(
                pose.BodyPosition.X,
                -Mathf.Max(_configuration.BodyLeanDistance, _configuration.RecoilStrength),
                Mathf.Max(_configuration.BodyLeanDistance, _configuration.RecoilStrength)),
            pose.BodyPosition.Y),
        BodyRotation = Mathf.Clamp(pose.BodyRotation, -_configuration.BodyLeanMax, _configuration.BodyLeanMax),
        BodyScale = new Vector2(
            Mathf.Clamp(
                pose.BodyScale.X,
                1 - _configuration.StretchMax * 0.35f,
                1 + _configuration.SquashMax * 0.55f),
            Mathf.Clamp(
                pose.BodyScale.Y,
                1 - _configuration.SquashMax,
                1 + _configuration.StretchMax))
    };

    private MotionPose ClampLeanPose(MotionPose pose) => ClampPose(pose) with
    {
        BodyPosition = new Vector2(
            Mathf.Clamp(pose.BodyPosition.X, -_configuration.BodyLeanDistance, _configuration.BodyLeanDistance),
            pose.BodyPosition.Y)
    };

    private Vector2 ClampComposedMicroScale(Vector2 behaviourScale, Vector2 microScale)
    {
        var combined = behaviourScale * microScale;
        var safeCombined = new Vector2(
            Mathf.Clamp(
                combined.X,
                1 - _configuration.StretchMax * 0.35f,
                1 + _configuration.SquashMax * 0.55f),
            Mathf.Clamp(
                combined.Y,
                1 - _configuration.SquashMax,
                1 + _configuration.StretchMax));
        return new Vector2(
            safeCombined.X / Mathf.Max(behaviourScale.X, 0.001f),
            safeCombined.Y / Mathf.Max(behaviourScale.Y, 0.001f));
    }

    private string? ResolveRole(string role, bool reportErrors)
    {
        if (_rig.Package.Manifest.SemanticRoles.TryGetValue(role, out var nodeId) && _rig.TryGetNode(nodeId, out _))
        {
            return nodeId;
        }

        var message = $"Core motion semantic role '{role}' is missing or unavailable for character '{_rig.Package.Manifest.Id}'.";
        _diagnostics.Add(message);
        if (reportErrors)
        {
            GD.PushError(message);
        }

        return null;
    }

    private float InspectProgress() => InspectPhase switch
    {
        InspectMotionPhase.Notice => Mathf.Clamp(_inspectElapsed / Mathf.Max(_configuration.InspectInterestDelay, 0.001f), 0, 1),
        InspectMotionPhase.HeadTilt => Mathf.Clamp(_inspectElapsed / _configuration.InspectTiltDuration, 0, 1),
        InspectMotionPhase.BodyLean => Mathf.Clamp(_inspectElapsed / _configuration.InspectLeanDuration, 0, 1),
        InspectMotionPhase.ReleaseDelay => Mathf.Clamp(_inspectElapsed / Mathf.Max(_configuration.InspectReleaseDelay, 0.001f), 0, 1),
        InspectMotionPhase.BodyRelease => Mathf.Clamp(_inspectElapsed / 0.34f, 0, 1),
        InspectMotionPhase.HeadRelease => Mathf.Clamp(_inspectElapsed / 0.3f, 0, 1),
        InspectMotionPhase.Settling => Mathf.Clamp(_inspectElapsed / _configuration.SettleDuration, 0, 1),
        InspectMotionPhase.Watching => 1,
        _ => 0
    };

    private float RandomBreathingDuration() => _breathing.CycleMin == _breathing.CycleMax
        ? _breathing.CycleMin
        : _random.RandfRange(_breathing.CycleMin, _breathing.CycleMax);

    private static float Pulse(float progress, MotionEasing easing, float overshoot)
    {
        if (progress < 0.32f)
        {
            var attack = progress / 0.32f;
            return EvaluateEasing(attack, easing) * (1 + overshoot);
        }

        if (progress < 0.48f)
        {
            return 1 + overshoot * (1 - (progress - 0.32f) / 0.16f);
        }

        var release = (progress - 0.48f) / 0.52f;
        return 1 - EaseInOut(release);
    }

    internal static float EvaluateEasing(float value, MotionEasing easing) => easing switch
    {
        MotionEasing.EaseOut => EaseOut(value),
        MotionEasing.Overshoot => Overshoot(value),
        MotionEasing.DampedSpring => DampedSpring(value),
        _ => EaseInOut(value)
    };

    private static float EaseInOut(float value) => value * value * (3 - 2 * value);

    private static float EaseOut(float value) => 1 - Mathf.Pow(1 - value, 3);

    private static float Overshoot(float value)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1;
        var shifted = value - 1;
        return 1 + c3 * shifted * shifted * shifted + c1 * shifted * shifted;
    }

    private static float DampedSpring(float value)
    {
        if (value >= 1)
        {
            return 1;
        }

        return 1 - Mathf.Exp(-6.2f * value) * Mathf.Cos(10.5f * value);
    }
}
