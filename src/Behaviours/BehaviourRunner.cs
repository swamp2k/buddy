using DesktopBuddy.Animation;
using DesktopBuddy.Attention;
using DesktopBuddy.CharacterPackages;
using DesktopBuddy.Expressions;
using Godot;

namespace DesktopBuddy.Behaviours;

public enum BehaviourPhase
{
    Inactive,
    Enter,
    Active,
    Recover,
    Complete
}

public enum BehaviourPriority
{
    Ambient,
    Normal,
    Reaction
}

public enum BehaviourInterruptibility
{
    FullyInterruptible,
    SoftInterruptible,
    BrieflyProtected
}

public sealed record BehaviourDebugSnapshot(
    string? Behaviour,
    BehaviourPhase Phase,
    BehaviourPriority Priority,
    BehaviourInterruptibility Interruptibility,
    float Elapsed,
    bool TargetRequired,
    float DurationScale,
    float Intensity,
    IReadOnlyList<string> Contributions);

/// <summary>
/// Executes small package-defined semantic sequences by coordinating existing
/// attention, motion, secondary-motion, and expression systems.
/// </summary>
public sealed partial class BehaviourRunner : Node
{
    private readonly BehaviourLibrary _library;
    private readonly EyeAttentionSystem _eyes;
    private readonly CoreMotionSystem _motion;
    private readonly ArmMotionSystem _arms;
    private readonly SecondaryMotionSystem _secondary;
    private readonly ExpressionManager _expressions;
    private readonly Func<string, Vector2?> _semanticPosition;
    private readonly InternalAttentionTarget _internalTarget;
    private readonly RandomNumberGenerator _random = new();
    private readonly Dictionary<string, float> _expressionTargetsBefore = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _chanceGroups = new(StringComparer.Ordinal);
    private readonly List<string> _contributions = new();
    private BehaviourDefinition? _definition;
    private string? _currentId;
    private string? _queuedId;
    private int _stepIndex = -1;
    private float _stepElapsed;
    private float _stepDuration;
    private float _elapsed;
    private float _durationScale = 1;
    private float _intensity = 1;
    private bool _cancelPending;
    private int _variationDirection = 1;
    private IAttentionTarget? _externalTargetProvider;
    private IAttentionTarget? _eyesTargetBeforeInternal;
    private IAttentionTarget? _motionTargetBeforeInternal;
    private Vector2 _internalTargetOrigin;

    public BehaviourRunner(
        BehaviourLibrary library,
        EyeAttentionSystem eyes,
        CoreMotionSystem motion,
        ArmMotionSystem arms,
        SecondaryMotionSystem secondary,
        ExpressionManager expressions,
        Func<string, Vector2?>? semanticPosition = null,
        ulong? randomSeed = null)
    {
        _library = library;
        _eyes = eyes;
        _motion = motion;
        _arms = arms;
        _secondary = secondary;
        _expressions = expressions;
        _semanticPosition = semanticPosition ?? (_ => null);
        _internalTarget = new InternalAttentionTarget(_semanticPosition);
        Name = "BehaviourRunner";
        if (randomSeed is { } seed)
        {
            _random.Seed = seed;
        }
        else
        {
            _random.Randomize();
        }
    }

    public event Action<BehaviourDebugSnapshot>? StateChanged;

    public event Action<string>? BehaviourCompleted;

    public IAttentionTarget? TargetProvider
    {
        get => _internalTarget.IsActive ? _internalTarget : _externalTargetProvider;
        set
        {
            _externalTargetProvider = value;
            if (!_internalTarget.IsActive)
            {
                _eyes.TargetProvider = value;
                _motion.TargetProvider = value;
            }
        }
    }

    public IAttentionTarget? ActiveTarget => TargetProvider;

    public bool HasInternalTarget => _internalTarget.IsActive;

    public AttentionTargetSource? InternalTargetSource =>
        _internalTarget.IsActive ? _internalTarget.Source : null;

    public Vector2 InternalTargetVelocity => _internalTarget.Velocity;

    public string? InternalTargetAttachedRole => _internalTarget.AttachedRole;

    public BehaviourLibrary Definitions => _library;

    public string? CurrentBehaviour => _currentId;

    public BehaviourPhase CurrentPhase { get; private set; } = BehaviourPhase.Inactive;

    public BehaviourPriority CurrentPriority { get; private set; } = BehaviourPriority.Ambient;

    public BehaviourInterruptibility CurrentInterruptibility { get; private set; } = BehaviourInterruptibility.FullyInterruptible;

