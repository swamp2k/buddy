using DesktopBuddy.CharacterLab;
using DesktopBuddy.CharacterPackages;
using Godot;

namespace DesktopBuddy.Attention;

public enum BlinkStyle
{
    Normal,
    Slow,
    Double
}

public enum BlinkPhase
{
    Idle,
    Closing,
    Holding,
    Opening,
    BetweenBlinks
}

public enum PupilMotionProfile
{
    Idle,
    Look,
    Glance,
    Returning
}

/// <summary>
/// Semantic-role-driven procedural eyes and lightweight attention follow.
/// This is deliberately independent of Character Lab and the future behaviour system.
/// </summary>
public sealed partial class EyeAttentionSystem : Node
{
    public const string LeftEyeRole = "primary_eye_left";
    public const string RightEyeRole = "primary_eye_right";
    public const string LeftPupilRole = "pupil_left";
    public const string RightPupilRole = "pupil_right";
    public const string HeadRole = "head";

    private readonly RuntimeRig _rig;
    private readonly EyeAttentionConfiguration _configuration;
    private readonly RandomNumberGenerator _random = new();
    private readonly List<string> _diagnostics = new();
    private readonly bool _reportErrors;
    private readonly Node2D? _leftEye;
    private readonly Node2D? _rightEye;
    private readonly Node2D? _leftPupil;
    private readonly Node2D? _rightPupil;
    private readonly Node2D? _head;
    private readonly Vector2 _leftPupilLimit;
    private readonly Vector2 _rightPupilLimit;

    private bool _autonomousBlinking = true;
    private float _requestedLeftOpenness = 1f;
    private float _requestedRightOpenness = 1f;
    private float _blinkFactor = 1f;
    private float _blinkPhaseElapsed;
    private float _blinkTimeRemaining;
    private float _blinkCloseMultiplier = 1f;
    private float _blinkHoldMultiplier = 1f;
    private float _blinkOpenMultiplier = 1f;
    private int _blinkRepetitionsRemaining;

    private bool _manualDirectionActive;
    private Vector2 _manualDirection;
    private bool _attentionWasActive;
    private Vector2 _attentionGoal;
    private Vector2 _pupilGoal;
    private Vector2 _headGoal;
    private float _headDelayRemaining;
    private float _persistenceRemaining;
    private float _headReleaseRemaining;
    private float _glanceRemaining;
    private float _idlePauseRemaining;
    private Vector2 _idleGoal;

    public EyeAttentionSystem(RuntimeRig rig, bool reportErrors = true, ulong? randomSeed = null)
    {
        _rig = rig;
        _configuration = rig.Package.Manifest.EyeAttention;
        _reportErrors = reportErrors;
        Name = "EyeAttentionSystem";

        if (randomSeed is { } seed)
        {
            _random.Seed = seed;
        }
        else
        {
            _random.Randomize();
        }

        _leftEye = ResolveRole(LeftEyeRole);
        _rightEye = ResolveRole(RightEyeRole);
        _leftPupil = ResolveRole(LeftPupilRole);
        _rightPupil = ResolveRole(RightPupilRole);
        _head = ResolveRole(HeadRole);

        _leftPupilLimit = ResolvePupilLimit(_leftEye, LeftEyeRole);
        _rightPupilLimit = ResolvePupilLimit(_rightEye, RightEyeRole);
        EyesAvailable = _leftEye is not null && _rightEye is not null &&
            _leftPupil is not null && _rightPupil is not null &&
            _leftPupilLimit.X > 0 && _leftPupilLimit.Y > 0 &&
            _rightPupilLimit.X > 0 && _rightPupilLimit.Y > 0;
        HeadTrackingAvailable = _head is not null;

        ScheduleNextAutonomousBlink();
        _idlePauseRemaining = RandomRange(
            _configuration.IdleDrift.PauseMin,
            _configuration.IdleDrift.PauseMax);
        ApplyEyeOpenness();
        ApplyPupilTransforms();
        ApplyHeadTransform();
    }

    public IAttentionTarget? TargetProvider { get; set; }

    public IReadOnlyList<string> Diagnostics => _diagnostics;

    public bool EyesAvailable { get; }

    public bool HeadTrackingAvailable { get; }

    public EyeAttentionConfiguration Configuration => _configuration;

    public bool AutonomousBlinking
    {
        get => _autonomousBlinking;
        set => _autonomousBlinking = value;
    }

