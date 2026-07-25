using System.Text.Json.Serialization;

namespace DesktopBuddy.Autonomy;

public enum BehaviourContextMode
{
    Ambient,
    FocusedEnvironment,
    ActiveGameplay,
    MediaWatching,
    SleepNight
}

public enum ActivityDensity
{
    VeryCalm,
    Calm,
    Normal,
    Active
}

public enum SimulatedEnvironmentEventType
{
    InterestingTargetAppeared,
    TargetMoved,
    TargetDisappeared,
    SuddenEvent,
    PositiveEvent,
    StimulationChanged
}

public sealed class PersonalityConfiguration
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("curiosity_bias")]
    public float CuriosityBias { get; init; } = 1;

    [JsonPropertyName("playfulness_bias")]
    public float PlayfulnessBias { get; init; } = 1;

    [JsonPropertyName("rest_bias")]
    public float RestBias { get; init; } = 1;

    [JsonPropertyName("reaction_strength")]
    public float ReactionStrength { get; init; } = 1;

    [JsonPropertyName("social_bias")]
    public float SocialBias { get; init; } = 1;

    [JsonPropertyName("activity_density")]
    public string ActivityDensity { get; init; } = "calm";
}

public sealed class AutonomyConfiguration
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("decision_interval_min")]
    public float DecisionIntervalMin { get; init; } = 0.8f;

    [JsonPropertyName("decision_interval_max")]
    public float DecisionIntervalMax { get; init; } = 1.8f;

    [JsonPropertyName("history_size")]
    public int HistorySize { get; init; } = 10;

    [JsonPropertyName("family_penalty_duration")]
    public float FamilyPenaltyDuration { get; init; } = 90;

    [JsonPropertyName("repetition_penalty")]
    public float RepetitionPenalty { get; init; } = 1.4f;

    [JsonPropertyName("family_penalty")]
    public float FamilyPenalty { get; init; } = 0.42f;

    [JsonPropertyName("interruption_cost")]
    public float InterruptionCost { get; init; } = 1.2f;

    [JsonPropertyName("random_tie_range")]
    public float RandomTieRange { get; init; } = 0.045f;

    [JsonPropertyName("initial_state")]
    public Dictionary<string, float> InitialState { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("state_rates_per_minute")]
    public Dictionary<string, float> StateRatesPerMinute { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("densities")]
    public Dictionary<string, DensityConfiguration> Densities { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("contexts")]
    public Dictionary<string, ContextConfiguration> Contexts { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("candidates")]
    public Dictionary<string, AutonomousCandidateConfiguration> Candidates { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("environment_simulation")]
    public EnvironmentSimulationConfiguration EnvironmentSimulation { get; init; } = new();
}

public sealed class DensityConfiguration
{
    [JsonPropertyName("threshold")]
    public float Threshold { get; init; } = 1;

    [JsonPropertyName("decision_interval_multiplier")]
    public float DecisionIntervalMultiplier { get; init; } = 1;

    [JsonPropertyName("desire_modifier")]
    public float DesireModifier { get; init; }
}

public sealed class ContextConfiguration
{
    [JsonPropertyName("threshold_modifier")]
    public float ThresholdModifier { get; init; }

    [JsonPropertyName("decision_interval_multiplier")]
    public float DecisionIntervalMultiplier { get; init; } = 1;

    [JsonPropertyName("state_rates_per_minute")]
    public Dictionary<string, float> StateRatesPerMinute { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("family_modifiers")]
    public Dictionary<string, float> FamilyModifiers { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("behaviour_modifiers")]
    public Dictionary<string, float> BehaviourModifiers { get; init; } = new(StringComparer.Ordinal);
}

public sealed class AutonomousCandidateConfiguration
{
    [JsonPropertyName("display_name")]
    public string DisplayName { get; init; } = string.Empty;

    [JsonPropertyName("behaviour")]
    public string Behaviour { get; init; } = string.Empty;

    [JsonPropertyName("family")]
    public string Family { get; init; } = "idle";

    [JsonPropertyName("base_desire")]
    public float BaseDesire { get; init; }

    [JsonPropertyName("cooldown_min")]
    public float CooldownMin { get; init; } = 30;

    [JsonPropertyName("cooldown_max")]
    public float CooldownMax { get; init; } = 60;

    [JsonPropertyName("nominal_duration")]
    public float NominalDuration { get; init; } = 2;

    [JsonPropertyName("requires_target")]
    public bool RequiresTarget { get; init; }

    [JsonPropertyName("requires_sudden_event")]
    public bool RequiresSuddenEvent { get; init; }