    public float ElapsedTime => _elapsed;

    public bool TargetRequired => _definition?.TargetRequired ?? false;

    public bool DeterministicMode { get; set; }

    public float TimeScale { get; set; } = 1f;

    public string? LastError { get; private set; }

    public bool IsRunning => _definition is not null;

    public void SetRandomSeed(ulong seed) => _random.Seed = seed;

    public BehaviourDebugSnapshot DebugSnapshot => new(
        _currentId,
        CurrentPhase,
        CurrentPriority,
        CurrentInterruptibility,
        _elapsed,
        TargetRequired,
        _durationScale,
        _intensity,
        _contributions.ToArray());

    public override void _Process(double delta) => Advance((float)delta * Mathf.Clamp(TimeScale, 0.01f, 4f));

    public bool RunBehaviour(string id)
    {
        LastError = null;
        if (!_library.Behaviours.TryGetValue(id, out var requested))
        {
            LastError = $"Unknown behaviour '{id}'.";
            return false;
        }

        if (requested.TargetRequired && TargetProvider is not { IsActive: true })
        {
            LastError = $"Behaviour '{id}' requires an active attention target.";
            return false;
        }

        if (_definition is not null)
        {
            var requestedPriority = ParsePriority(requested.Priority);
            if (requestedPriority < CurrentPriority)
            {
                LastError = $"Behaviour '{id}' cannot interrupt higher-priority behaviour '{_currentId}'.";
                return false;
            }

            if (!CanInterruptNow())
            {
                LastError = $"Behaviour '{_currentId}' is briefly protected.";
                return false;
            }

            CleanupTemporaryState(immediateExpressions: false, resetMotion: false);
        }

        StartBehaviour(id, requested);
        return true;
    }

    public bool QueueBehaviour(string id)
    {
        if (!_library.Behaviours.ContainsKey(id))
        {
            LastError = $"Unknown behaviour '{id}'.";
            return false;
        }

        _queuedId = id;
        return true;
    }

    public bool Cancel()
    {
        LastError = null;
        if (_definition is null || CurrentPhase is BehaviourPhase.Recover or BehaviourPhase.Complete)
        {
            LastError = "No active behaviour can be cancelled.";
            return false;
        }

        if (!CanInterruptNow())
        {
            _cancelPending = true;
            LastError = $"Behaviour '{_currentId}' will recover after its brief protected phase.";
            return false;
        }

        BeginRecovery();
        return true;
    }

    public void Reset()
    {
        _queuedId = null;
        if (_definition is not null)
        {
            CleanupTemporaryState(immediateExpressions: true, resetMotion: true);
        }

        _definition = null;
        _currentId = null;
        _stepIndex = -1;
        _stepElapsed = 0;
        _stepDuration = 0;
        _elapsed = 0;
        _cancelPending = false;
        _contributions.Clear();
        CurrentPhase = BehaviourPhase.Inactive;
        CurrentPriority = BehaviourPriority.Ambient;
        CurrentInterruptibility = BehaviourInterruptibility.FullyInterruptible;
        PublishState();
    }

    /// <summary>Deterministic entry point shared by Godot processing and smoke tests.</summary>
    public void Advance(float delta)
    {
        if (delta <= 0 || _definition is null)
        {
            return;
        }

        _internalTarget.Advance(delta);
        if (_definition.TargetRequired &&
            CurrentPhase is (BehaviourPhase.Enter or BehaviourPhase.Active) &&
            TargetProvider is not { IsActive: true })
        {
            BeginRecovery();
        }

        _elapsed += delta;
        _stepElapsed += delta;

        if (_cancelPending && CanInterruptNow())
        {
            _cancelPending = false;
            BeginRecovery();
        }

        while (_definition is not null && _stepElapsed + 0.00001f >= _stepDuration)
        {
            var overflow = _stepElapsed - _stepDuration;
            if (!AdvanceStep())
            {
                return;
            }

            _stepElapsed = Mathf.Max(0, overflow);
            if (_stepDuration > 0 && _stepElapsed < _stepDuration)
            {
                break;
            }
        }

        PublishState();
    }