    public float LeftEyeOpenness => _requestedLeftOpenness * _blinkFactor;

    public float RightEyeOpenness => _requestedRightOpenness * _blinkFactor;

    public Vector2 CurrentPupilDirection { get; private set; }

    public Vector2 CurrentHeadDirection { get; private set; }

    public Vector2 DesiredAttentionDirection => _attentionGoal;

    public BlinkPhase BlinkPhase { get; private set; } = BlinkPhase.Idle;

    public PupilMotionProfile MotionProfile { get; private set; } = PupilMotionProfile.Idle;

    public float TimeUntilNextAutonomousBlink => _blinkTimeRemaining;

    public int CompletedBlinkClosures { get; private set; }

    public float TimeScale { get; set; } = 1f;

    public float TrackingSpeedMultiplier { get; set; } = 1f;

    public bool ManualAttentionActive => _manualDirectionActive;

    public bool HasActiveAttention => GetActiveDirection(out _);

    public Vector2 AttentionReferenceGlobalPosition
    {
        get
        {
            if (_leftEye is not null && _rightEye is not null)
            {
                return (_leftEye.GlobalPosition + _rightEye.GlobalPosition) * 0.5f;
            }

            return _head?.GlobalPosition ?? _rig.GlobalPosition;
        }
    }

    public Vector2? ActiveTargetGlobalPosition => TargetProvider is { IsActive: true } target
        ? target.GlobalPosition
        : null;

    public Vector2 LeftPupilOffset => _leftPupil is null
        ? Vector2.Zero
        : _rig.GetLayerTransform(_leftPupil.Name, RigTransformLayer.Attention).Position;

    public Vector2 RightPupilOffset => _rightPupil is null
        ? Vector2.Zero
        : _rig.GetLayerTransform(_rightPupil.Name, RigTransformLayer.Attention).Position;

    public Vector2 LeftPupilLimit => _leftPupilLimit;

    public Vector2 RightPupilLimit => _rightPupilLimit;

    public Vector2 HeadPositionOffset => _head is null
        ? Vector2.Zero
        : _rig.GetLayerTransform(_head.Name, RigTransformLayer.Attention).Position;

    public float HeadRotationOffset => _head is null
        ? 0
        : _rig.GetLayerTransform(_head.Name, RigTransformLayer.Attention).RotationDegrees;

    public override void _Process(double delta) => Advance((float)delta * Mathf.Clamp(TimeScale, 0.01f, 4f));

    public void SetEyeOpenness(float openness) => SetEyeOpenness(openness, openness);

    public void SetEyeOpenness(float left, float right)
    {
        _requestedLeftOpenness = Mathf.Clamp(left, 0, 1.2f);
        _requestedRightOpenness = Mathf.Clamp(right, 0, 1.2f);
        ApplyEyeOpenness();
    }

    public void TriggerBlink(BlinkStyle style)
    {
        _blinkCloseMultiplier = style == BlinkStyle.Slow ? 2.8f : 1f;
        _blinkHoldMultiplier = style == BlinkStyle.Slow ? 2.2f : 1f;
        _blinkOpenMultiplier = style == BlinkStyle.Slow ? 3.1f : 1f;
        _blinkRepetitionsRemaining = style == BlinkStyle.Double ? 2 : 1;
        BlinkPhase = BlinkPhase.Closing;
        _blinkPhaseElapsed = 0;
        _blinkFactor = 1;
        ApplyEyeOpenness();
    }

    public void SetManualAttentionDirection(Vector2 normalizedDirection)
    {
        _manualDirection = ClampDirection(normalizedDirection);
        _manualDirectionActive = true;
    }

    public void ClearManualAttentionDirection() => _manualDirectionActive = false;

    public void CenterEyes(bool immediate = true)
    {
        _manualDirectionActive = false;
        _attentionWasActive = false;
        _attentionGoal = Vector2.Zero;
        _pupilGoal = Vector2.Zero;
        _headGoal = Vector2.Zero;
        _idleGoal = Vector2.Zero;
        _persistenceRemaining = 0;
        _headReleaseRemaining = 0;

        if (immediate)
        {
            CurrentPupilDirection = Vector2.Zero;
            CurrentHeadDirection = Vector2.Zero;
            ApplyPupilTransforms();
            ApplyHeadTransform();
        }
    }

