using DesktopBuddy.Autonomy;
using Godot;

namespace DesktopBuddy.CharacterLab;

public partial class CharacterLab
{
    private BehaviourBrain _brain = null!;
    private Label _brainStateReadout = null!;
    private Label _brainCandidatesReadout = null!;
    private Label _brainLogReadout = null!;
    private Label _brainMetricsReadout = null!;
    private Label _brainSimulationStatus = null!;
    private SpinBox _brainSeed = null!;
    private int _brainSimulationMinutes = 5;
    private float _brainSimulationRemaining;
    private float _brainUiTimer;

    private Control BuildBrainInspector()
    {
        var panel = MakePanel(PanelBackground, 12);
        var margin = MakeMargin(16);
        panel.AddChild(margin);
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 8);
        margin.AddChild(stack);

        stack.AddChild(MakeLabel("AUTONOMOUS BRAIN", 11, Accent));
        var enabled = new CheckButton
        {
            Text = "Autonomous Brain ON/OFF",
            ButtonPressed = _brain.Enabled
        };
        enabled.Toggled += value => _brain.Enabled = value;
        stack.AddChild(enabled);

        var contextRow = new HBoxContainer();
        contextRow.AddThemeConstantOverride("separation", 8);
        var contextLabel = MakeLabel("Context", 11, TextMuted);
        contextLabel.CustomMinimumSize = new Vector2(72, 0);
        contextRow.AddChild(contextLabel);
        var context = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var label in new[]
        {
            "Ambient", "Focused Environment", "Active Gameplay", "Media Watching", "Sleep / Night"
        })
        {
            context.AddItem(label);
        }
        context.Select((int)_brain.Context);
        context.ItemSelected += index => SetSharedContext((BehaviourContextMode)index);
        contextRow.AddChild(context);
        stack.AddChild(contextRow);

        var densityRow = new HBoxContainer();
        densityRow.AddThemeConstantOverride("separation", 8);
        var densityLabel = MakeLabel("Density", 11, TextMuted);
        densityLabel.CustomMinimumSize = new Vector2(72, 0);
        densityRow.AddChild(densityLabel);
        var density = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var label in new[] { "Very Calm", "Calm", "Normal", "Active" })
        {
            density.AddItem(label);
        }
        density.Select((int)_brain.Density);
        density.ItemSelected += index => SetSharedDensity((ActivityDensity)index);
        densityRow.AddChild(density);
        stack.AddChild(densityRow);

        var automaticEvents = new CheckButton
        {
            Text = "Automated Simulated Events",
            ButtonPressed = _simulatedTarget.AutomaticSimulation
        };
        automaticEvents.Toggled += value => _simulatedTarget.AutomaticSimulation = value;
        stack.AddChild(automaticEvents);

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("FIXED RANDOM SEED", 10, Accent));
        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", 6);
        _brainSeed = new SpinBox
        {
            MinValue = 1,
            MaxValue = int.MaxValue,
            Step = 1,
            Value = _brain.Seed,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        seedRow.AddChild(_brainSeed);
        seedRow.AddChild(MakeButton("Apply", () => _brain.Reset((ulong)_brainSeed.Value)));
        stack.AddChild(seedRow);

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("MANUAL ENVIRONMENT EVENTS", 10, Accent));
        var eventButtons = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        eventButtons.AddThemeConstantOverride("h_separation", 6);
        eventButtons.AddThemeConstantOverride("v_separation", 6);
        eventButtons.AddChild(MakeButton("Target Appeared", () =>
            _simulatedTarget.Trigger(SimulatedEnvironmentEventType.InterestingTargetAppeared)));
        eventButtons.AddChild(MakeButton("Target Moved", () =>
            _simulatedTarget.Trigger(SimulatedEnvironmentEventType.TargetMoved)));
        eventButtons.AddChild(MakeButton("Target Disappeared", () =>
            _simulatedTarget.Trigger(SimulatedEnvironmentEventType.TargetDisappeared)));
        eventButtons.AddChild(MakeButton("Sudden Event", () =>
            _simulatedTarget.Trigger(SimulatedEnvironmentEventType.SuddenEvent)));
        eventButtons.AddChild(MakeButton("Positive Event", () =>
            _simulatedTarget.Trigger(SimulatedEnvironmentEventType.PositiveEvent, 0.8f)));
        eventButtons.AddChild(MakeButton("Stimulation High", () =>
            _simulatedTarget.Trigger(SimulatedEnvironmentEventType.StimulationChanged, 0.78f)));
        stack.AddChild(eventButtons);

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("AUTONOMOUS TEST MODE", 10, Accent));
        var duration = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var label in new[] { "5 minutes", "15 minutes", "30 minutes" })
        {
            duration.AddItem(label);
        }
        duration.ItemSelected += index => _brainSimulationMinutes = new[] { 5, 15, 30 }[(int)index];
        stack.AddChild(duration);
        stack.AddChild(MakeButton("Run Autonomous Simulation", StartAutonomousSimulation));
        _brainSimulationStatus = MakeLabel("Not running", 10, TextMuted);
        stack.AddChild(_brainSimulationStatus);

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("CURRENT STATE", 10, Accent));
        _brainStateReadout = MakeLabel(string.Empty, 10, TextMuted);
        stack.AddChild(_brainStateReadout);

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("CANDIDATE UTILITIES", 10, Accent));
        _brainCandidatesReadout = MakeLabel(string.Empty, 10, TextMuted);
        _brainCandidatesReadout.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(_brainCandidatesReadout);

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("SIMULATION METRICS", 10, Accent));
        _brainMetricsReadout = MakeLabel(string.Empty, 10, TextMuted);
        _brainMetricsReadout.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(_brainMetricsReadout);

        stack.AddChild(MakeSeparator());
        stack.AddChild(MakeLabel("DECISION LOG", 10, Accent));
        _brainLogReadout = MakeLabel(string.Empty, 9, TextMuted);
        _brainLogReadout.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        stack.AddChild(_brainLogReadout);
        return panel;
    }

    private void SetSharedContext(BehaviourContextMode context)
    {
        _brain.Context = context;
        _desktopSettings.Context = context;
        _desktopSettings.Save();
    }

    private void SetSharedDensity(ActivityDensity density)
    {
        _brain.Density = density;
        _desktopSettings.Density = density;
        _desktopSettings.Save();
    }

    private void StartAutonomousSimulation()
    {
        _brain.ResetMetrics();
        _brain.Enabled = true;
        _simulatedTarget.AutomaticSimulation = true;
        _brainSimulationRemaining = _brainSimulationMinutes * 60;
        _brainSimulationStatus.Text = $"Running {_brainSimulationMinutes}-minute real-time simulation";
    }

    private void UpdateBrainReadout(float delta)
    {
        if (_brain is null)
        {
            return;
        }

        if (_brainSimulationRemaining > 0)
        {
            _brainSimulationRemaining = Mathf.Max(0, _brainSimulationRemaining - delta);
            if (_brainSimulationStatus is not null && IsInstanceValid(_brainSimulationStatus))
            {
                _brainSimulationStatus.Text = _brainSimulationRemaining > 0
                    ? $"Running — {TimeSpan.FromSeconds(_brainSimulationRemaining):mm\\:ss} remaining"
                    : "Simulation complete — Brain remains autonomous";
            }
        }

        _brainUiTimer -= delta;
        if (_brainUiTimer > 0 || _brainStateReadout is null || !IsInstanceValid(_brainStateReadout))
        {
            return;
        }
        _brainUiTimer = 0.25f;

        var snapshot = _brain.DebugSnapshot;
        var state = snapshot.State;
        _brainStateReadout.Text =
            $"Brain       {(snapshot.Enabled ? "ON" : "OFF")}\n" +
            $"Activity    {snapshot.CurrentActivity}\n" +
            $"Context     {FormatContext(snapshot.Context)}\n" +
            $"Density     {FormatDensity(snapshot.Density)}\n" +
            $"Target      {snapshot.CurrentTarget}\n" +
            $"Self-ent.   {snapshot.SelfEntertainmentFamilyUtility:0.00} family utility\n" +
            $"Last self   {(snapshot.TimeSinceLastSelfEntertainment < 0 ? "never" : $"{snapshot.TimeSinceLastSelfEntertainment:0}s ago")}\n\n" +
            $"Energy          {state.Energy:0.00}\n" +
            $"Curiosity       {state.Curiosity:0.00}\n" +
            $"Contentment     {state.Contentment:0.00}\n" +
            $"Excitement      {state.Excitement:0.00}\n" +
            $"Sleepiness      {state.Sleepiness:0.00}\n" +
            $"Focus           {state.Focus:0.00}\n" +
            $"Playfulness     {state.Playfulness:0.00}\n" +
            $"Social Interest {state.SocialInterest:0.00}\n\n" +
            $"Stimulation     {state.Stimulation:0.00}\n" +
            $"Engagement      {state.Engagement:0.00}\n" +
            $"Restlessness    {state.Restlessness:0.00}";

        _brainCandidatesReadout.Text = snapshot.Candidates.Count == 0
            ? "Waiting for first evaluation..."
            : string.Join('\n', snapshot.Candidates
                .OrderByDescending(candidate => candidate.Utility)
                .Select(candidate =>
                    $"{(candidate.Selected ? "▶" : " ")} {candidate.DisplayName,-13} {candidate.Utility,6:0.00}" +
                    (candidate.CooldownRemaining > 0 ? $"  cd {candidate.CooldownRemaining:0}s" : string.Empty)));

        var metrics = snapshot.Metrics;
        var byType = metrics.BehavioursByType.Count == 0
            ? "none"
            : string.Join(", ", metrics.BehavioursByType.OrderBy(pair => pair.Key)
                .Select(pair => $"{pair.Key} {pair.Value}"));
        var byFamily = metrics.FamilyCounts.Count == 0
            ? "none"
            : string.Join(", ", metrics.FamilyCounts.OrderBy(pair => pair.Key)
                .Select(pair => $"{pair.Key} {pair.Value}"));
        _brainMetricsReadout.Text =
            $"Elapsed               {TimeSpan.FromSeconds(metrics.Elapsed):hh\\:mm\\:ss}\n" +
            $"Behaviours selected   {metrics.BehavioursSelected}\n" +
            $"Idle decisions        {metrics.IdleDecisions} / {metrics.Evaluations}\n" +
            $"Average quiet interval {metrics.AverageQuietInterval:0.0}s\n" +
            $"Longest quiet interval {metrics.LongestQuietInterval:0.0}s\n" +
            $"Consecutive repeats    {metrics.ConsecutiveBehaviourRepeats}\n" +
            $"Repeated families      {metrics.RepeatedFamilySelections}\n" +
            $"By type: {byType}\nBy family: {byFamily}";
        _brainLogReadout.Text = snapshot.DecisionLog.Count == 0
            ? "Waiting for first evaluation..."
            : string.Join("\n\n", snapshot.DecisionLog.Take(3));
    }

    private async void RunCommandLineAutonomousTest(string argument)
    {
        if (!int.TryParse(argument[(argument.IndexOf('=') + 1)..], out var minutes) || minutes is < 1 or > 180)
        {
            GD.PushError($"Invalid autonomous test duration '{argument}'. Expected 1-180 minutes.");
            GetTree().Quit(1);
            return;
        }

        _inspectorTabs.CurrentTab = 6;
        _overlay.Visible = false;
        _attentionOverlay.ShowDebug = false;
        _brain.ResetMetrics();
        _brain.Enabled = true;
        _simulatedTarget.AutomaticSimulation = true;
        var totalSeconds = minutes * 60;
        for (var elapsed = 0; elapsed < totalSeconds; elapsed++)
        {
            await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
            if ((elapsed + 1) % 300 == 0 || elapsed + 1 == totalSeconds)
            {
                var progress = _brain.Metrics;
                GD.Print(
                    $"BUDDY_AUTONOMOUS_PROGRESS elapsed={elapsed + 1}s selected={progress.BehavioursSelected} " +
                    $"avg_quiet={progress.AverageQuietInterval:0.0}s longest_quiet={progress.LongestQuietInterval:0.0}s " +
                    $"repeats={progress.ConsecutiveBehaviourRepeats}");
            }
        }

        var metrics = _brain.Metrics;
        GD.Print(
            $"BUDDY_AUTONOMOUS_RUN_OK duration={minutes}m selected={metrics.BehavioursSelected} " +
            $"avg_quiet={metrics.AverageQuietInterval:0.0}s longest_quiet={metrics.LongestQuietInterval:0.0}s " +
            $"consecutive_repeats={metrics.ConsecutiveBehaviourRepeats} family_repeats={metrics.RepeatedFamilySelections} " +
            $"types={string.Join(',', metrics.BehavioursByType.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{pair.Value}"))}");
        GetTree().Quit();
    }

    private async void CaptureBrainPreview()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _inspectorTabs.CurrentTab = 6;
        _overlay.Visible = false;
        _attentionOverlay.ShowDebug = false;
        _brain.EvaluateNow();
        await ToSignal(GetTree().CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        SaveViewportCapture("res://artifacts/milestone8-brain.png");
        GD.Print("BUDDY_BRAIN_CAPTURE_OK file=artifacts/milestone8-brain.png");
        GetTree().Quit();
    }

    private static int ValidateAutonomy(
        CharacterPackages.LoadedCharacterPackage package,
        BehaviourBrain runtimeBrain,
        SimulatedEnvironmentSource runtimeEnvironment)
    {
        var configuration = package.Autonomy
            ?? throw new InvalidOperationException("Autonomy configuration did not load with the package.");
        var personality = package.Personality
            ?? throw new InvalidOperationException("Personality configuration did not load with the package.");
        var checks = 0;

        Require(configuration.Candidates.Keys.Order().SequenceEqual(new[]
        {
            "amused", "double_take", "happy_bounce", "inspect", "look_around",
            "microsleep", "notice", "startled", "stretch", "yawn", "invisible_dot",
            "tiny_dance", "inspect_own_hand", "play_with_antenna", "watch_offscreen",
            "quiet_daydream"
        }.Order()), "The autonomous pool does not contain the complete Milestones 8-9 candidate set.");
        var selfEntertainment = configuration.Candidates
            .Where(pair => pair.Value.Family == "self_entertainment")
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        Require(selfEntertainment.Keys.Order().SequenceEqual(new[]
                {
                    "invisible_dot", "tiny_dance", "inspect_own_hand", "play_with_antenna",
                    "watch_offscreen", "quiet_daydream"
                }.Order()) &&
                selfEntertainment.Values.All(candidate => candidate.CooldownMin > 0) &&
                selfEntertainment["invisible_dot"].CooldownMin >= 600,
            "Self-entertainment activities or their package-owned cooldown philosophy are incomplete.");
        Require(personality.CuriosityBias == 1.3f && personality.PlayfulnessBias == 1.15f &&
                personality.RestBias == 1f && personality.ReactionStrength == 1f &&
                personality.SocialBias == 0.9f && personality.ActivityDensity == "calm",
            "Buddy #1 personality biases or default Calm density do not match the milestone configuration.");
        checks += 3;

        var forbidden = new[] { "ask_user", "ignored", "guilt", "punish", "complain", "sad_because" };
        Require(configuration.Candidates.Keys.All(id => forbidden.All(term => !id.Contains(term, StringComparison.OrdinalIgnoreCase))),
            "The autonomous pool contains a prohibited dependency or guilt behaviour.");
        checks++;

        var lowStimulationSource = new SimulatedEnvironmentSource(configuration.EnvironmentSimulation, 44119)
        {
            AutomaticSimulation = false,
            ReferencePosition = new Vector2(640, 400)
        };
        var lowStimulationBrain = new BehaviourBrain(configuration, personality, lowStimulationSource, seed: 44119)
        {
            Density = ActivityDensity.Active
        };
        lowStimulationBrain.EvaluateNow();
        var lowStimulationSnapshot = lowStimulationBrain.DebugSnapshot;
        GD.Print(
            $"BUDDY_SELF_ENTERTAINMENT_PROBE selected={lowStimulationSnapshot.SelectedBehaviour} " +
            $"top={string.Join(',', lowStimulationSnapshot.Candidates.OrderByDescending(candidate => candidate.Utility).Take(6).Select(candidate => $"{candidate.Id}:{candidate.Utility:0.00}"))}");
        Require(lowStimulationBrain.History.LastOrDefault()?.Family == "self_entertainment",
            "Low stimulation and sufficient energy did not lead Buddy to self-entertain.");
        lowStimulationBrain.Free();
        lowStimulationSource.Free();
        checks++;

        var eventSource = new SimulatedEnvironmentSource(configuration.EnvironmentSimulation, 18427)
        {
            AutomaticSimulation = true,
            ReferencePosition = new Vector2(640, 400)
        };
        var brain = new BehaviourBrain(configuration, personality, eventSource, seed: 18427)
        {
            Density = ActivityDensity.Normal
        };
        eventSource.Trigger(SimulatedEnvironmentEventType.SuddenEvent);
        brain.EvaluateNow();
        Require(brain.History.LastOrDefault()?.Behaviour == "startled",
            "A strong sudden event did not make Startled the dominant utility candidate.");
        brain.EvaluateNow();
        var startledAfterUse = brain.DebugSnapshot.Candidates.First(candidate => candidate.Id == "startled");
        Require(!startledAfterUse.Available && startledAfterUse.CooldownRemaining > 0,
            "Startled cooldown did not suppress immediate reselection.");
        checks += 2;

        const int steps = 40000;
        for (var step = 0; step < steps; step++)
        {
            if (step == 9000)
            {
                brain.Context = BehaviourContextMode.SleepNight;
            }
            else if (step == 19000)
            {
                brain.Context = BehaviourContextMode.MediaWatching;
            }
            else if (step == 28000)
            {
                brain.Context = BehaviourContextMode.Ambient;
            }
            if (step % 1200 == 100)
            {
                eventSource.Trigger(SimulatedEnvironmentEventType.SuddenEvent);
            }
            if (step % 650 == 200)
            {
                eventSource.Trigger(SimulatedEnvironmentEventType.PositiveEvent, 0.85f);
            }
            eventSource.Advance(0.5f);
            brain.Advance(0.5f);
            Require(brain.StateIsFiniteAndBounded(), $"Accelerated Brain state became invalid at stress step {step}.");
        }

        var metrics = brain.Metrics;
        Require(metrics.Evaluations > 5000 && metrics.IdleDecisions > metrics.Evaluations * 0.65,
            "Utility thresholds did not preserve frequent do-nothing decisions in accelerated simulation.");
        Require(metrics.ConsecutiveBehaviourRepeats == 0,
            "Recent-history and cooldown suppression allowed an obvious consecutive behaviour repeat.");
        var milestone8Candidates = new[]
        {
            "amused", "double_take", "happy_bounce", "inspect", "look_around",
            "microsleep", "notice", "startled", "stretch", "yawn"
        };
        var missingCandidates = milestone8Candidates
            .Where(id => !metrics.BehavioursByType.ContainsKey(id))
            .Order()
            .ToArray();
        Require(missingCandidates.Length == 0,
            $"A permanent penalty starved established autonomous candidate(s): {string.Join(", ", missingCandidates)}. " +
            $"Counts: {string.Join(", ", metrics.BehavioursByType.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}"))}");
        Require(selfEntertainment.Keys.Count(id => metrics.BehavioursByType.ContainsKey(id)) >= 4 &&
                FamilyCount(metrics, "self_entertainment") > 0 &&
                brain.TimeSinceLastSelfEntertainment >= 0,
            "The multi-hour stress profile did not produce broad self-entertainment coverage or retain its last-family timestamp.");
        Require(brain.History.Count <= configuration.HistorySize && brain.History.Count == 10,
            "Recent noticeable behaviour history did not retain exactly the configured last ten entries.");
        checks += 5;
        GD.Print(
            $"BUDDY_BRAIN_STRESS_OK simulated={metrics.Elapsed:0}s evaluations={metrics.Evaluations} " +
            $"idle={metrics.IdleDecisions} selected={metrics.BehavioursSelected} " +
            $"consecutive_repeats={metrics.ConsecutiveBehaviourRepeats} " +
            $"types={string.Join(',', metrics.BehavioursByType.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{pair.Value}"))}");

        var first = RunDeterministicLogicSample(configuration, personality, 77123);
        var second = RunDeterministicLogicSample(configuration, personality, 77123);
        Require(first.BehavioursByType.OrderBy(pair => pair.Key).SequenceEqual(
                second.BehavioursByType.OrderBy(pair => pair.Key)) &&
                first.IdleDecisions == second.IdleDecisions && first.Evaluations == second.Evaluations,
            "The same fixed seed and starting conditions did not reproduce autonomous choices.");
        checks++;

        var ambient = RunProfileLogicSample(
            configuration, personality, 92531, BehaviourContextMode.Ambient, ActivityDensity.Normal);
        var focused = RunProfileLogicSample(
            configuration, personality, 92531, BehaviourContextMode.FocusedEnvironment, ActivityDensity.Normal);
        var gameplay = RunProfileLogicSample(
            configuration, personality, 92531, BehaviourContextMode.ActiveGameplay, ActivityDensity.Normal);
        var media = RunProfileLogicSample(
            configuration, personality, 92531, BehaviourContextMode.MediaWatching, ActivityDensity.Normal);
        var night = RunProfileLogicSample(
            configuration, personality, 92531, BehaviourContextMode.SleepNight, ActivityDensity.Normal);
        var ambientAttention = FamilyCount(ambient, "attention") + FamilyCount(ambient, "exploration");
        var mediaAttention = FamilyCount(media, "attention") + FamilyCount(media, "exploration");
        Require(focused.BehavioursSelected < ambient.BehavioursSelected &&
                gameplay.BehavioursSelected < focused.BehavioursSelected,
            $"Quiet contexts did not reduce activity density: ambient={ambient.BehavioursSelected}, " +
            $"focused={focused.BehavioursSelected}, gameplay={gameplay.BehavioursSelected}.");
        Require(mediaAttention > ambientAttention,
            $"Media Watching did not increase attention persistence: ambient={ambientAttention}, media={mediaAttention}.");
        Require(FamilyCount(night, "rest") > FamilyCount(ambient, "rest"),
            $"Sleep / Night did not increase rest choices: ambient={FamilyCount(ambient, "rest")}, " +
            $"night={FamilyCount(night, "rest")}.");
        var elaborateSelfEntertainment = new[]
        {
            "invisible_dot", "tiny_dance", "inspect_own_hand", "play_with_antenna"
        };
        var ambientElaborate = elaborateSelfEntertainment.Sum(id => BehaviourCount(ambient, id));
        var gameplayElaborate = elaborateSelfEntertainment.Sum(id => BehaviourCount(gameplay, id));
        Require(gameplayElaborate == 0 && ambientElaborate > gameplayElaborate,
            $"Active Gameplay did not strongly suppress elaborate self-entertainment: " +
            $"ambient={ambientElaborate}, gameplay={gameplayElaborate}.");
        Require(BehaviourCount(media, "watch_offscreen") > BehaviourCount(ambient, "watch_offscreen") &&
                BehaviourCount(night, "quiet_daydream") > BehaviourCount(ambient, "quiet_daydream"),
            "Media and Sleep / Night contexts did not prefer their configured quiet self-entertainment.");
        checks += 5;

        var cooldownSource = new SimulatedEnvironmentSource(configuration.EnvironmentSimulation, 68117)
        {
            AutomaticSimulation = false,
            ReferencePosition = new Vector2(640, 400)
        };
        var cooldownBrain = new BehaviourBrain(configuration, personality, cooldownSource, seed: 68117)
        {
            Context = BehaviourContextMode.Ambient,
            Density = ActivityDensity.Active
        };
        string? selectedSelfEntertainment = null;
        for (var step = 0; step < 12000 && selectedSelfEntertainment is null; step++)
        {
            cooldownBrain.Advance(0.5f);
            selectedSelfEntertainment = cooldownBrain.History.LastOrDefault()?.Family == "self_entertainment"
                ? cooldownBrain.History.Last().Behaviour
                : null;
        }
        Require(selectedSelfEntertainment is not null,
            "A deterministic active-density sample never selected self-entertainment.");
        cooldownBrain.EvaluateNow();
        var selectedCooldown = cooldownBrain.DebugSnapshot.Candidates
            .First(candidate => candidate.Id == selectedSelfEntertainment);
        var familyPeer = cooldownBrain.DebugSnapshot.Candidates
            .First(candidate => candidate.Family == "self_entertainment" &&
                candidate.Id != selectedSelfEntertainment && candidate.Available);
        Require(!selectedCooldown.Available && selectedCooldown.CooldownRemaining > 0,
            "A self-entertainment activity did not obey its configured cooldown.");
        Require(familyPeer.Reasons.Any(reason => reason.Contains("family recent", StringComparison.Ordinal)) &&
                cooldownBrain.DebugSnapshot.TimeSinceLastSelfEntertainment >= 0 &&
                cooldownBrain.DebugSnapshot.SelfEntertainmentFamilyUtility > -1000,
            "Self-entertainment family repetition pressure or diagnostics were not exposed.");
        cooldownBrain.Free();
        cooldownSource.Free();
        checks += 3;

        var veryCalm = RunProfileLogicSample(
            configuration, personality, 31977, BehaviourContextMode.Ambient, ActivityDensity.VeryCalm);
        var calm = RunProfileLogicSample(
            configuration, personality, 31977, BehaviourContextMode.Ambient, ActivityDensity.Calm);
        var normal = RunProfileLogicSample(
            configuration, personality, 31977, BehaviourContextMode.Ambient, ActivityDensity.Normal);
        var active = RunProfileLogicSample(
            configuration, personality, 31977, BehaviourContextMode.Ambient, ActivityDensity.Active);
        Require(veryCalm.BehavioursSelected < calm.BehavioursSelected &&
                calm.BehavioursSelected < normal.BehavioursSelected &&
                normal.BehavioursSelected < active.BehavioursSelected,
            $"Activity-density ordering was not monotonic: very_calm={veryCalm.BehavioursSelected}, " +
            $"calm={calm.BehavioursSelected}, normal={normal.BehavioursSelected}, active={active.BehavioursSelected}.");
        GD.Print(
            $"BUDDY_BRAIN_PROFILES_OK contexts=ambient:{ambient.BehavioursSelected},focused:{focused.BehavioursSelected}," +
            $"gameplay:{gameplay.BehavioursSelected},media_attention:{mediaAttention},night_rest:{FamilyCount(night, "rest")} " +
            $"densities=very_calm:{veryCalm.BehavioursSelected},calm:{calm.BehavioursSelected}," +
            $"normal:{normal.BehavioursSelected},active:{active.BehavioursSelected}");
        checks++;

        brain.Free();
        eventSource.Free();
        return checks;
    }

    private static AutonomyMetricsSnapshot RunDeterministicLogicSample(
        AutonomyConfiguration configuration,
        PersonalityConfiguration personality,
        ulong seed)
    {
        var source = new SimulatedEnvironmentSource(configuration.EnvironmentSimulation, seed)
        {
            AutomaticSimulation = true,
            ReferencePosition = new Vector2(640, 400)
        };
        var brain = new BehaviourBrain(configuration, personality, source, seed: seed)
        {
            Density = ActivityDensity.Normal
        };
        for (var step = 0; step < 6000; step++)
        {
            if (step % 900 == 125)
            {
                source.Trigger(SimulatedEnvironmentEventType.PositiveEvent, 0.8f);
            }
            if (step % 1400 == 275)
            {
                source.Trigger(SimulatedEnvironmentEventType.SuddenEvent);
            }
            source.Advance(0.5f);
            brain.Advance(0.5f);
        }
        var metrics = brain.Metrics;
        brain.Free();
        source.Free();
        return metrics;
    }

    private static AutonomyMetricsSnapshot RunProfileLogicSample(
        AutonomyConfiguration configuration,
        PersonalityConfiguration personality,
        ulong seed,
        BehaviourContextMode context,
        ActivityDensity density)
    {
        var source = new SimulatedEnvironmentSource(configuration.EnvironmentSimulation, seed)
        {
            AutomaticSimulation = true,
            ReferencePosition = new Vector2(640, 400)
        };
        var brain = new BehaviourBrain(configuration, personality, source, seed: seed)
        {
            Context = context,
            Density = density
        };
        for (var step = 0; step < 7200; step++)
        {
            source.Advance(0.5f);
            brain.Advance(0.5f);
        }
        var metrics = brain.Metrics;
        brain.Free();
        source.Free();
        return metrics;
    }

    private static int FamilyCount(AutonomyMetricsSnapshot metrics, string family) =>
        metrics.FamilyCounts.GetValueOrDefault(family);

    private static int BehaviourCount(AutonomyMetricsSnapshot metrics, string behaviour) =>
        metrics.BehavioursByType.GetValueOrDefault(behaviour);

    private static string FormatContext(BehaviourContextMode context) => context switch
    {
        BehaviourContextMode.FocusedEnvironment => "Focused Environment",
        BehaviourContextMode.ActiveGameplay => "Active Gameplay",
        BehaviourContextMode.MediaWatching => "Media Watching",
        BehaviourContextMode.SleepNight => "Sleep / Night",
        _ => "Ambient"
    };

    private static string FormatDensity(ActivityDensity density) => density switch
    {
        ActivityDensity.VeryCalm => "Very Calm",
        ActivityDensity.Calm => "Calm",
        ActivityDensity.Active => "Active",
        _ => "Normal"
    };
}