    private void StartBehaviour(string id, BehaviourDefinition definition)
    {
        _definition = definition;
        _currentId = id;
        CurrentPriority = ParsePriority(definition.Priority);
        CurrentInterruptibility = ParseInterruptibility(definition.Interruptibility);
        _elapsed = 0;
        _stepElapsed = 0;
        _stepIndex = -1;
        _cancelPending = false;
        _contributions.Clear();
        _chanceGroups.Clear();
        _expressionTargetsBefore.Clear();
        foreach (var expressionId in _expressions.Definitions.Expressions.Keys)
        {
            _expressionTargetsBefore[expressionId] = _expressions.GetTargetWeight(expressionId);
        }

        _durationScale = Sample(definition.DurationScaleMin, definition.DurationScaleMax);
        _intensity = Sample(definition.IntensityMin, definition.IntensityMax);
        _variationDirection = DeterministicMode ? 1 : (_random.Randf() < 0.5f ? -1 : 1);
        AdvanceStep();
        PublishState();
    }

    private bool AdvanceStep()
    {
        if (_definition is null)
        {
            return false;
        }

        _stepIndex++;
        if (_stepIndex >= _definition.Steps.Count)
        {
            CompleteBehaviour();
            return false;
        }

        EnterStep(_definition.Steps[_stepIndex]);
        return true;
    }

    private void EnterStep(BehaviourStepDefinition step)
    {
        CurrentPhase = ParsePhase(step.Phase);
        _stepElapsed = 0;
        _stepDuration = Sample(step.DurationMin, step.DurationMax) * _durationScale;
        _contributions.Clear();
        foreach (var action in step.Actions)
        {
            if (ShouldRun(action))
            {
                Execute(action);
            }
        }
    }

    private void BeginRecovery()
    {
        if (_definition is null || CurrentPhase == BehaviourPhase.Recover)
        {
            return;
        }

        var recoverIndex = _definition.Steps.FindIndex(step => step.Phase == "recover");
        if (recoverIndex < 0)
        {
            CompleteBehaviour();
            return;
        }

        _stepIndex = recoverIndex;
        EnterStep(_definition.Steps[_stepIndex]);
        PublishState();
    }

    private void CompleteBehaviour()
    {
        var queued = _queuedId;
        var completedId = _currentId;
        _queuedId = null;
        CleanupTemporaryState(immediateExpressions: true, resetMotion: true);
        _definition = null;
        CurrentPhase = BehaviourPhase.Complete;
        _contributions.Clear();
        PublishState();

        if (completedId is not null)
        {
            BehaviourCompleted?.Invoke(completedId);
        }

        if (queued is not null && _library.Behaviours.TryGetValue(queued, out var definition) &&
            (!definition.TargetRequired || TargetProvider is { IsActive: true }))
        {
            StartBehaviour(queued, definition);
        }
    }

    private void CleanupTemporaryState(bool immediateExpressions, bool resetMotion)
    {
        foreach (var (id, weight) in _expressionTargetsBefore)
        {
            if (immediateExpressions)
            {
                _expressions.SetExpressionImmediate(id, weight);
            }
            else
            {
                _expressions.SetExpression(id, weight);
            }
        }

        _eyes.ClearManualAttentionDirection();
        _eyes.TrackingSpeedMultiplier = 1;
        ReleaseInternalTarget();
        _secondary.AntennaReset();
        if (resetMotion)
        {
            _motion.ResetMotion();
            _arms.ResetMotion();
        }
        else
        {
            _motion.Settle();
            _arms.ArmReset();
        }
    }

    private void Execute(BehaviourActionDefinition action)
    {
        switch (action.Type)
        {
            case "expression":
                _expressions.SetExpression(action.Id, action.Value);
                _contributions.Add($"Expression: {action.Id} {action.Value:0.00}");
                break;
            case "motion":
                ExecuteMotion(action);
                break;
            case "arm":
                ExecuteArm(action);
                break;
            case "blink":
                _eyes.TriggerBlink(action.Id switch
                {
                    "slow" => BlinkStyle.Slow,
                    "double" => BlinkStyle.Double,
                    _ => BlinkStyle.Normal
                });
                _contributions.Add($"Blink: {action.Id}");
                break;
            case "attention":
                ExecuteAttention(action);
                break;
            case "secondary":
                ExecuteSecondary(action);
                break;
            case "internal_target":
                ExecuteInternalTarget(action);
                break;
        }
    }

    private void ExecuteArm(BehaviourActionDefinition action)
    {
        var direction = action.TargetRelative
            ? TargetDirection().X
            : action.Direction * (action.VaryDirection ? _variationDirection : 1);
        if (Mathf.IsZeroApprox(direction))
        {
            direction = 1;
        }

        var intensity = Mathf.Clamp(action.Intensity * _intensity, 0, 1);
        var duration = Mathf.Max(0.01f, action.Duration * _durationScale);
        MotionEasing? easing = action.Easing is null ? null : ArmMotionSystem.ParseEasing(action.Easing);
        _arms.Play(action.Id, action.Role, intensity, duration, easing, action.Overshoot, direction);
        _contributions.Add(
            $"Arm: {action.Id} {action.Role} intensity={intensity:0.00} duration={duration:0.00}s");
    }

