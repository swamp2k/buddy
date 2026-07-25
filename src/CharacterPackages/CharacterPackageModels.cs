using System.Text.Json.Serialization;
using DesktopBuddy.Autonomy;

namespace DesktopBuddy.CharacterPackages;

public sealed class CharacterManifest
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("display_name")]
    public string DisplayName { get; init; } = string.Empty;

    [JsonPropertyName("rig")]
    public string Rig { get; init; } = string.Empty;

    [JsonPropertyName("expressions")]
    public string Expressions { get; init; } = "expressions.json";

    [JsonPropertyName("behaviours")]
    public string Behaviours { get; init; } = "behaviours.json";

    [JsonPropertyName("primitives")]
    public string Primitives { get; init; } = "primitives.json";

    [JsonPropertyName("personality")]
    public string Personality { get; init; } = "personality.json";

    [JsonPropertyName("autonomy")]
    public string Autonomy { get; init; } = "autonomy.json";

    [JsonPropertyName("semantic_roles")]
    public Dictionary<string, string> SemanticRoles { get; init; } = new();

    [JsonPropertyName("eye_attention")]
    public EyeAttentionConfiguration EyeAttention { get; init; } = new();

    [JsonPropertyName("motion")]
    public CoreMotionConfiguration Motion { get; init; } = new();

    [JsonPropertyName("breathing")]
    public BreathingConfiguration Breathing { get; init; } = new();

    [JsonPropertyName("secondary_motion")]
    public SecondaryMotionConfiguration SecondaryMotion { get; init; } = new();
}

public sealed class ExpressionLibrary
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("base_channels")]
    public Dictionary<string, float> BaseChannels { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("channel_rules")]
    public Dictionary<string, ExpressionChannelRule> ChannelRules { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("mouth_shapes")]
    public Dictionary<string, string> MouthShapes { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("expressions")]
    public Dictionary<string, ExpressionDefinition> Expressions { get; init; } = new(StringComparer.Ordinal);
}

public sealed class ExpressionChannelRule
{
    [JsonPropertyName("min")]
    public float Minimum { get; init; }

    [JsonPropertyName("max")]
    public float Maximum { get; init; }

    [JsonPropertyName("blend")]
    public string Blend { get; init; } = "additive";
}

public sealed class ExpressionDefinition
{
    [JsonPropertyName("display_name")]
    public string DisplayName { get; init; } = string.Empty;

    [JsonPropertyName("enter_duration")]
    public float EnterDuration { get; init; } = 0.4f;

    [JsonPropertyName("exit_duration")]
    public float ExitDuration { get; init; } = 0.55f;

    [JsonPropertyName("priority")]
    public int Priority { get; init; } = 10;

    [JsonPropertyName("channels")]
    public Dictionary<string, float> Channels { get; init; } = new(StringComparer.Ordinal);

    [JsonPropertyName("mouth_shape")]
    public string? MouthShape { get; init; }
}

public sealed class BehaviourLibrary
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("behaviours")]
    public Dictionary<string, BehaviourDefinition> Behaviours { get; init; } = new(StringComparer.Ordinal);
}

public sealed class BehaviourDefinition
{
    [JsonPropertyName("display_name")]
    public string DisplayName { get; init; } = string.Empty;

    [JsonPropertyName("priority")]
    public string Priority { get; init; } = "normal";

    [JsonPropertyName("interruptibility")]
    public string Interruptibility { get; init; } = "soft";

    [JsonPropertyName("protected_duration")]
    public float ProtectedDuration { get; init; }

    [JsonPropertyName("target_required")]
    public bool TargetRequired { get; init; }

    [JsonPropertyName("duration_scale_min")]
    public float DurationScaleMin { get; init; } = 1;

    [JsonPropertyName("duration_scale_max")]
    public float DurationScaleMax { get; init; } = 1;

    [JsonPropertyName("intensity_min")]
    public float IntensityMin { get; init; } = 1;

    [JsonPropertyName("intensity_max")]
    public float IntensityMax { get; init; } = 1;

    [JsonPropertyName("steps")]
    public List<BehaviourStepDefinition> Steps { get; init; } = new();
}

public sealed class BehaviourStepDefinition
{
    [JsonPropertyName("phase")]
    public string Phase { get; init; } = "active";

    [JsonPropertyName("duration_min")]
    public float DurationMin { get; init; }

    [JsonPropertyName("duration_max")]
    public float DurationMax { get; init; }

