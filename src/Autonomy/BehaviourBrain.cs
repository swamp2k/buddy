using DesktopBuddy.Behaviours;
using DesktopBuddy.Expressions;
using Godot;

namespace DesktopBuddy.Autonomy;

/// <summary>
/// Chooses what the character wants to do. All visual choreography remains in
/// BehaviourRunner and package-defined behaviour sequences.
/// </summary>
public sealed partial class BehaviourBrain : Node
{
    private sealed class MutableState
    {
        public float Energy;
        public float Curiosity;
        public float Contentment;
        public float Excitement;
        public float Sleepiness;
        public float Focus;
        public float Playfulness;
        public float SocialInterest;
        public float Stimulation;
        public float Engagement;
        public float Restlessness;
        public float PlaySatisfaction;
        public float ExplorationSatisfaction;
        public float RestSatisfaction;

        public AutonomousStateSnapshot Snapshot => new(
            Energy, Curiosity, Contentment, Excitement, Sleepiness, Focus,
            Playfulness, SocialInterest, Stimulation, Engagement, Restlessness,
            PlaySatisfaction, ExplorationSatisfaction, RestSatisfaction);
    }

    private readonly AutonomyConfiguration _configuration;
    private readonly PersonalityConfiguration _personality;
    private readonly BehaviourRunner? _runner;
    private readonly ExpressionManager? _expressions;
    private readonly SimulatedEnvironmentSource _environment;
    private readonly MutableState _state = new();
    private readonly List<BehaviourHistoryEntry> _history = new();
    private readonly List<CandidateUtilitySnapshot> _candidates = new();
    private readonly List<string> _decisionLog = new();
    private readonly Dictionary<string, double> _cooldownUntil = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _behaviourCounts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _familyCounts = new(StringComparer.Ordinal);
    private SeededRandom _random;
    private double _elapsed;
    private double _decisionTimer;
    private double _ambientExpressionTimer;
    private double _logicActivityRemaining;
    private double _metricsStartedAt;
    private double _lastNoticeableEnd;
    private double _quietIntervalTotal;
    private double _longestQuietInterval;
    private double _lastSelfEntertainmentSelection = -1;
    private int _quietIntervalCount;
    private int _consecutiveBehaviourRepeats;
    private int _repeatedFamilySelections;
    private int _evaluationCount;
    private int _idleDecisionCount;
    private string? _logicActivity;
    private string? _activeAutonomousId;
    private string _selectedBehaviour = "continue_idle";
    private float _targetNovelty;
    private float _targetMovement;
    private float _suddenEvent;
    private float _positiveEvent;

    public BehaviourBrain(
        AutonomyConfiguration configuration,
        PersonalityConfiguration personality,
        SimulatedEnvironmentSource environment,
        BehaviourRunner? runner = null,
        ExpressionManager? expressions = null,
        ulong seed = 18427)
    {
        _configuration = configuration;
        _personality = personality;
        _environment = environment;
        _runner = runner;
        _expressions = expressions;
        _random = new SeededRandom(seed);
        Name = "BehaviourBrain";
        Context = BehaviourContextMode.Ambient;
        Density = ParseDensity(personality.ActivityDensity);
        environment.EnvironmentEvent += HandleEnvironmentEvent;
        if (runner is not null)
        {
            runner.BehaviourCompleted += HandleBehaviourCompleted;
        }

        Reset(seed);
    }

    public event Action<BrainDebugSnapshot>? StateChanged;

    public bool Enabled { get; set; } = true;

    public BehaviourContextMode Context { get; set; }

    public ActivityDensity Density { get; set; }

    public ulong Seed { get; private set; }

    public IReadOnlyList<BehaviourHistoryEntry> History => _history;

    public BrainDebugSnapshot DebugSnapshot => new(
        Enabled,
        CurrentActivity,
        Context,
        Density,
        CurrentTargetDescription,
        _state.Snapshot,
        _candidates.ToArray(),
        SelfEntertainmentFamilyUtility,
        TimeSinceLastSelfEntertainment,
        _selectedBehaviour,
        _decisionLog.ToArray(),
        Metrics);