    private void ExecuteInternalTarget(BehaviourActionDefinition action)
    {
        switch (action.Id)
        {
            case "create":
            {
                var source = ParseTargetSource(action.Source);
                var direction = action.VaryDirection ? _variationDirection : 1;
                var position = NormalizedTargetPosition(action.X * direction, action.Y);
                BeginInternalTarget(source, position);
                _contributions.Add($"Internal target: create {source} at {position.X:0},{position.Y:0}");
                break;
            }
            case "move":
            {
                var direction = action.VaryDirection ? _variationDirection : 1;
                var position = NormalizedTargetPosition(action.X * direction, action.Y);
                var duration = Mathf.Max(0.01f, action.Duration * _durationScale / Mathf.Clamp(action.Speed, 0.25f, 4));
                _internalTarget.MoveTo(position, duration, action.Easing);
                _contributions.Add(
                    $"Internal target: waypoint {position.X:0},{position.Y:0} duration={duration:0.00}s");
                break;
            }
            case "attach":
            {
                var role = ResolveInternalTargetRole(action.Role);
                SaveTargetProviders();
                if (_internalTarget.Attach(role, new Vector2(action.X, action.Y)))
                {
                    RouteInternalTarget();
                    _contributions.Add($"Internal target: attach {role}");
                }
                break;
            }
            case "release":
                ReleaseInternalTarget();
                _contributions.Add("Internal target: release");
                break;
        }
    }

    private void BeginInternalTarget(AttentionTargetSource source, Vector2 position)
    {
        SaveTargetProviders();
        _internalTargetOrigin = _eyes.AttentionReferenceGlobalPosition;
        _internalTarget.Create(source, position);
        RouteInternalTarget();
    }

    private void SaveTargetProviders()
    {
        if (_internalTarget.IsActive)
        {
            return;
        }

        _eyesTargetBeforeInternal = _eyes.TargetProvider;
        _motionTargetBeforeInternal = _motion.TargetProvider;
    }

    private void RouteInternalTarget()
    {
        _eyes.TargetProvider = _internalTarget;
        _motion.TargetProvider = _internalTarget;
    }

    private void ReleaseInternalTarget()
    {
        if (!_internalTarget.IsActive)
        {
            return;
        }

        _internalTarget.Release();
        _eyes.TargetProvider = _eyesTargetBeforeInternal ?? _externalTargetProvider;
        _motion.TargetProvider = _motionTargetBeforeInternal ?? _externalTargetProvider;
        _eyesTargetBeforeInternal = null;
        _motionTargetBeforeInternal = null;
    }

    private Vector2 NormalizedTargetPosition(float x, float y)
    {
        var settings = _eyes.Configuration.Attention;
        var origin = _internalTarget.IsActive ? _internalTargetOrigin : _eyes.AttentionReferenceGlobalPosition;
        return origin + new Vector2(
            x * settings.NormalizationDistanceX,
            y * settings.NormalizationDistanceY);
    }

    private string ResolveInternalTargetRole(string role)
    {
        if (role == "target_side")
        {
            return _variationDirection >= 0 ? ArmMotionSystem.RightRole : ArmMotionSystem.LeftRole;
        }

        if (role == "secondary_expression_side")
        {
            return _variationDirection >= 0 ? "secondary_expression_right" : "secondary_expression_left";
        }

        return role;
    }

    private void ExecuteMotion(BehaviourActionDefinition action)
    {
        var direction = action.Direction * (action.VaryDirection ? _variationDirection : 1);
        var intensity = Mathf.Clamp(action.Intensity * _intensity, 0, 1);
        var duration = Mathf.Max(0.01f, action.Duration * _durationScale);
        _ = action.Id switch
        {
            "inspect" => _motion.RunInspectSequence(),
            "head_tilt" => _motion.PlayHeadTilt(direction, intensity, duration),
            "head_turn" => _motion.PlayHeadTurn(direction, intensity, duration),
            "head_bob" => _motion.PlayHeadBob(direction, intensity, duration),
            "lean" => _motion.PlayLean(direction, intensity, duration),
            "squash" => _motion.PlaySquash(intensity, duration),
            "stretch" => _motion.PlayStretch(intensity, duration),
            "bounce" => _motion.PlayBounce(intensity, duration),
            "recoil" => _motion.PlayRecoil(direction, intensity, duration),
            "settle" => _motion.Settle(duration),
            _ => false
        };
        _contributions.Add($"Motion: {action.Id} dir={direction:+0.0;-0.0;0.0} intensity={intensity:0.00}");
    }