    [JsonPropertyName("state_influences")]
    public Dictionary<string, float> StateInfluences { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("target_novelty_influence")]
    public float TargetNoveltyInfluence { get; init; }

    [JsonPropertyName("target_movement_influence")]
    public float TargetMovementInfluence { get; init; }

    [JsonPropertyName("sudden_event_influence")]
    public float SuddenEventInfluence { get; init; }

    [JsonPropertyName("positive_event_influence")]
    public float PositiveEventInfluence { get; init; }

    [JsonPropertyName("state_effects")]
    public Dictionary<string, float> StateEffects { get; init; } = new(StringComparer.Ordinal);
}

public sealed class EnvironmentSimulationConfiguration
{
    [JsonPropertyName("target_interval_min")]
    public float TargetIntervalMin { get; init; } = 45;

    [JsonPropertyName("target_interval_max")]
    public float TargetIntervalMax { get; init; } = 110;

    [JsonPropertyName("target_duration_min")]
    public float TargetDurationMin { get; init; } = 8;

    [JsonPropertyName("target_duration_max")]
    public float TargetDurationMax { get; init; } = 24;

    [JsonPropertyName("target_move_interval_min")]
    public float TargetMoveIntervalMin { get; init; } = 4;

    [JsonPropertyName("target_move_interval_max")]
    public float TargetMoveIntervalMax { get; init; } = 11;

    [JsonPropertyName("sudden_event_interval_min")]
    public float SuddenEventIntervalMin { get; init; } = 210;

    [JsonPropertyName("sudden_event_interval_max")]
    public float SuddenEventIntervalMax { get; init; } = 480;

    [JsonPropertyName("positive_event_interval_min")]
    public float PositiveEventIntervalMin { get; init; } = 110;

    [JsonPropertyName("positive_event_interval_max")]
    public float PositiveEventIntervalMax { get; init; } = 260;

    [JsonPropertyName("stimulation_event_interval_min")]
    public float StimulationEventIntervalMin { get; init; } = 70;

    [JsonPropertyName("stimulation_event_interval_max")]
    public float StimulationEventIntervalMax { get; init; } = 170;

    [JsonPropertyName("horizontal_range")]
    public float HorizontalRange { get; init; } = 280;

    [JsonPropertyName("vertical_range")]
    public float VerticalRange { get; init; } = 170;
}

public sealed record AutonomousStateSnapshot(
    float Energy,
    float Curiosity,
    float Contentment,
    float Excitement,
    float Sleepiness,
    float Focus,
    float Playfulness,
    float SocialInterest,
    float Stimulation,
    float Engagement,
    float Restlessness,
    float PlaySatisfaction,
    float ExplorationSatisfaction,
    float RestSatisfaction);

public sealed record BehaviourHistoryEntry(string Behaviour, string Family, double Timestamp);

public sealed record CandidateUtilitySnapshot(
    string Id,
    string DisplayName,
    string Family,
    float Utility,
    bool Selected,
    bool Available,
    float CooldownRemaining,
    IReadOnlyList<string> Reasons);

public sealed record AutonomyMetricsSnapshot(
    int Evaluations,
    int IdleDecisions,
    int BehavioursSelected,
    IReadOnlyDictionary<string, int> BehavioursByType,
    IReadOnlyDictionary<string, int> FamilyCounts,
    double AverageQuietInterval,
    double LongestQuietInterval,
    int ConsecutiveBehaviourRepeats,
    int RepeatedFamilySelections,
    double Elapsed);

public sealed record BrainDebugSnapshot(
    bool Enabled,
    string CurrentActivity,
    BehaviourContextMode Context,
    ActivityDensity Density,
    string CurrentTarget,
    AutonomousStateSnapshot State,
    IReadOnlyList<CandidateUtilitySnapshot> Candidates,
    float SelfEntertainmentFamilyUtility,
    double TimeSinceLastSelfEntertainment,
    string SelectedBehaviour,
    IReadOnlyList<string> DecisionLog,
    AutonomyMetricsSnapshot Metrics);

internal sealed class SeededRandom
{
    private ulong _state;

    public SeededRandom(ulong seed) => Reset(seed);

    public void Reset(ulong seed) => _state = seed == 0 ? 0x9e3779b97f4a7c15UL : seed;

    public float NextUnit()
    {
        var value = _state;
        value ^= value >> 12;
        value ^= value << 25;
        value ^= value >> 27;
        _state = value;
        var result = value * 2685821657736338717UL;
        return (result >> 40) / 16777216f;
    }

    public float Range(float minimum, float maximum) => minimum + (maximum - minimum) * NextUnit();
}