    public AutonomyMetricsSnapshot Metrics => new(
        _evaluationCount,
        _idleDecisionCount,
        _behaviourCounts.Values.Sum(),
        new Dictionary<string, int>(_behaviourCounts, StringComparer.Ordinal),
        new Dictionary<string, int>(_familyCounts, StringComparer.Ordinal),
        _quietIntervalCount == 0 ? 0 : _quietIntervalTotal / _quietIntervalCount,
        _longestQuietInterval,
        _consecutiveBehaviourRepeats,
        _repeatedFamilySelections,
        _elapsed - _metricsStartedAt);

    public string CurrentActivity => _runner is { IsRunning: true }
        ? _runner.CurrentBehaviour ?? "behaviour"
        : _logicActivity ?? "continue idle";

    public float SelfEntertainmentFamilyUtility => _candidates
        .Where(candidate => candidate.Family == "self_entertainment" && candidate.Available)
        .Select(candidate => candidate.Utility)
        .DefaultIfEmpty(-1000)
        .Max();

    public double TimeSinceLastSelfEntertainment
        => _lastSelfEntertainmentSelection < 0
            ? -1
            : Math.Max(0, _elapsed - _lastSelfEntertainmentSelection);

    private string CurrentTargetDescription
    {
        get
        {
            if (_runner?.ActiveTarget is { IsActive: true } target)
            {
                return $"{target.Source.ToString().ToLowerInvariant()} target at " +
                    $"{target.GlobalPosition.X:0}, {target.GlobalPosition.Y:0}";
            }

            return "none";
        }
    }

    public override void _Process(double delta) => Advance((float)delta);

    public void Reset(ulong seed)
    {
        Seed = seed;
        _random.Reset(seed);
        _environment.Reset(seed);
        _runner?.SetRandomSeed(seed ^ 0xe7037ed1a0b428dbUL);
        _runner?.Reset();
        _history.Clear();
        _candidates.Clear();
        _decisionLog.Clear();
        _cooldownUntil.Clear();
        _elapsed = 0;
        _decisionTimer = _random.Range(4, 10);
        _ambientExpressionTimer = 0;
        _logicActivityRemaining = 0;
        _logicActivity = null;
        _activeAutonomousId = null;
        _selectedBehaviour = "continue_idle";
        _targetNovelty = 0;
        _targetMovement = 0;
        _suddenEvent = 0;
        _positiveEvent = 0;
        _lastSelfEntertainmentSelection = -1;
        LoadInitialState();
        ResetMetrics();
        PublishState();
    }

    public void ResetMetrics()
    {
        _behaviourCounts.Clear();
        _familyCounts.Clear();
        _metricsStartedAt = _elapsed;
        _lastNoticeableEnd = _elapsed;
        _quietIntervalTotal = 0;
        _longestQuietInterval = 0;
        _quietIntervalCount = 0;
        _consecutiveBehaviourRepeats = 0;
        _repeatedFamilySelections = 0;
        _evaluationCount = 0;
        _idleDecisionCount = 0;
    }

    /// <summary>Deterministic entry point for runtime processing and accelerated logic tests.</summary>
    public void Advance(float delta)
    {
        if (delta <= 0 || !float.IsFinite(delta))
        {
            return;
        }

        _elapsed += delta;
        UpdateLogicActivity(delta);
        EvolveState(delta);
        DecayEventInfluences(delta);
        UpdateAmbientExpressions(delta);

        if (!Enabled)
        {
            PublishState();
            return;
        }

        _decisionTimer -= delta;
        if (_decisionTimer <= 0)
        {
            EvaluateAndChoose();
            ScheduleNextDecision();
        }

        PublishState();
    }

    public void EvaluateNow() => EvaluateAndChoose();

    public bool StateIsFiniteAndBounded()
    {
        var values = new[]
        {
            _state.Energy, _state.Curiosity, _state.Contentment, _state.Excitement,
            _state.Sleepiness, _state.Focus, _state.Playfulness, _state.SocialInterest,
            _state.Stimulation, _state.Engagement, _state.Restlessness,
            _state.PlaySatisfaction, _state.ExplorationSatisfaction, _state.RestSatisfaction
        };
        return values.All(value => float.IsFinite(value) && value is >= 0 and <= 1) &&
            _candidates.All(candidate => float.IsFinite(candidate.Utility));
    }