    [JsonPropertyName("actions")]
    public List<BehaviourActionDefinition> Actions { get; init; } = new();
}

public sealed class BehaviourActionDefinition
{
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("role")]
    public string Role { get; init; } = string.Empty;

    [JsonPropertyName("source")]
    public string Source { get; init; } = "imaginary";

    [JsonPropertyName("value")]
    public float Value { get; init; }

    [JsonPropertyName("direction")]
    public float Direction { get; init; } = 1;

    [JsonPropertyName("intensity")]
    public float Intensity { get; init; } = 1;

    [JsonPropertyName("duration")]
    public float Duration { get; init; } = 0.8f;

    [JsonPropertyName("x")]
    public float X { get; init; }

    [JsonPropertyName("y")]
    public float Y { get; init; }

    [JsonPropertyName("speed")]
    public float Speed { get; init; } = 1;

    [JsonPropertyName("vary_direction")]
    public bool VaryDirection { get; init; }

    [JsonPropertyName("chance")]
    public float Chance { get; init; } = 1;

    [JsonPropertyName("chance_group")]
    public string ChanceGroup { get; init; } = string.Empty;

    [JsonPropertyName("easing")]
    public string? Easing { get; init; }

    [JsonPropertyName("overshoot")]
    public float? Overshoot { get; init; }

    [JsonPropertyName("target_relative")]
    public bool TargetRelative { get; init; }
}

public sealed class MotionPrimitiveLibrary
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("primitives")]
    public Dictionary<string, LimbMotionPrimitiveDefinition> Primitives { get; init; } = new(StringComparer.Ordinal);
}

public sealed class LimbMotionPrimitiveDefinition
{
    [JsonPropertyName("duration")]
    public float Duration { get; init; } = 0.5f;

    [JsonPropertyName("easing")]
    public string Easing { get; init; } = "ease_in_out";

    [JsonPropertyName("overshoot")]
    public float Overshoot { get; init; }

    [JsonPropertyName("poses")]
    public Dictionary<string, LimbTransformDefinition> Poses { get; init; } = new(StringComparer.Ordinal);
}

public sealed class LimbTransformDefinition
{
    [JsonPropertyName("x")]
    public float? X { get; init; }

    [JsonPropertyName("y")]
    public float? Y { get; init; }

    [JsonPropertyName("rotation")]
    public float? Rotation { get; init; }
}

public sealed class SecondaryMotionConfiguration
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; } = true;

    [JsonPropertyName("fixed_step")]
    public float FixedStep { get; init; } = 1f / 120f;

    [JsonPropertyName("max_delta")]
    public float MaxDelta { get; init; } = 0.05f;

    [JsonPropertyName("teleport_distance")]
    public float TeleportDistance { get; init; } = 48f;

    [JsonPropertyName("teleport_rotation")]
    public float TeleportRotation { get; init; } = 35f;

    [JsonPropertyName("components")]
    public Dictionary<string, SecondaryMotionComponentConfiguration> Components { get; init; } = new();
}

public class SecondaryMotionStageConfiguration
{
    [JsonPropertyName("node")]
    public string? Node { get; init; }

    [JsonPropertyName("stiffness")]
    public float Stiffness { get; init; } = 64f;

    [JsonPropertyName("damping")]
    public float Damping { get; init; } = 12f;

    [JsonPropertyName("response_strength")]
    public float ResponseStrength { get; init; } = 0.7f;

    [JsonPropertyName("max_rotation")]
    public float MaxRotation { get; init; } = 14f;

    [JsonPropertyName("motion_threshold")]
    public float MotionThreshold { get; init; } = 0.1f;

    [JsonPropertyName("position_threshold")]
    public float PositionThreshold { get; init; } = 0.15f;

    [JsonPropertyName("rotation_response")]
    public float RotationResponse { get; init; } = 1f;

    [JsonPropertyName("horizontal_response")]
    public float HorizontalResponse { get; init; } = 0.12f;

    [JsonPropertyName("vertical_response")]
    public float VerticalResponse { get; init; } = 0.08f;

    [JsonPropertyName("max_input")]
    public float MaxInput { get; init; } = 5f;

    [JsonPropertyName("pose_influence")]
    public float PoseInfluence { get; init; } = 1f;
}

public sealed class SecondaryMotionComponentConfiguration : SecondaryMotionStageConfiguration
{
    [JsonPropertyName("source_role")]
    public string SourceRole { get; init; } = "head";

