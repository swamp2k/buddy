# Milestone 8 manual tests

## Character Lab Brain tab

Run the .NET/Mono editor build and open the **Brain** tab. Autonomous Brain and Automated Simulated Events are enabled by default. Do not trigger a semantic behaviour manually while assessing autonomous choice quality.

Verify the tab shows current activity, context, target, eight emotional values, three behavioural values, candidate utilities, the selected marker, fixed seed, decision log, and simulation counters. The state values should move gradually and remain in `0.0-1.0`. A normal evaluation should often select `Continue Idle` rather than a visible action.

## Manual event checks

Use each development event button and watch utility change before execution:

1. **Target Appeared**: Notice should usually dominate first. If the target remains, Inspect may follow after Notice completes; the event itself must not directly start either sequence.
2. **Target Moved**: Double Take may become competitive when its long cooldown is ready.
3. **Target Disappeared**: target-required candidates become unavailable and an active target-required behaviour recovers naturally.
4. **Sudden Event**: Startled should become near-guaranteed when ready, then be unavailable through its cooldown. It must never appear without a sudden event.
5. **Positive Event**: Amused or, more rarely, Happy Bounce should rise without forcing either every time.
6. **Stimulation High**: the state changes, but no animation is executed directly.

## Context and density checks

- **Ambient / Calm** is Buddy #1's default.
- **Focused Environment** should increase idle decisions and suppress larger positive actions.
- **Active Gameplay** should be very quiet: Look Around and brief reactions remain possible; Stretch, Happy Bounce, and Microsleep should be strongly suppressed.
- **Media Watching** should favor persistent Notice/Inspect choices when a simulated target exists and suppress unrelated play.
- **Sleep / Night** should gradually raise Sleepiness and make Yawn/Microsleep more competitive without telling the user to sleep.
- **Very Calm / Calm / Normal / Active** should change thresholds and evaluation intervals, not animation playback speed.

## Fixed-seed replay

Enter seed `18427`, press **Apply**, and leave context, density, and automated-event settings unchanged. Record the first several selected behaviours and event timings. Apply the same seed again. The sequence and counters should reproduce from identical starting conditions. Applying another seed should vary ties, cooldown durations, fake targets, and event timing.

## Thirty-minute real-time run

The Brain tab's **Run Autonomous Simulation** button offers 5, 15, and 30 minutes. For a repeatable unattended 30-minute engine run with the full animation systems advancing in real time:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --path . --log-file .godot/autonomous-30m.log -- --autonomous-test-minutes=30
```

The command prints progress every five minutes and ends with `BUDDY_AUTONOMOUS_RUN_OK`. Check selected counts by type/family, average and longest quiet interval, same-behaviour repeats, and same-family repeats. The target quality is zero obvious consecutive repeats and substantial intervals containing only breathing, blinking, subtle eye drift, or target watching.

For subjective quality, run the GUI version for the same duration without interacting. Look for the impressions: "he's looking at something," "he seems tired," "he decided to stretch," "he got distracted," and "he's just chilling." Objective counters cannot substitute for this playback judgment.

### Recorded Milestone 8 run

Seed `18427`, Ambient context, Calm density, and automated simulated events completed a real-time 30-minute headless run on 2026-07-22:

```text
BUDDY_AUTONOMOUS_RUN_OK duration=30m selected=54 avg_quiet=29.7s longest_quiet=123.0s consecutive_repeats=0 family_repeats=3 types=amused:4,double_take:7,happy_bounce:4,inspect:14,look_around:4,notice:17,startled:4
```

This verifies runtime stability, calm spacing, event reactions, varied selection, and repetition metrics. It does not replace the subjective unattended GUI observation above.

## Automated regression and stress gate

```powershell
dotnet build DesktopBuddy.csproj
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --import --path . --log-file .godot/import.log
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --path . --log-file .godot/smoke.log -- --smoke-test
```

The smoke suite runs the existing Milestones 1-7.1 checks, validates Look Around subtlety, forces Startled through utility rather than direct execution, verifies its cooldown, simulates over five hours and thousands of evaluations without NaN/out-of-range state, requires frequent idle decisions, checks zero consecutive repeats, confirms every candidate eventually escapes temporary penalties, retains exactly ten history entries, and compares fixed-seed runs.