    private void EvaluateAndChoose()
    {
        _evaluationCount++;
        _candidates.Clear();
        var density = GetDensity();
        var context = GetContext();
        var threshold = density.Threshold + context.ThresholdModifier;
        string? bestId = null;
        var bestUtility = float.NegativeInfinity;

        foreach (var (id, candidate) in _configuration.Candidates)
        {
            var scored = ScoreCandidate(id, candidate, density, context);
            _candidates.Add(scored);
            if (scored.Available && scored.Utility > bestUtility)
            {
                bestId = id;
                bestUtility = scored.Utility;
            }
        }

        var engaged = IsEngaged();
        var chooseVisible = bestId is not null && bestUtility >= threshold;
        if (chooseVisible && engaged)
        {
            var candidate = _configuration.Candidates[bestId!];
            var attentionSteal = candidate.Family == "reaction" ||
                candidate.Family == "attention" && _targetNovelty > 0.9f && bestUtility >= threshold + 0.8f;
            chooseVisible = attentionSteal;
        }

        if (chooseVisible && !TryStart(bestId!, _configuration.Candidates[bestId!]))
        {
            chooseVisible = false;
            bestId = null;
        }

        _selectedBehaviour = chooseVisible ? bestId! : "continue_idle";
        for (var index = 0; index < _candidates.Count; index++)
        {
            var candidate = _candidates[index];
            _candidates[index] = candidate with { Selected = candidate.Id == _selectedBehaviour };
        }

        if (_selectedBehaviour == "continue_idle")
        {
            _idleDecisionCount++;
        }

        WriteDecisionLog(threshold, chooseVisible ? bestId : null);
    }