    [JsonPropertyName("pose_stiffness")]
    public float PoseStiffness { get; init; } = 72f;

    [JsonPropertyName("pose_damping")]
    public float PoseDamping { get; init; } = 12f;

    [JsonPropertyName("perk_rotation")]
    public float PerkRotation { get; init; }

    [JsonPropertyName("droop_rotation")]
    public float DroopRotation { get; init; }

    [JsonPropertyName("forward_rotation")]
    public float ForwardRotation { get; init; }

    [JsonPropertyName("asymmetry_rotation")]
    public float AsymmetryRotation { get; init; }

    [JsonPropertyName("bounce_impulse")]
    public float BounceImpulse { get; init; } = 42f;

    [JsonPropertyName("descendants")]
    public List<SecondaryMotionStageConfiguration> Descendants { get; init; } = new();
}

public sealed class CoreMotionConfiguration
{
    [JsonPropertyName("head_tilt_max")]
    public float HeadTiltMax { get; init; } = 9f;

    [JsonPropertyName("body_lean_max")]
    public float BodyLeanMax { get; init; } = 5.5f;

    [JsonPropertyName("body_lean_distance")]
    public float BodyLeanDistance { get; init; } = 12f;

    [JsonPropertyName("squash_max")]
    public float SquashMax { get; init; } = 0.08f;

    [JsonPropertyName("stretch_max")]
    public float StretchMax { get; init; } = 0.065f;

    [JsonPropertyName("bounce_height")]
    public float BounceHeight { get; init; } = 15f;

    [JsonPropertyName("recoil_strength")]
    public float RecoilStrength { get; init; } = 18f;

    [JsonPropertyName("grounding_pivot_y")]
    public float GroundingPivotY { get; init; } = 104f;

    [JsonPropertyName("inspect_interest_delay")]
    public float InspectInterestDelay { get; init; } = 0.26f;

    [JsonPropertyName("inspect_tilt_duration")]
    public float InspectTiltDuration { get; init; } = 0.34f;

    [JsonPropertyName("inspect_lean_duration")]
    public float InspectLeanDuration { get; init; } = 0.46f;

    [JsonPropertyName("inspect_release_delay")]
    public float InspectReleaseDelay { get; init; } = 0.3f;

    [JsonPropertyName("settle_duration")]
    public float SettleDuration { get; init; } = 0.62f;
}

public sealed class BreathingConfiguration
{
    [JsonPropertyName("amplitude")]
    public float Amplitude { get; init; } = 0.012f;

    [JsonPropertyName("vertical_offset")]
    public float VerticalOffset { get; init; } = 1.1f;

    [JsonPropertyName("cycle_min")]
    public float CycleMin { get; init; } = 3.4f;

    [JsonPropertyName("cycle_max")]
    public float CycleMax { get; init; } = 4.4f;

    [JsonPropertyName("pause_max")]
    public float PauseMax { get; init; } = 0.16f;
}

public sealed class EyeAttentionConfiguration
{
    [JsonPropertyName("eye_tracking")]
    public EyeTrackingConfiguration EyeTracking { get; init; } = new();

    [JsonPropertyName("head_tracking")]
    public HeadTrackingConfiguration HeadTracking { get; init; } = new();

    [JsonPropertyName("blink")]
    public BlinkConfiguration Blink { get; init; } = new();

    [JsonPropertyName("attention")]
    public AttentionConfiguration Attention { get; init; } = new();

    [JsonPropertyName("idle_drift")]
    public IdleDriftConfiguration IdleDrift { get; init; } = new();
}

public sealed class EyeTrackingConfiguration
{
    [JsonPropertyName("pupil_horizontal_limit")]
    public float PupilHorizontalLimit { get; init; } = 0.18f;

    [JsonPropertyName("pupil_vertical_limit")]
    public float PupilVerticalLimit { get; init; } = 0.14f;

    [JsonPropertyName("look_speed")]
    public float LookSpeed { get; init; } = 9.5f;

    [JsonPropertyName("glance_speed")]
    public float GlanceSpeed { get; init; } = 25f;

    [JsonPropertyName("glance_threshold")]
    public float GlanceThreshold { get; init; } = 0.28f;
}

public sealed class HeadTrackingConfiguration
{
    [JsonPropertyName("horizontal_position_limit")]
    public float HorizontalPositionLimit { get; init; } = 7f;

    [JsonPropertyName("vertical_position_limit")]
    public float VerticalPositionLimit { get; init; } = 5f;

