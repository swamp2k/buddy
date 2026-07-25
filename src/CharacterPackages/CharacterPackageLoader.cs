using System.Text.Json;
using DesktopBuddy.Autonomy;
using Godot;

namespace DesktopBuddy.CharacterPackages;

public static class CharacterPackageLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    public static LoadedCharacterPackage Load(string manifestPath)
    {
        var manifest = ReadJson<CharacterManifest>(manifestPath);
        var packageDirectory = manifestPath.GetBaseDir();
        ValidateManifest(manifest);

        var rigPath = CombineResourcePath(packageDirectory, manifest.Rig);
        var rig = ReadJson<RigDefinition>(rigPath);
        var expressionsPath = CombineResourcePath(packageDirectory, manifest.Expressions);
        var expressions = ReadJson<ExpressionLibrary>(expressionsPath);
        var behavioursPath = CombineResourcePath(packageDirectory, manifest.Behaviours);
        var behaviours = ReadJson<BehaviourLibrary>(behavioursPath);
        var primitivesPath = CombineResourcePath(packageDirectory, manifest.Primitives);
        var primitives = ReadJson<MotionPrimitiveLibrary>(primitivesPath);
        var personalityPath = CombineResourcePath(packageDirectory, manifest.Personality);
        var personality = ReadJson<PersonalityConfiguration>(personalityPath);
        var autonomyPath = CombineResourcePath(packageDirectory, manifest.Autonomy);
        var autonomy = ReadJson<AutonomyConfiguration>(autonomyPath);
        ValidateRig(rig, packageDirectory);
        ValidateSemanticRoles(manifest, rig);
        ValidateEyeAttention(manifest.EyeAttention);
        ValidateCoreMotion(manifest.Motion, manifest.Breathing);
        ValidateSecondaryMotion(manifest.SecondaryMotion, rig);
        ValidateExpressions(expressions);
        ValidatePrimitives(primitives, manifest);
        ValidateBehaviours(behaviours, expressions, primitives);
        ValidateAutonomy(personality, autonomy, behaviours);

        return new LoadedCharacterPackage(
            packageDirectory, manifest, rig, expressions, behaviours, primitives, personality, autonomy);
    }

    private static T ReadJson<T>(string resourcePath)
    {
        if (!Godot.FileAccess.FileExists(resourcePath))
        {
            throw new FileNotFoundException($"Character package file not found: {resourcePath}");
        }

        var json = Godot.FileAccess.GetFileAsString(resourcePath);
        return JsonSerializer.Deserialize<T>(json, JsonOptions)
            ?? throw new InvalidDataException($"Character package file was empty or invalid: {resourcePath}");
    }

    private static void ValidateManifest(CharacterManifest manifest)
    {
        if (manifest.SchemaVersion != 1)
        {
            throw new InvalidDataException($"Unsupported character manifest schema: {manifest.SchemaVersion}");
        }

        if (string.IsNullOrWhiteSpace(manifest.Id) || string.IsNullOrWhiteSpace(manifest.Rig) ||
            string.IsNullOrWhiteSpace(manifest.Expressions) || string.IsNullOrWhiteSpace(manifest.Behaviours) ||
            string.IsNullOrWhiteSpace(manifest.Primitives) || string.IsNullOrWhiteSpace(manifest.Personality) ||
            string.IsNullOrWhiteSpace(manifest.Autonomy))
        {
            throw new InvalidDataException(
                "Character manifest requires non-empty id, rig, expressions, behaviours, primitives, personality, and autonomy fields.");
        }
    }

    private static void ValidateAutonomy(
        PersonalityConfiguration personality,
        AutonomyConfiguration autonomy,
        BehaviourLibrary behaviours)
    {
        var requiredDensities = new[] { "very_calm", "calm", "normal", "active" };
        var requiredContexts = new[]
        {
            "ambient", "focused_environment", "active_gameplay", "media_watching", "sleep_night"
        };
        var validFamilies = new HashSet<string>(
            new[] { "idle", "attention", "exploration", "rest", "positive", "reaction", "self_entertainment" },
            StringComparer.Ordinal);
        var validStates = new HashSet<string>(new[]
        {
            "energy", "curiosity", "contentment", "excitement", "sleepiness", "focus", "playfulness",
            "social_interest", "stimulation", "engagement", "restlessness", "play_satisfaction",
            "exploration_satisfaction", "rest_satisfaction"
        }, StringComparer.Ordinal);
        if (personality.SchemaVersion != 1 ||
            new[]
            {
                personality.CuriosityBias, personality.PlayfulnessBias, personality.RestBias,
                personality.ReactionStrength, personality.SocialBias
            }.Any(value => value is < 0.25f or > 3f) ||
            personality.ActivityDensity is not ("very_calm" or "calm" or "normal" or "active"))
        {
            throw new InvalidDataException("Personality requires schema_version 1, safe biases, and a valid activity_density.");
        }

        if (autonomy.SchemaVersion != 1 || autonomy.DecisionIntervalMin is < 0.1f or > 10 ||
            autonomy.DecisionIntervalMax < autonomy.DecisionIntervalMin ||
            autonomy.HistorySize is < 10 or > 100 || autonomy.FamilyPenaltyDuration <= 0 ||
            autonomy.RepetitionPenalty < 0 || autonomy.FamilyPenalty < 0 || autonomy.InterruptionCost < 0 ||
            autonomy.RandomTieRange is < 0 or > 0.15f || autonomy.Candidates.Count == 0 ||
            requiredDensities.Any(id => !autonomy.Densities.ContainsKey(id)) ||
            requiredContexts.Any(id => !autonomy.Contexts.ContainsKey(id)))
        {
            throw new InvalidDataException("Autonomy configuration contains an invalid interval, penalty, history, density, or context.");
        }

        if (validStates.Except(autonomy.InitialState.Keys).Any() ||
            autonomy.InitialState.Any(pair => !validStates.Contains(pair.Key) || !float.IsFinite(pair.Value) || pair.Value is < 0 or > 1) ||
            autonomy.StateRatesPerMinute.Any(pair => !validStates.Contains(pair.Key) || !float.IsFinite(pair.Value) || Math.Abs(pair.Value) > 1) ||
            autonomy.Densities.Values.Any(density => !float.IsFinite(density.Threshold) || density.Threshold is < 0 or > 5 ||
                !float.IsFinite(density.DecisionIntervalMultiplier) || density.DecisionIntervalMultiplier is < 0.25f or > 5 ||
                !float.IsFinite(density.DesireModifier) || Math.Abs(density.DesireModifier) > 5) ||
            autonomy.Contexts.Values.Any(context => !float.IsFinite(context.ThresholdModifier) ||
                Math.Abs(context.ThresholdModifier) > 5 || !float.IsFinite(context.DecisionIntervalMultiplier) ||
                context.DecisionIntervalMultiplier is < 0.25f or > 5 ||
                context.StateRatesPerMinute.Any(pair => !validStates.Contains(pair.Key) || !float.IsFinite(pair.Value) || Math.Abs(pair.Value) > 1) ||
                context.FamilyModifiers.Any(pair => !validFamilies.Contains(pair.Key) || !float.IsFinite(pair.Value)) ||
                context.BehaviourModifiers.Any(pair => !autonomy.Candidates.ContainsKey(pair.Key) || !float.IsFinite(pair.Value))))
        {
            throw new InvalidDataException("Autonomy configuration contains an unknown, missing, non-finite, or unsafe state/density/context value.");
        }

        var simulation = autonomy.EnvironmentSimulation;
        if (simulation.TargetIntervalMin <= 0 || simulation.TargetIntervalMax < simulation.TargetIntervalMin ||
            simulation.TargetDurationMin <= 0 || simulation.TargetDurationMax < simulation.TargetDurationMin ||
            simulation.TargetMoveIntervalMin <= 0 || simulation.TargetMoveIntervalMax < simulation.TargetMoveIntervalMin ||
            simulation.SuddenEventIntervalMin <= 0 || simulation.SuddenEventIntervalMax < simulation.SuddenEventIntervalMin ||
            simulation.PositiveEventIntervalMin <= 0 || simulation.PositiveEventIntervalMax < simulation.PositiveEventIntervalMin ||
            simulation.StimulationEventIntervalMin <= 0 ||
            simulation.StimulationEventIntervalMax < simulation.StimulationEventIntervalMin ||
            simulation.HorizontalRange <= 0 || simulation.VerticalRange <= 0)
        {
            throw new InvalidDataException("Environment simulation requires positive ordered timing ranges and target bounds.");
        }

        foreach (var (id, candidate) in autonomy.Candidates)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(candidate.DisplayName) ||
                !behaviours.Behaviours.ContainsKey(candidate.Behaviour) || !validFamilies.Contains(candidate.Family) ||
                candidate.CooldownMin < 0 || candidate.CooldownMax < candidate.CooldownMin ||
                candidate.NominalDuration <= 0 || candidate.StateInfluences.Values.Any(value => !float.IsFinite(value)) ||
                candidate.StateEffects.Values.Any(value => !float.IsFinite(value)) ||
                candidate.StateInfluences.Keys.Any(key => !validStates.Contains(key)) ||
                candidate.StateEffects.Keys.Any(key => !validStates.Contains(key)) ||
                !float.IsFinite(candidate.BaseDesire) || !float.IsFinite(candidate.TargetNoveltyInfluence) ||
                !float.IsFinite(candidate.TargetMovementInfluence) || !float.IsFinite(candidate.SuddenEventInfluence) ||
                !float.IsFinite(candidate.PositiveEventInfluence))
            {
                throw new InvalidDataException($"Autonomous candidate '{id}' is invalid or references an unknown behaviour.");
            }

            if (candidate.RequiresTarget != behaviours.Behaviours[candidate.Behaviour].TargetRequired)
            {
                throw new InvalidDataException(
                    $"Autonomous candidate '{id}' target requirement does not match behaviour '{candidate.Behaviour}'.");
            }
        }
    }

    private static void ValidateBehaviours(
        BehaviourLibrary library,
        ExpressionLibrary expressions,
        MotionPrimitiveLibrary primitives)
    {
        if (library.SchemaVersion != 1 || library.Behaviours.Count == 0)
        {
            throw new InvalidDataException("Behaviours require schema_version 1 and at least one behaviour.");
        }

        var validPriorities = new HashSet<string>(new[] { "ambient", "normal", "reaction" }, StringComparer.Ordinal);
        var validInterruptibility = new HashSet<string>(new[] { "fully", "soft", "protected" }, StringComparer.Ordinal);
        var validPhases = new HashSet<string>(new[] { "enter", "active", "recover" }, StringComparer.Ordinal);
        var validActions = new HashSet<string>(
            new[] { "expression", "motion", "arm", "blink", "attention", "secondary", "internal_target" },
            StringComparer.Ordinal);
        var validMotions = new HashSet<string>(new[]
        {
            "inspect", "head_tilt", "head_turn", "head_bob", "lean", "squash", "stretch", "bounce", "recoil", "settle"
        }, StringComparer.Ordinal);
        var validAttention = new HashSet<string>(new[] { "target", "away", "explore", "direction", "release" }, StringComparer.Ordinal);
        var validSecondary = new HashSet<string>(new[]
        {
            "perk", "droop", "forward", "asymmetry_left", "asymmetry_right", "bounce", "direct", "reset"
        }, StringComparer.Ordinal);
        var validInternalTargets = new HashSet<string>(
            new[] { "create", "move", "attach", "release" },
            StringComparer.Ordinal);
        var validTargetSources = new HashSet<string>(
            new[] { "environment", "imaginary", "self", "offscreen" },
            StringComparer.Ordinal);

        foreach (var (id, definition) in library.Behaviours)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(definition.DisplayName) ||
                !validPriorities.Contains(definition.Priority) ||
                !validInterruptibility.Contains(definition.Interruptibility) ||
                definition.ProtectedDuration < 0 ||
                definition.DurationScaleMin <= 0 || definition.DurationScaleMax < definition.DurationScaleMin ||
                definition.IntensityMin is < 0 or > 1 || definition.IntensityMax < definition.IntensityMin ||
                definition.IntensityMax > 1 || definition.Steps.Count == 0)
            {
                throw new InvalidDataException($"Behaviour '{id}' has invalid metadata, variation ranges, or no steps.");
            }

            if (definition.Interruptibility != "protected" && definition.ProtectedDuration > 0)
            {
                throw new InvalidDataException($"Behaviour '{id}' sets protected_duration without protected interruptibility.");
            }

            var sawRecover = false;
            foreach (var step in definition.Steps)
            {
                if (!validPhases.Contains(step.Phase) || step.DurationMin < 0 ||
                    step.DurationMax < step.DurationMin || step.Actions.Count == 0 ||
                    (sawRecover && step.Phase != "recover"))
                {
                    throw new InvalidDataException($"Behaviour '{id}' has an invalid phase order, duration, or empty action step.");
                }

                sawRecover |= step.Phase == "recover";
                foreach (var action in step.Actions)
                {
                    if (!validActions.Contains(action.Type) || action.Chance is < 0 or > 1 ||
                        action.Speed is <= 0 or > 4 || action.Intensity is < 0 or > 1 || action.Duration < 0 ||
                        action.Overshoot is < 0 or > 0.2f ||
                        action.Easing is not null && !IsValidEasing(action.Easing))
                    {
                        throw new InvalidDataException($"Behaviour '{id}' contains invalid action '{action.Type}:{action.Id}'.");
                    }

                    if (action.Type == "expression" && (!expressions.Expressions.ContainsKey(action.Id) || action.Value is < 0 or > 1) ||
                        action.Type == "motion" && !validMotions.Contains(action.Id) ||
                        action.Type == "arm" && !primitives.Primitives.ContainsKey(action.Id) ||
                        action.Type == "attention" && !validAttention.Contains(action.Id) ||
                        action.Type == "secondary" && !validSecondary.Contains(action.Id) ||
                        action.Type == "internal_target" && !validInternalTargets.Contains(action.Id) ||
                        action.Type == "blink" && action.Id is not ("normal" or "slow" or "double"))
                    {
                        throw new InvalidDataException($"Behaviour '{id}' references an unknown or invalid action '{action.Type}:{action.Id}'.");
                    }

                    if (action.Type == "secondary" && action.Id == "direct" && string.IsNullOrWhiteSpace(action.Role))
                    {
                        throw new InvalidDataException($"Behaviour '{id}' has a direct secondary pose without a semantic role.");
                    }

                    if (action.Type == "arm" &&
                        action.Role is not ("both" or "left_arm" or "right_arm" or "opposite" or "target_side"))
                    {
                        throw new InvalidDataException($"Behaviour '{id}' has an arm action with invalid role selector '{action.Role}'.");
                    }

                    if (action.Type == "internal_target" &&
                        (action.Id == "create" && !validTargetSources.Contains(action.Source) ||
                         action.Id == "attach" && string.IsNullOrWhiteSpace(action.Role) ||
                         action.Id is "create" or "move" && (Mathf.Abs(action.X) > 3 || Mathf.Abs(action.Y) > 3)))
                    {
                        throw new InvalidDataException(
                            $"Behaviour '{id}' has an invalid internal attention target action '{action.Id}'.");
                    }
                }
            }

            if (!sawRecover)
            {
                throw new InvalidDataException($"Behaviour '{id}' must include at least one recover step.");
            }
        }
    }

    private static void ValidatePrimitives(MotionPrimitiveLibrary library, CharacterManifest manifest)
    {
        var required = new[] { "armLift", "armSpread", "armTuck", "armReach", "armReset" };
        if (library.SchemaVersion != 1 || required.Any(id => !library.Primitives.ContainsKey(id)))
        {
            throw new InvalidDataException("Motion primitives require schema_version 1 and armLift, armSpread, armTuck, armReach, and armReset.");
        }

        foreach (var (id, primitive) in library.Primitives)
        {
            if (string.IsNullOrWhiteSpace(id) || primitive.Duration is <= 0 or > 5 ||
                !IsValidEasing(primitive.Easing) || primitive.Overshoot is < 0 or > 0.2f ||
                primitive.Poses.Count == 0)
            {
                throw new InvalidDataException($"Motion primitive '{id}' has invalid timing, easing, overshoot, or no semantic poses.");
            }

            foreach (var (role, pose) in primitive.Poses)
            {
                if (!manifest.SemanticRoles.ContainsKey(role) ||
                    pose.X is < -64 or > 64 || pose.Y is < -64 or > 64 ||
                    pose.Rotation is < -120 or > 120)
                {
                    throw new InvalidDataException($"Motion primitive '{id}' has an unsafe or unavailable semantic pose '{role}'.");
                }
            }
        }
    }

    private static bool IsValidEasing(string easing) => easing is
        "ease_in_out" or "ease_out" or "overshoot" or "damped_spring";

    private static void ValidateExpressions(ExpressionLibrary library)
    {
        if (library.SchemaVersion != 1 || library.Expressions.Count == 0)
        {
            throw new InvalidDataException("Expressions require schema_version 1 and at least one expression.");
        }

        foreach (var (channel, rule) in library.ChannelRules)
        {
            if (string.IsNullOrWhiteSpace(channel) || !float.IsFinite(rule.Minimum) ||
                !float.IsFinite(rule.Maximum) || rule.Maximum < rule.Minimum ||
                (rule.Blend != "additive" && rule.Blend != "override"))
            {
                throw new InvalidDataException($"Expression channel '{channel}' has an invalid range or blend rule.");
            }
        }

        foreach (var (channel, value) in library.BaseChannels)
        {
            ValidateExpressionChannel(library, "base pose", channel, value);
        }

        foreach (var (id, definition) in library.Expressions)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(definition.DisplayName) ||
                definition.EnterDuration < 0 || definition.ExitDuration < 0 ||
                definition.Priority is < 0 or > 1000)
            {
                throw new InvalidDataException($"Expression '{id}' has an invalid id, name, duration, or priority.");
            }

            foreach (var (channel, value) in definition.Channels)
            {
                ValidateExpressionChannel(library, $"expression '{id}'", channel, value);
            }

            if (definition.MouthShape is { } mouthShape && !library.MouthShapes.ContainsKey(mouthShape))
            {
                throw new InvalidDataException($"Expression '{id}' references unknown mouth shape '{mouthShape}'.");
            }
        }
    }

    private static void ValidateExpressionChannel(
        ExpressionLibrary library,
        string owner,
        string channel,
        float value)
    {
        if (!library.ChannelRules.TryGetValue(channel, out var rule))
        {
            throw new InvalidDataException($"The {owner} references unknown expression channel '{channel}'.");
        }

        if (!float.IsFinite(value) || value < rule.Minimum || value > rule.Maximum)
        {
            throw new InvalidDataException(
                $"The {owner} channel '{channel}' is outside its configured [{rule.Minimum}, {rule.Maximum}] range.");
        }
    }

    private static void ValidateRig(RigDefinition rig, string packageDirectory)
    {
        if (rig.SchemaVersion != 1 || rig.Nodes.Count == 0)
        {
            throw new InvalidDataException("Rig requires schema_version 1 and at least one node.");
        }

        var knownIds = new HashSet<string>(StringComparer.Ordinal);
        var roots = 0;
        foreach (var node in rig.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id) || !knownIds.Add(node.Id))
            {
                throw new InvalidDataException($"Rig contains an empty or duplicate node id: '{node.Id}'.");
            }

            if (node.Parent is null)
            {
                roots++;
            }
            else if (!knownIds.Contains(node.Parent))
            {
                throw new InvalidDataException(
                    $"Rig node '{node.Id}' references parent '{node.Parent}' before it is defined.");
            }

            if (node.Asset is not null)
            {
                var assetPath = CombineResourcePath(packageDirectory, node.Asset);
                if (!ResourceLoader.Exists(assetPath, "Texture2D"))
                {
                    throw new FileNotFoundException($"Rig texture resource not found for '{node.Id}': {assetPath}");
                }
            }
        }

        if (roots != 1)
        {
            throw new InvalidDataException($"Rig must contain exactly one root node; found {roots}.");
        }
    }

    private static void ValidateSemanticRoles(CharacterManifest manifest, RigDefinition rig)
    {
        var nodeIds = rig.Nodes.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var (role, nodeId) in manifest.SemanticRoles)
        {
            if (string.IsNullOrWhiteSpace(role) || string.IsNullOrWhiteSpace(nodeId) || !nodeIds.Contains(nodeId))
            {
                throw new InvalidDataException($"Semantic role '{role}' references unknown rig node '{nodeId}'.");
            }
        }
    }

    private static void ValidateEyeAttention(EyeAttentionConfiguration configuration)
    {
        var eyes = configuration.EyeTracking;
        var head = configuration.HeadTracking;
        var blink = configuration.Blink;
        var attention = configuration.Attention;
        var drift = configuration.IdleDrift;

        if (eyes.PupilHorizontalLimit < 0 || eyes.PupilVerticalLimit < 0 ||
            eyes.LookSpeed <= 0 || eyes.GlanceSpeed <= 0 || eyes.GlanceThreshold < 0)
        {
            throw new InvalidDataException("Eye tracking limits must be non-negative and speeds must be positive.");
        }

        if (head.HorizontalPositionLimit < 0 || head.VerticalPositionLimit < 0 ||
            head.HorizontalRotationLimit < 0 || head.FollowDelay < 0 || head.FollowSpeed <= 0 ||
            head.FollowStrength is < 0 or > 1 || head.DeadZone < 0 ||
            head.RecruitmentThreshold is < 0 or >= 1)
        {
            throw new InvalidDataException("Head tracking configuration contains an invalid limit, delay, speed, or normalized factor.");
        }

        if (blink.IntervalMin <= 0 || blink.IntervalMax < blink.IntervalMin ||
            blink.CloseDuration <= 0 || blink.HoldDuration < 0 || blink.OpenDuration <= 0 ||
            blink.DoubleBlinkGap < 0)
        {
            throw new InvalidDataException("Blink configuration requires valid positive durations and an ordered interval range.");
        }

        if (attention.NormalizationDistanceX <= 0 || attention.NormalizationDistanceY <= 0 ||
            attention.PersistenceDuration < 0 || attention.HeadReleaseDelay < 0 || attention.ReturnSpeed <= 0)
        {
            throw new InvalidDataException("Attention mapping distances and return speed must be positive; persistence delays cannot be negative.");
        }

        if (drift.Amplitude < 0 || drift.Speed <= 0 || drift.PauseMin < 0 || drift.PauseMax < drift.PauseMin)
        {
            throw new InvalidDataException("Idle pupil drift requires non-negative amplitude/pauses, positive speed, and an ordered pause range.");
        }
    }

    private static void ValidateCoreMotion(CoreMotionConfiguration motion, BreathingConfiguration breathing)
    {
        if (motion.HeadTiltMax is < 0 or > 30 || motion.BodyLeanMax is < 0 or > 20 ||
            motion.BodyLeanDistance < 0 || motion.SquashMax is < 0 or > 0.3f ||
            motion.StretchMax is < 0 or > 0.3f || motion.BounceHeight < 0 ||
            motion.RecoilStrength < 0 || motion.GroundingPivotY < 0 ||
            motion.InspectInterestDelay < 0 || motion.InspectTiltDuration <= 0 ||
            motion.InspectLeanDuration <= 0 || motion.InspectReleaseDelay < 0 ||
            motion.SettleDuration <= 0)
        {
            throw new InvalidDataException("Core motion configuration contains an unsafe limit or invalid duration.");
        }

        if (breathing.Amplitude is < 0 or > 0.05f || breathing.VerticalOffset < 0 ||
            breathing.CycleMin <= 0 || breathing.CycleMax < breathing.CycleMin ||
            breathing.PauseMax < 0)
        {
            throw new InvalidDataException("Breathing configuration requires subtle amplitude, positive cycles, and a non-negative pause.");
        }
    }

    private static void ValidateSecondaryMotion(SecondaryMotionConfiguration configuration, RigDefinition rig)
    {
        if (configuration.FixedStep is < 0.001f or > 0.05f ||
            configuration.MaxDelta < configuration.FixedStep || configuration.MaxDelta > 0.1f ||
            configuration.TeleportDistance <= 0 || configuration.TeleportRotation <= 0)
        {
            throw new InvalidDataException("Secondary motion requires a safe fixed step, delta clamp, and positive teleport limits.");
        }

        var nodeIds = rig.Nodes.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var (role, component) in configuration.Components)
        {
            if (string.IsNullOrWhiteSpace(role) || string.IsNullOrWhiteSpace(component.SourceRole))
            {
                throw new InvalidDataException("Secondary motion component roles and source roles cannot be empty.");
            }

            ValidateSecondaryStage(component, $"role '{role}'");
            if (component.PoseStiffness is <= 0 or > 300 || component.PoseDamping is < 0 or > 60 ||
                Mathf.Abs(component.PerkRotation) > component.MaxRotation ||
                Mathf.Abs(component.DroopRotation) > component.MaxRotation ||
                Mathf.Abs(component.ForwardRotation) > component.MaxRotation ||
                Mathf.Abs(component.AsymmetryRotation) > component.MaxRotation ||
                component.BounceImpulse is < 0 or > 240)
            {
                throw new InvalidDataException(
                    $"Secondary motion role '{role}' contains an unsafe direct-pose spring, pose, or impulse.");
            }

            var descendantIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var descendant in component.Descendants)
            {
                if (string.IsNullOrWhiteSpace(descendant.Node) || !nodeIds.Contains(descendant.Node) ||
                    !descendantIds.Add(descendant.Node))
                {
                    throw new InvalidDataException(
                        $"Secondary motion role '{role}' references an unknown or duplicate descendant node '{descendant.Node}'.");
                }

                ValidateSecondaryStage(descendant, $"node '{descendant.Node}'");
            }
        }
    }

    private static void ValidateSecondaryStage(SecondaryMotionStageConfiguration stage, string description)
    {
        if (stage.Stiffness is <= 0 or > 300 || stage.Damping is < 0 or > 60 ||
            stage.ResponseStrength is < 0 or > 3 || stage.MaxRotation is <= 0 or > 60 ||
            stage.MotionThreshold < 0 || stage.PositionThreshold < 0 ||
            Mathf.Abs(stage.RotationResponse) > 4 || Mathf.Abs(stage.HorizontalResponse) > 2 ||
            Mathf.Abs(stage.VerticalResponse) > 2 || stage.MaxInput is <= 0 or > 30 ||
            stage.PoseInfluence is < 0 or > 2)
        {
            throw new InvalidDataException($"Secondary motion {description} contains an unsafe spring, response, threshold, or limit.");
        }
    }

    public static string CombineResourcePath(string basePath, string relativePath) =>
        $"{basePath.TrimEnd('/')}/{relativePath.TrimStart('/')}";
}