    private CandidateUtilitySnapshot ScoreCandidate(
        string id,
        AutonomousCandidateConfiguration candidate,
        DensityConfiguration density,
        ContextConfiguration context)
    {
        var reasons = new List<string>();
        var cooldownRemaining = (float)Math.Max(0, _cooldownUntil.GetValueOrDefault(id) - _elapsed);
        var available = cooldownRemaining <= 0 &&
            (!candidate.RequiresTarget || _environment.IsActive) &&
            (!candidate.RequiresSuddenEvent || _suddenEvent > 0.05f);
        if (!available)
        {
            if (cooldownRemaining > 0)
            {
                reasons.Add($"- cooldown {cooldownRemaining:0.0}s");
            }
            if (candidate.RequiresTarget && !_environment.IsActive)
            {
                reasons.Add("- no simulated target");
            }
            if (candidate.RequiresSuddenEvent && _suddenEvent <= 0.05f)
            {
                reasons.Add("- no sudden event");
            }
            return new CandidateUtilitySnapshot(
                id, candidate.DisplayName, candidate.Family, -1000, false, false, cooldownRemaining, reasons);
        }

        var utility = candidate.BaseDesire + density.DesireModifier;
        reasons.Add($"+ base desire {candidate.BaseDesire:0.00}");
        foreach (var (stateId, influence) in candidate.StateInfluences)
        {
            var contribution = GetState(stateId) * influence;
            utility += contribution;
            if (Mathf.Abs(contribution) >= 0.08f)
            {
                reasons.Add($"{(contribution >= 0 ? '+' : '-')} {stateId} {Mathf.Abs(contribution):0.00}");
            }
        }

        var personalityBias = PersonalityBias(candidate.Family);
        utility *= personalityBias;
        if (!Mathf.IsEqualApprox(personalityBias, 1))
        {
            reasons.Add($"+ personality x{personalityBias:0.00}");
        }

        var contextContribution = context.FamilyModifiers.GetValueOrDefault(candidate.Family) +
            context.BehaviourModifiers.GetValueOrDefault(id);
        utility += contextContribution;
        if (Mathf.Abs(contextContribution) >= 0.01f)
        {
            reasons.Add($"{(contextContribution >= 0 ? '+' : '-')} context {Mathf.Abs(contextContribution):0.00}");
        }

        var eventContribution = _targetNovelty * candidate.TargetNoveltyInfluence +
            _targetMovement * candidate.TargetMovementInfluence +
            _suddenEvent * candidate.SuddenEventInfluence * _personality.ReactionStrength +
            _positiveEvent * candidate.PositiveEventInfluence;
        utility += eventContribution;
        if (eventContribution >= 0.08f)
        {
            reasons.Add($"+ current event {eventContribution:0.00}");
        }

        var lastUse = _history.LastOrDefault(item => item.Behaviour == id);
        var timeSinceLastUse = lastUse is null ? 0.25f : (float)(_elapsed - lastUse.Timestamp);
        var timeContribution = lastUse is null
            ? 0.25f
            : Mathf.Min(0.32f, timeSinceLastUse / Mathf.Max(candidate.CooldownMin * 3, 1) * 0.32f);
        utility += timeContribution;
        reasons.Add($"+ time ready {timeContribution:0.00}");

        if (_history.LastOrDefault()?.Behaviour == id)
        {
            utility -= _configuration.RepetitionPenalty;
            reasons.Add($"- direct repeat {_configuration.RepetitionPenalty:0.00}");
        }

        var recentFamilyWeight = 0f;
        foreach (var item in _history.Where(item => item.Family == candidate.Family))
        {
            var age = _elapsed - item.Timestamp;
            if (age < _configuration.FamilyPenaltyDuration)
            {
                recentFamilyWeight += 1 - (float)(age / _configuration.FamilyPenaltyDuration);
            }
        }
        var familyPenalty = recentFamilyWeight * _configuration.FamilyPenalty;
        utility -= familyPenalty;
        if (familyPenalty >= 0.02f)
        {
            reasons.Add($"- family recent {familyPenalty:0.00}");
        }

        var satisfactionPenalty = candidate.Family switch
        {
            "attention" or "exploration" => _state.ExplorationSatisfaction * 0.48f,
            "rest" => _state.RestSatisfaction * 0.58f,
            "positive" => _state.PlaySatisfaction * 0.52f,
            "self_entertainment" => _state.PlaySatisfaction * 0.42f +
                _state.ExplorationSatisfaction * 0.18f,
            _ => 0
        };
        utility -= satisfactionPenalty;
        if (satisfactionPenalty >= 0.03f)
        {
            reasons.Add($"- satisfaction {satisfactionPenalty:0.00}");
        }

        if (IsEngaged())
        {
            var interruptionPenalty = _configuration.InterruptionCost * _state.Engagement;
            utility -= interruptionPenalty;
            reasons.Add($"- interruption {interruptionPenalty:0.00}");
        }

        var tieBreak = _random.Range(-_configuration.RandomTieRange, _configuration.RandomTieRange);
        utility += tieBreak;
        return new CandidateUtilitySnapshot(
            id, candidate.DisplayName, candidate.Family, utility, false, true, 0, reasons);
    }

    private bool TryStart(string id, AutonomousCandidateConfiguration candidate)
    {
        if (_runner is not null)
        {
            if (!_runner.RunBehaviour(candidate.Behaviour))
            {
                return false;
            }

            if (_activeAutonomousId is not null)
            {
                AbandonAutonomousActivity();
            }
        }
        else
        {
            if (_activeAutonomousId is not null)
            {
                AbandonAutonomousActivity();
            }

            _logicActivity = candidate.Behaviour;
            _logicActivityRemaining = candidate.NominalDuration;
        }

        _activeAutonomousId = id;
        _cooldownUntil[id] = _elapsed + _random.Range(candidate.CooldownMin, candidate.CooldownMax);
        RecordSelection(id, candidate);
        if (candidate.Family == "reaction")
        {
            _suddenEvent = 0;
        }
        return true;
    }