    [JsonPropertyName("horizontal_rotation_limit")]
    public float HorizontalRotationLimit { get; init; } = 4f;

    [JsonPropertyName("follow_delay")]
    public float FollowDelay { get; init; } = 0.13f;

    [JsonPropertyName("follow_strength")]
    public float FollowStrength { get; init; } = 0.48f;

    [JsonPropertyName("follow_speed")]
    public float FollowSpeed { get; init; } = 4.2f;

    [JsonPropertyName("dead_zone")]
    public float DeadZone { get; init; } = 0.08f;

    [JsonPropertyName("recruitment_threshold")]
    public float RecruitmentThreshold { get; init; } = 0.24f;
}

public sealed class BlinkConfiguration
{
    [JsonPropertyName("interval_min")]
    public float IntervalMin { get; init; } = 3f;

    [JsonPropertyName("interval_max")]
    public float IntervalMax { get; init; } = 7f;

    [JsonPropertyName("close_duration")]
    public float CloseDuration { get; init; } = 0.075f;

    [JsonPropertyName("hold_duration")]
    public float HoldDuration { get; init; } = 0.025f;

    [JsonPropertyName("open_duration")]
    public float OpenDuration { get; init; } = 0.11f;

    [JsonPropertyName("double_blink_gap")]
    public float DoubleBlinkGap { get; init; } = 0.095f;
}

public sealed class AttentionConfiguration
{
    [JsonPropertyName("normalization_distance_x")]
    public float NormalizationDistanceX { get; init; } = 260f;

    [JsonPropertyName("normalization_distance_y")]
    public float NormalizationDistanceY { get; init; } = 210f;

    [JsonPropertyName("persistence_duration")]
    public float PersistenceDuration { get; init; } = 0.42f;

    [JsonPropertyName("head_release_delay")]
    public float HeadReleaseDelay { get; init; } = 0.24f;

    [JsonPropertyName("return_speed")]
    public float ReturnSpeed { get; init; } = 2.2f;
}

public sealed class IdleDriftConfiguration
{
    [JsonPropertyName("amplitude")]
    public float Amplitude { get; init; } = 0.09f;

    [JsonPropertyName("speed")]
    public float Speed { get; init; } = 0.65f;

    [JsonPropertyName("pause_min")]
    public float PauseMin { get; init; } = 1.2f;

    [JsonPropertyName("pause_max")]
    public float PauseMax { get; init; } = 4.2f;
}

public sealed class RigDefinition
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("canvas")]
    public RigCanvas Canvas { get; init; } = new();

    [JsonPropertyName("nodes")]
    public List<RigNodeDefinition> Nodes { get; init; } = new();
}

public sealed class RigCanvas
{
    [JsonPropertyName("width")]
    public float Width { get; init; } = 400;

    [JsonPropertyName("height")]
    public float Height { get; init; } = 500;
}

public sealed class RigNodeDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("parent")]
    public string? Parent { get; init; }

    [JsonPropertyName("asset")]
    public string? Asset { get; init; }

    [JsonPropertyName("transform")]
    public RigTransform Transform { get; init; } = new();

    [JsonPropertyName("anchor")]
    public RigAnchor Anchor { get; init; } = new();

    [JsonPropertyName("z_index")]
    public int ZIndex { get; init; }
}

public sealed class RigAnchor
{
    [JsonPropertyName("x")]
    public float X { get; init; }

    [JsonPropertyName("y")]
    public float Y { get; init; }
}

public sealed class RigTransform
{
    [JsonPropertyName("x")]
    public float X { get; init; }

    [JsonPropertyName("y")]
    public float Y { get; init; }

    [JsonPropertyName("rotation")]
    public float Rotation { get; init; }

    [JsonPropertyName("scale_x")]
    public float ScaleX { get; init; } = 1;

    [JsonPropertyName("scale_y")]
    public float ScaleY { get; init; } = 1;

    [JsonPropertyName("opacity")]
    public float Opacity { get; init; } = 1;
}

public sealed record LoadedCharacterPackage(
    string PackageDirectory,
    CharacterManifest Manifest,
    RigDefinition Rig,
    ExpressionLibrary? ExpressionDefinitions = null,
    BehaviourLibrary? BehaviourDefinitions = null,
    MotionPrimitiveLibrary? PrimitiveDefinitions = null,
    PersonalityConfiguration? Personality = null,
    AutonomyConfiguration? Autonomy = null);