    /// <summary>Deterministic update entry point used by both Godot processing and smoke tests.</summary>
    public void Advance(float delta)
    {
        if (delta <= 0)
        {
            return;
        }

        AdvanceBlink(delta);
        AdvanceAttention(delta);
    }

    private void AdvanceBlink(float delta)
    {
        var remaining = delta;
        while (remaining > 0.00001f)
        {
            if (BlinkPhase == BlinkPhase.Idle)
            {
                _blinkFactor = 1;
                ApplyEyeOpenness();
                if (!AutonomousBlinking)
                {
                    return;
                }

                if (_blinkTimeRemaining > remaining)
                {
                    _blinkTimeRemaining -= remaining;
                    return;
                }

                remaining -= Mathf.Max(_blinkTimeRemaining, 0);
                TriggerBlink(BlinkStyle.Normal);
                continue;
            }

            var duration = CurrentBlinkPhaseDuration();
            var phaseRemaining = Mathf.Max(duration - _blinkPhaseElapsed, 0);
            var step = Mathf.Min(remaining, phaseRemaining);
            _blinkPhaseElapsed += step;
            remaining -= step;
            UpdateBlinkFactor(duration);

            if (_blinkPhaseElapsed + 0.00001f < duration)
            {
                return;
            }

            AdvanceBlinkPhase();
        }
    }

    private float CurrentBlinkPhaseDuration() => BlinkPhase switch
    {
        BlinkPhase.Closing => _configuration.Blink.CloseDuration * _blinkCloseMultiplier,
        BlinkPhase.Holding => _configuration.Blink.HoldDuration * _blinkHoldMultiplier,
        BlinkPhase.Opening => _configuration.Blink.OpenDuration * _blinkOpenMultiplier,
        BlinkPhase.BetweenBlinks => _configuration.Blink.DoubleBlinkGap,
        _ => 0
    };

    private void UpdateBlinkFactor(float duration)
    {
        var progress = duration <= 0 ? 1 : Mathf.Clamp(_blinkPhaseElapsed / duration, 0, 1);
        _blinkFactor = BlinkPhase switch
        {
            BlinkPhase.Closing => 1 - EaseOutCubic(progress),
            BlinkPhase.Holding => 0,
            BlinkPhase.Opening => SmoothStep(progress),
            BlinkPhase.BetweenBlinks => 1,
            _ => 1
        };
        ApplyEyeOpenness();
    }

    private void AdvanceBlinkPhase()
    {
        _blinkPhaseElapsed = 0;
        switch (BlinkPhase)
        {
            case BlinkPhase.Closing:
                BlinkPhase = BlinkPhase.Holding;
                _blinkFactor = 0;
                CompletedBlinkClosures++;
                break;
            case BlinkPhase.Holding:
                BlinkPhase = BlinkPhase.Opening;
                break;
            case BlinkPhase.Opening:
                _blinkFactor = 1;
                _blinkRepetitionsRemaining--;
                if (_blinkRepetitionsRemaining > 0)
                {
                    BlinkPhase = BlinkPhase.BetweenBlinks;
                }
                else
                {
                    BlinkPhase = BlinkPhase.Idle;
                    ScheduleNextAutonomousBlink();
                }
                break;
            case BlinkPhase.BetweenBlinks:
                BlinkPhase = BlinkPhase.Closing;
                break;
        }

        ApplyEyeOpenness();
    }