    private void RecordSelection(string id, AutonomousCandidateConfiguration candidate)
    {
        var previous = _history.LastOrDefault();
        if (previous?.Behaviour == id)
        {
            _consecutiveBehaviourRepeats++;
        }
        if (previous?.Family == candidate.Family)
        {
            _repeatedFamilySelections++;
        }

        var quiet = Math.Max(0, _elapsed - _lastNoticeableEnd);
        _quietIntervalTotal += quiet;
        _quietIntervalCount++;
        _longestQuietInterval = Math.Max(_longestQuietInterval, quiet);
        _behaviourCounts[id] = _behaviourCounts.GetValueOrDefault(id) + 1;
        _familyCounts[candidate.Family] = _familyCounts.GetValueOrDefault(candidate.Family) + 1;
        _history.Add(new BehaviourHistoryEntry(id, candidate.Family, _elapsed));
        if (candidate.Family == "self_entertainment")
        {
            _lastSelfEntertainmentSelection = _elapsed;
        }
        while (_history.Count > _configuration.HistorySize)
        {
            _history.RemoveAt(0);
        }
    }

    private void HandleBehaviourCompleted(string behaviour)
    {
        if (_activeAutonomousId is null ||
            !_configuration.Candidates.TryGetValue(_activeAutonomousId, out var candidate) ||
            candidate.Behaviour != behaviour)
        {
            return;
        }

        CompleteAutonomousActivity(candidate);
    }

    private void CompleteAutonomousActivity(AutonomousCandidateConfiguration candidate)
    {
        foreach (var (stateId, amount) in candidate.StateEffects)
        {
            AddState(stateId, amount);
        }

        switch (candidate.Family)
        {
            case "attention":
            case "exploration":
                _state.ExplorationSatisfaction = Clamp01(_state.ExplorationSatisfaction + 0.32f);
                break;
            case "rest":
                _state.RestSatisfaction = Clamp01(_state.RestSatisfaction + 0.38f);
                break;
            case "positive":
                _state.PlaySatisfaction = Clamp01(_state.PlaySatisfaction + 0.34f);
                break;
            case "self_entertainment":
                _state.PlaySatisfaction = Clamp01(_state.PlaySatisfaction + 0.24f);
                _state.ExplorationSatisfaction = Clamp01(_state.ExplorationSatisfaction + 0.12f);
                break;
        }

        _lastNoticeableEnd = _elapsed;
        _activeAutonomousId = null;
        _logicActivity = null;
        _logicActivityRemaining = 0;
    }

    private void UpdateLogicActivity(float delta)
    {
        if (_runner is not null || _logicActivity is null)
        {
            return;
        }

        _logicActivityRemaining -= delta;
        if (_logicActivityRemaining <= 0 && _activeAutonomousId is not null &&
            _configuration.Candidates.TryGetValue(_activeAutonomousId, out var candidate))
        {
            CompleteAutonomousActivity(candidate);
        }
    }

    private void AbandonAutonomousActivity()
    {
        _lastNoticeableEnd = _elapsed;
        _activeAutonomousId = null;
        _logicActivity = null;
        _logicActivityRemaining = 0;
    }

    private void EvolveState(float delta)
    {
        var context = GetContext();
        foreach (var (stateId, rate) in _configuration.StateRatesPerMinute)
        {
            AddState(stateId, rate * delta / 60f);
        }
        foreach (var (stateId, rate) in context.StateRatesPerMinute)
        {
            AddState(stateId, rate * delta / 60f);
        }

        _state.Engagement = MoveToward(
            _state.Engagement,
            IsEngaged() ? 0.88f : _environment.IsActive && Context == BehaviourContextMode.MediaWatching ? 0.52f : 0.12f,
            delta * 0.22f);
        _state.Focus = MoveToward(
            _state.Focus,
            Context is BehaviourContextMode.FocusedEnvironment or BehaviourContextMode.ActiveGameplay or BehaviourContextMode.MediaWatching
                ? 0.78f
                : 0.46f,
            delta * 0.004f);
        _state.Energy = MoveToward(_state.Energy, 0.66f, delta * 0.0004f);
        _state.Contentment = MoveToward(_state.Contentment, 0.72f, delta * 0.0003f);
        _state.Curiosity = MoveToward(_state.Curiosity, 0.68f, delta * 0.00035f);
        _state.Playfulness = MoveToward(_state.Playfulness, 0.56f, delta * 0.00025f);
        _state.SocialInterest = MoveToward(_state.SocialInterest, 0.45f, delta * 0.0002f);
    }