    private void ExecuteAttention(BehaviourActionDefinition action)
    {
        _eyes.TrackingSpeedMultiplier = Mathf.Clamp(action.Speed, 0.25f, 4f);
        switch (action.Id)
        {
            case "target":
            case "release":
                _eyes.ClearManualAttentionDirection();
                break;
            case "away":
                var targetDirection = TargetDirection();
                _eyes.SetManualAttentionDirection(new Vector2(-targetDirection.X, targetDirection.Y * 0.25f));
                break;
            case "explore":
                _eyes.SetManualAttentionDirection(TargetDirection() + new Vector2(action.X, action.Y));
                break;
            case "direction":
                _eyes.SetManualAttentionDirection(new Vector2(
                    action.X * (action.VaryDirection ? _variationDirection : 1),
                    action.Y));
                break;
        }

        _contributions.Add($"Attention: {action.Id} speed={_eyes.TrackingSpeedMultiplier:0.00}");
    }

    private Vector2 TargetDirection()
    {
        if (TargetProvider is not { IsActive: true } target)
        {
            return Vector2.Zero;
        }

        var delta = target.GlobalPosition - _eyes.AttentionReferenceGlobalPosition;
        var settings = _eyes.Configuration.Attention;
        return new Vector2(delta.X / settings.NormalizationDistanceX, delta.Y / settings.NormalizationDistanceY);
    }

    private void ExecuteSecondary(BehaviourActionDefinition action)
    {
        switch (action.Id)
        {
            case "perk": _secondary.AntennaPerk(); break;
            case "droop": _secondary.AntennaDroop(); break;
            case "forward": _secondary.AntennaForward(); break;
            case "asymmetry_left": _secondary.AntennaAsymmetry(true); break;
            case "asymmetry_right": _secondary.AntennaAsymmetry(false); break;
            case "bounce": _secondary.AntennaBounce(); break;
            case "direct": _secondary.SetDirectPose(action.Role, action.Value); break;
            case "reset": _secondary.AntennaReset(); break;
        }

        _contributions.Add(action.Id == "direct"
            ? $"Secondary: {action.Role} {action.Value:0.00}"
            : $"Secondary: {action.Id}");
    }

    private bool CanInterruptNow() => CurrentInterruptibility != BehaviourInterruptibility.BrieflyProtected ||
        _definition is null || _elapsed >= _definition.ProtectedDuration;

    private bool ShouldRun(BehaviourActionDefinition action)
    {
        if (action.Chance >= 1)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(action.ChanceGroup))
        {
            return DeterministicMode ? action.Chance >= 0.5f : _random.Randf() <= action.Chance;
        }

        if (_chanceGroups.TryGetValue(action.ChanceGroup, out var selected))
        {
            return selected;
        }

        selected = DeterministicMode ? action.Chance >= 0.5f : _random.Randf() <= action.Chance;
        _chanceGroups[action.ChanceGroup] = selected;
        return selected;
    }

    private float Sample(float minimum, float maximum) => minimum == maximum
        ? minimum
        : DeterministicMode ? (minimum + maximum) * 0.5f : _random.RandfRange(minimum, maximum);

    private void PublishState() => StateChanged?.Invoke(DebugSnapshot);

    private static BehaviourPhase ParsePhase(string value) => value switch
    {
        "enter" => BehaviourPhase.Enter,
        "recover" => BehaviourPhase.Recover,
        _ => BehaviourPhase.Active
    };

    private static BehaviourPriority ParsePriority(string value) => value switch
    {
        "reaction" => BehaviourPriority.Reaction,
        "normal" => BehaviourPriority.Normal,
        _ => BehaviourPriority.Ambient
    };

    private static BehaviourInterruptibility ParseInterruptibility(string value) => value switch
    {
        "protected" => BehaviourInterruptibility.BrieflyProtected,
        "soft" => BehaviourInterruptibility.SoftInterruptible,
        _ => BehaviourInterruptibility.FullyInterruptible
    };

    private static AttentionTargetSource ParseTargetSource(string value) => value switch
    {
        "self" => AttentionTargetSource.Self,
        "offscreen" => AttentionTargetSource.Offscreen,
        "environment" => AttentionTargetSource.Environment,
        _ => AttentionTargetSource.Imaginary
    };
}