    private void AdvanceAttention(float delta)
    {
        var hasActiveDirection = GetActiveDirection(out var rawDirection);
        if (hasActiveDirection)
        {
            rawDirection = ClampDirection(rawDirection);
            var shift = rawDirection.DistanceTo(_attentionGoal);
            var significantShift = !_attentionWasActive || shift >= _configuration.EyeTracking.GlanceThreshold;
            if (significantShift)
            {
                _glanceRemaining = 0.18f;
                _headDelayRemaining = _configuration.HeadTracking.FollowDelay;
            }

            if (_attentionWasActive && shift < _configuration.HeadTracking.DeadZone)
            {
                var subtleWeight = Mathf.Clamp(shift / Mathf.Max(_configuration.HeadTracking.DeadZone, 0.0001f), 0, 1) * 0.2f;
                _attentionGoal = _attentionGoal.Lerp(rawDirection, subtleWeight);
            }
            else
            {
                _attentionGoal = rawDirection;
            }

            _pupilGoal = _attentionGoal;
            _persistenceRemaining = _configuration.Attention.PersistenceDuration;
            _headReleaseRemaining = _configuration.Attention.PersistenceDuration + _configuration.Attention.HeadReleaseDelay;

            _headDelayRemaining = Mathf.Max(0, _headDelayRemaining - delta);
            if (_headDelayRemaining <= 0)
            {
                _headGoal = CalculateRecruitedHeadDirection(_attentionGoal);
            }

            _attentionWasActive = true;
            MotionProfile = _glanceRemaining > 0 ? PupilMotionProfile.Glance : PupilMotionProfile.Look;
        }
        else
        {
            if (_attentionWasActive)
            {
                _persistenceRemaining = _configuration.Attention.PersistenceDuration;
                _headReleaseRemaining = _configuration.Attention.PersistenceDuration + _configuration.Attention.HeadReleaseDelay;
            }

            _attentionWasActive = false;
            _persistenceRemaining = Mathf.Max(0, _persistenceRemaining - delta);
            _headReleaseRemaining = Mathf.Max(0, _headReleaseRemaining - delta);
            if (_persistenceRemaining <= 0)
            {
                AdvanceIdleDrift(delta);
                _attentionGoal = _idleGoal;
                _pupilGoal = _idleGoal;
                MotionProfile = CurrentPupilDirection.Length() > _configuration.IdleDrift.Amplitude * 1.5f
                    ? PupilMotionProfile.Returning
                    : PupilMotionProfile.Idle;
            }

            if (_headReleaseRemaining <= 0)
            {
                _headGoal = Vector2.Zero;
            }
        }

        _glanceRemaining = Mathf.Max(0, _glanceRemaining - delta);
        var pupilSpeed = MotionProfile switch
        {
            PupilMotionProfile.Glance => _configuration.EyeTracking.GlanceSpeed,
            PupilMotionProfile.Returning => _configuration.Attention.ReturnSpeed,
            PupilMotionProfile.Idle => _configuration.IdleDrift.Speed,
            _ => _configuration.EyeTracking.LookSpeed
        };
        var trackingSpeed = Mathf.Clamp(TrackingSpeedMultiplier, 0.25f, 4f);
        CurrentPupilDirection = ExpApproach(CurrentPupilDirection, _pupilGoal, pupilSpeed * trackingSpeed, delta);
        CurrentPupilDirection = ClampDirection(CurrentPupilDirection);
        CurrentHeadDirection = ExpApproach(
            CurrentHeadDirection,
            _headGoal,
            _configuration.HeadTracking.FollowSpeed * trackingSpeed,
            delta);
        CurrentHeadDirection = ClampDirection(CurrentHeadDirection);

        ApplyPupilTransforms();
        ApplyHeadTransform();
    }

    private bool GetActiveDirection(out Vector2 direction)
    {
        if (_manualDirectionActive)
        {
            direction = _manualDirection;
            return true;
        }

        if (TargetProvider is { IsActive: true } target)
        {
            var delta = target.GlobalPosition - AttentionReferenceGlobalPosition;
            direction = new Vector2(
                delta.X / _configuration.Attention.NormalizationDistanceX,
                delta.Y / _configuration.Attention.NormalizationDistanceY);
            return true;
        }

        direction = Vector2.Zero;
        return false;
    }

    private Vector2 CalculateRecruitedHeadDirection(Vector2 direction)
    {
        var magnitude = Mathf.Clamp(direction.Length(), 0, 1);
        var threshold = _configuration.HeadTracking.RecruitmentThreshold;
        if (magnitude <= threshold)
        {
            return Vector2.Zero;
        }

        var recruitment = Mathf.Clamp((magnitude - threshold) / (1 - threshold), 0, 1);
        recruitment = SmoothStep(recruitment) * _configuration.HeadTracking.FollowStrength;
        return ClampDirection(direction * recruitment);
    }

    private void AdvanceIdleDrift(float delta)
    {
        _idlePauseRemaining -= delta;
        if (_idlePauseRemaining > 0)
        {
            return;
        }

        var amplitude = _configuration.IdleDrift.Amplitude;
        if (_random.Randf() < 0.42f)
        {
            _idleGoal = Vector2.Zero;
        }
        else
        {
            _idleGoal = new Vector2(
                _random.RandfRange(-amplitude, amplitude),
                _random.RandfRange(-amplitude * 0.7f, amplitude * 0.7f));
        }

        _idlePauseRemaining = RandomRange(
            _configuration.IdleDrift.PauseMin,
            _configuration.IdleDrift.PauseMax);
    }