    private void DecayEventInfluences(float delta)
    {
        var targetPersistence = Context == BehaviourContextMode.MediaWatching ? 34f : 18f;
        var movementPersistence = Context == BehaviourContextMode.MediaWatching ? 11f : 7f;
        _targetNovelty = Mathf.Max(0, _targetNovelty - delta / targetPersistence);
        _targetMovement = Mathf.Max(0, _targetMovement - delta / movementPersistence);
        _suddenEvent = Mathf.Max(0, _suddenEvent - delta / 3.2f);
        _positiveEvent = Mathf.Max(0, _positiveEvent - delta / 13f);
    }

    private void HandleEnvironmentEvent(SimulatedEnvironmentEvent environmentEvent)
    {
        switch (environmentEvent.Type)
        {
            case SimulatedEnvironmentEventType.InterestingTargetAppeared:
                _targetNovelty = Mathf.Max(_targetNovelty, environmentEvent.Strength);
                AddState("stimulation", 0.12f * environmentEvent.Strength);
                AddState("excitement", 0.08f * environmentEvent.Strength);
                break;
            case SimulatedEnvironmentEventType.TargetMoved:
                _targetMovement = Mathf.Max(_targetMovement, environmentEvent.Strength);
                _targetNovelty = Mathf.Max(_targetNovelty, 0.58f * environmentEvent.Strength);
                break;
            case SimulatedEnvironmentEventType.TargetDisappeared:
                _targetNovelty = 0;
                _targetMovement = 0;
                break;
            case SimulatedEnvironmentEventType.SuddenEvent:
                _suddenEvent = Mathf.Max(_suddenEvent, environmentEvent.Strength);
                AddState("excitement", 0.28f * environmentEvent.Strength);
                AddState("stimulation", 0.22f * environmentEvent.Strength);
                break;
            case SimulatedEnvironmentEventType.PositiveEvent:
                _positiveEvent = Mathf.Max(_positiveEvent, environmentEvent.Strength);
                AddState("contentment", 0.10f * environmentEvent.Strength);
                AddState("excitement", 0.12f * environmentEvent.Strength);
                break;
            case SimulatedEnvironmentEventType.StimulationChanged:
                _state.Stimulation = Clamp01(environmentEvent.Strength);
                break;
        }

        _decisionTimer = Math.Min(_decisionTimer, 0.08);
    }

    private void UpdateAmbientExpressions(float delta)
    {
        if (_expressions is null || _runner is { IsRunning: true })
        {
            return;
        }

        _ambientExpressionTimer -= delta;
        if (_ambientExpressionTimer > 0)
        {
            return;
        }

        _ambientExpressionTimer = 4.5 + _random.Range(0, 2.5f);
        SetAmbientExpression("sleepy", Mathf.Clamp((_state.Sleepiness - 0.48f) * 0.38f, 0, 0.20f));
        SetAmbientExpression("focused", Mathf.Clamp((_state.Focus - 0.52f) * 0.30f, 0, 0.14f));
        SetAmbientExpression("relaxed", Mathf.Clamp((_state.Contentment - 0.55f) * 0.34f, 0, 0.16f));
    }

    private void SetAmbientExpression(string id, float target)
    {
        if (_expressions is not null &&
            Mathf.Abs(_expressions.GetTargetWeight(id) - target) >= 0.012f)
        {
            _expressions.SetExpression(id, target);
        }
    }

    private void ScheduleNextDecision()
    {
        var multiplier = GetDensity().DecisionIntervalMultiplier * GetContext().DecisionIntervalMultiplier;
        _decisionTimer = _random.Range(_configuration.DecisionIntervalMin, _configuration.DecisionIntervalMax) * multiplier;
    }

    private void WriteDecisionLog(float threshold, string? selected)
    {
        var lines = new List<string>
        {
            $"{TimeSpan.FromSeconds(_elapsed):hh\\:mm\\:ss} Evaluate"
        };
        foreach (var candidate in _candidates.OrderByDescending(item => item.Utility).Take(8))
        {
            lines.Add($"{candidate.DisplayName,-14} {candidate.Utility,6:0.00}");
        }
        lines.Add(selected is null
            ? $"Selected: Continue Idle (threshold {threshold:0.00})"
            : $"Selected: {_configuration.Candidates[selected].DisplayName}");
        var selectedSnapshot = selected is null ? null : _candidates.First(item => item.Id == selected);
        if (selectedSnapshot is not null)
        {
            lines.AddRange(selectedSnapshot.Reasons.Take(6).Select(reason => $"  {reason}"));
        }

        _decisionLog.Insert(0, string.Join('\n', lines));
        while (_decisionLog.Count > 30)
        {
            _decisionLog.RemoveAt(_decisionLog.Count - 1);
        }
    }

    private bool IsEngaged() => _runner is { IsRunning: true } || _logicActivity is not null;

    private float PersonalityBias(string family) => family switch
    {
        "attention" or "exploration" => _personality.CuriosityBias,
        "positive" => _personality.PlayfulnessBias,
        "self_entertainment" => _personality.PlayfulnessBias,
        "rest" => _personality.RestBias,
        "reaction" => _personality.ReactionStrength,
        _ => 1
    };

    private DensityConfiguration GetDensity() =>
        _configuration.Densities[Density switch
        {
            ActivityDensity.VeryCalm => "very_calm",
            ActivityDensity.Calm => "calm",
            ActivityDensity.Active => "active",
            _ => "normal"
        }];

    private ContextConfiguration GetContext() =>
        _configuration.Contexts[Context switch
        {
            BehaviourContextMode.FocusedEnvironment => "focused_environment",
            BehaviourContextMode.ActiveGameplay => "active_gameplay",
            BehaviourContextMode.MediaWatching => "media_watching",
            BehaviourContextMode.SleepNight => "sleep_night",
            _ => "ambient"
        }];

    private void LoadInitialState()
    {
        foreach (var (stateId, value) in _configuration.InitialState)
        {
            SetState(stateId, value);
        }
    }

    private float GetState(string id) => id switch
    {
        "energy" => _state.Energy,
        "curiosity" => _state.Curiosity,
        "contentment" => _state.Contentment,
        "excitement" => _state.Excitement,
        "sleepiness" => _state.Sleepiness,
        "focus" => _state.Focus,
        "playfulness" => _state.Playfulness,
        "social_interest" => _state.SocialInterest,
        "stimulation" => _state.Stimulation,
        "engagement" => _state.Engagement,
        "restlessness" => _state.Restlessness,
        "play_satisfaction" => _state.PlaySatisfaction,
        "exploration_satisfaction" => _state.ExplorationSatisfaction,
        "rest_satisfaction" => _state.RestSatisfaction,
        _ => 0
    };

    private void AddState(string id, float amount) => SetState(id, GetState(id) + amount);

    private void SetState(string id, float value)
    {
        value = Clamp01(value);
        switch (id)
        {
            case "energy": _state.Energy = value; break;
            case "curiosity": _state.Curiosity = value; break;
            case "contentment": _state.Contentment = value; break;
            case "excitement": _state.Excitement = value; break;
            case "sleepiness": _state.Sleepiness = value; break;
            case "focus": _state.Focus = value; break;
            case "playfulness": _state.Playfulness = value; break;
            case "social_interest": _state.SocialInterest = value; break;
            case "stimulation": _state.Stimulation = value; break;
            case "engagement": _state.Engagement = value; break;
            case "restlessness": _state.Restlessness = value; break;
            case "play_satisfaction": _state.PlaySatisfaction = value; break;
            case "exploration_satisfaction": _state.ExplorationSatisfaction = value; break;
            case "rest_satisfaction": _state.RestSatisfaction = value; break;
        }
    }

    private void PublishState() => StateChanged?.Invoke(DebugSnapshot);

    private static float Clamp01(float value) => Mathf.Clamp(value, 0, 1);

    private static float MoveToward(float from, float to, float amount) =>
        from < to ? Mathf.Min(from + amount, to) : Mathf.Max(from - amount, to);

    private static ActivityDensity ParseDensity(string value) => value switch
    {
        "very_calm" => ActivityDensity.VeryCalm,
        "normal" => ActivityDensity.Normal,
        "active" => ActivityDensity.Active,
        _ => ActivityDensity.Calm
    };
}