    private Node2D? ResolveRole(string role)
    {
        if (!_rig.Package.Manifest.SemanticRoles.TryGetValue(role, out var nodeId))
        {
            ReportDiagnostic($"Eye attention semantic role '{role}' is missing from character '{_rig.Package.Manifest.Id}'.");
            return null;
        }

        if (!_rig.TryGetNode(nodeId, out var node))
        {
            ReportDiagnostic($"Eye attention semantic role '{role}' resolves to unavailable rig node '{nodeId}'.");
            return null;
        }

        return node;
    }

    private Vector2 ResolvePupilLimit(Node2D? eye, string role)
    {
        var texture = eye is null ? null : RuntimeRig.GetVisual(eye)?.Texture;
        if (texture is null)
        {
            ReportDiagnostic($"Eye attention role '{role}' needs a visual texture to calculate pupil bounds.");
            return Vector2.Zero;
        }

        var size = texture.GetSize();
        return new Vector2(
            size.X * _configuration.EyeTracking.PupilHorizontalLimit,
            size.Y * _configuration.EyeTracking.PupilVerticalLimit);
    }

    private void ReportDiagnostic(string message)
    {
        _diagnostics.Add(message);
        if (_reportErrors)
        {
            GD.PushError(message);
        }
    }

    private void ApplyEyeOpenness()
    {
        if (_leftEye is not null)
        {
            _rig.SetLayerTransform(
                _leftEye.Name,
                RigTransformLayer.EyeAnimation,
                new RigLayerTransform(Vector2.Zero, 0, new Vector2(1, LeftEyeOpenness)));
        }

        if (_rightEye is not null)
        {
            _rig.SetLayerTransform(
                _rightEye.Name,
                RigTransformLayer.EyeAnimation,
                new RigLayerTransform(Vector2.Zero, 0, new Vector2(1, RightEyeOpenness)));
        }
    }

    private void ApplyPupilTransforms()
    {
        if (!EyesAvailable)
        {
            return;
        }

        _rig.SetLayerTransform(
            _leftPupil!.Name,
            RigTransformLayer.Attention,
            new RigLayerTransform(new Vector2(
                CurrentPupilDirection.X * _leftPupilLimit.X,
                CurrentPupilDirection.Y * _leftPupilLimit.Y), 0, Vector2.One));
        _rig.SetLayerTransform(
            _rightPupil!.Name,
            RigTransformLayer.Attention,
            new RigLayerTransform(new Vector2(
                CurrentPupilDirection.X * _rightPupilLimit.X,
                CurrentPupilDirection.Y * _rightPupilLimit.Y), 0, Vector2.One));
    }

    private void ApplyHeadTransform()
    {
        if (_head is null)
        {
            return;
        }

        var settings = _configuration.HeadTracking;
        _rig.SetLayerTransform(
            _head.Name,
            RigTransformLayer.Attention,
            new RigLayerTransform(
                new Vector2(
                    CurrentHeadDirection.X * settings.HorizontalPositionLimit,
                    CurrentHeadDirection.Y * settings.VerticalPositionLimit),
                CurrentHeadDirection.X * settings.HorizontalRotationLimit,
                Vector2.One));
    }

    private void ScheduleNextAutonomousBlink() => _blinkTimeRemaining = RandomRange(
        _configuration.Blink.IntervalMin,
        _configuration.Blink.IntervalMax);

    private float RandomRange(float minimum, float maximum) => minimum == maximum
        ? minimum
        : _random.RandfRange(minimum, maximum);

    private static Vector2 ClampDirection(Vector2 direction) => new(
        Mathf.Clamp(direction.X, -1, 1),
        Mathf.Clamp(direction.Y, -1, 1));

    private static Vector2 ExpApproach(Vector2 current, Vector2 target, float speed, float delta) =>
        current.Lerp(target, 1 - Mathf.Exp(-speed * delta));

    private static float EaseOutCubic(float value) => 1 - Mathf.Pow(1 - value, 3);

    private static float SmoothStep(float value) => value * value * (3 - (2 * value));
}
