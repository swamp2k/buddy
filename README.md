# Desktop Buddy

Desktop Buddy is a Windows desktop-companion prototype focused first on making a small character feel alive. The current implementation is **Milestone 10.1: repaired transparent Windows Desktop Mode**: the same package-driven runtime used by Character Lab can run as a compact transparent, always-on-top desktop companion with tray controls, safe placement recovery, click-through, and persisted desktop preferences.

## Stack

The prototype uses **Godot 4.7 Mono with C#/.NET 8**.

- Godot's `Node2D` scene graph maps directly to the required parent-relative rig transforms.
- SVG resources remain crisp in the large Character Lab and at desktop scale.
- Godot supports transparent, borderless, always-on-top Windows windows for the later desktop milestone.
- C# keeps package parsing and future behaviour/animation systems strongly typed without tying the project to any future LLM technology.

The engine code is character-agnostic. Buddy #1's hierarchy, transforms, semantic-role mappings, and artwork live under `characters/buddy-01/`.

More detail is in [docs/architecture.md](docs/architecture.md).

## Run

```powershell
dotnet build DesktopBuddy.csproj
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --import --path . --log-file .godot/import.log
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --path .
```

Launch Desktop Mode:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --path . -- --desktop
```

Use `--safe-mode` after `--desktop` to ignore the saved position and use a visible, opaque, non-topmost window. `--no-always-on-top` keeps Desktop Mode otherwise normal but does not force it above other windows. Tray actions provide Move Buddy, size, pause, context, density, Character Lab, and Exit. `Esc` is always an exit escape hatch.

Use `--reset-desktop-settings` after `--desktop` to discard settings from Desktop Mode schema 1 and start at the primary monitor's usable bottom-right. Desktop diagnostics log the actual window, monitor, transparency, and measured rendered-character dimensions; Normal is asserted at 140-170 physical pixels tall.

Create the standalone Windows build and launch Desktop Mode with:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --path . --export-release 'Windows Desktop' artifacts/desktop-buddy/DesktopBuddy.exe
& .\artifacts\desktop-buddy\DesktopBuddy.exe --desktop --reset-desktop-settings
```

Run the package-loading smoke test without opening a window:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --path . --log-file .godot/smoke.log -- --smoke-test
```

The repeatable visual checks for eye-first timing, target movement, tracking during a blink, and idle behaviour are in [docs/milestone3-manual-tests.md](docs/milestone3-manual-tests.md).

Core-motion, full-inspect, interruption, and slow-motion checks are in [docs/milestone4-manual-tests.md](docs/milestone4-manual-tests.md).

Secondary-motion, direct-pose, reset, freeze, and capture checks are in [docs/milestone5-manual-tests.md](docs/milestone5-manual-tests.md).

Expression blending, comparison, small-scale readability, and evidence capture checks are in [docs/milestone6-manual-tests.md](docs/milestone6-manual-tests.md).

Semantic behaviour controls, interruption checks, subjective timing review, and evidence capture commands are in [docs/milestone7-manual-tests.md](docs/milestone7-manual-tests.md).

Milestone 7.1 silhouette comparisons, limb cleanup checks, and the four refreshed recordings are in [docs/milestone7-1-manual-tests.md](docs/milestone7-1-manual-tests.md).

Milestone 8 Brain controls, event checks, accelerated stress coverage, and the 30-minute real-time command are in [docs/milestone8-manual-tests.md](docs/milestone8-manual-tests.md).

Milestone 9 self-entertainment controls, subjective acceptance checks, automated coverage, and six evidence-capture commands are in [docs/milestone9-manual-tests.md](docs/milestone9-manual-tests.md).

## Current milestone boundary

Implemented:

- Character Lab application shell and render stage
- generic JSON character-manifest and hierarchical-rig loader
- complete required Buddy #1 rig hierarchy
- SVG-based static Buddy assembly
- semantic-role mapping in the character package
- package hierarchy and semantic-role inspectors
- visible-component selection using initial bounding-box hit testing
- live local position, rotation, scale, and opacity controls
- selected-node and full-rig reset to package-defined defaults
- optional anchor, node-name, and visual-bounds debug overlays
- package and runtime smoke validation (including hierarchy, propagation, reset, isolation, selection, and overlay checks)
- semantic-role-driven eye openness and constrained pupil transforms
- frame-rate-independent normal, slow, double, and varied autonomous blinking
- normalized attention targets with fast glances, smooth looks, and target persistence
- eye-first timing, dead-zone-based head recruitment, and delayed subtle head follow
- irregular low-amplitude idle pupil drift
- Character Lab Eye / Attention controls, draggable target, live values, and optional attention overlay
- automated bounds, blink-state, timing, persistence, graceful-degradation, and head-limit validation
- layered runtime transform composition with mutable inspector bases and immutable package defaults
- character-configured procedural breathing with slight cycle/pause variation
- reusable head tilt/turn/bob, lean, squash, stretch, bounce, recoil, and settle primitives
- non-linear ease-in/out, ease-out, overshoot, and damped-spring motion curves
- minimal Micro/Normal/Reaction priority and graceful primitive interruption
- Character Lab Core Motion controls, shared 0.1x–2x time scale, and layered-transform readouts
- deterministic notice/tilt/lean/watch/release inspect sequence with target-removal recovery
- automated motion-limit, composition, base-isolation, completion, reset, and interruption validation
- generic semantic secondary-expression role and package-configured chain resolution
- stable clamped spring follow driven by thresholded parent position and rotation changes
- independent direct-pose and secondary-spring transform layers
- two-stage stem/tip response with subtle per-side tuning differences
- Perk, Droop, Forward, Asymmetry, impulse Bounce, Reset, and simulation ON/OFF controls
- automated secondary limit, convergence, threshold, teleport, reset, time-scale, and graceful-degradation validation
- generic package-loaded expression definitions with continuous intensity, per-channel bounds, additive blending, and priority override resolution
- smooth package-configured entry and exit transitions plus manual set, immediate, clear, and clear-all runtime APIs
- 15 Buddy #1 definitions: the 11 Milestone 6 expressions plus Curious Attention, Stretching, Yawning, and Dozing sequence contributions
- eight rig-compatible mouth shapes with a short texture crossfade/scale transition
- expression composition with procedural blinking, target attention, breathing multipliers, core transforms, and antenna direct-pose springs
- package-generated Character Lab expression sliders, smooth presets, Hold Neutral comparison, 120 px preview, and resolved-channel diagnostics
- automated expression loading, clamping, transition, coexistence, limits, priority, blink baseline, attention, secondary composition, cleanup, and missing-anatomy validation
- identical-framing expression stills, five 120 px readability captures, and a smooth Neutral → Curious → Sleepy → Excited → Neutral video
- generic package-loaded behaviour definitions with Enter, Active, Recover, and Complete lifecycle reporting
- Notice, Inspect, Double Take, Stretch, Yawn, Startled, Amused, Happy Bounce, and Microsleep sequences
- target validation and graceful target-loss recovery for Notice, Inspect, and Double Take
- Fully Interruptible, Soft Interruptible, and Briefly Protected policies with Ambient, Normal, and Reaction priority
- previous-expression restoration after temporary reactions, including Sleepy → Startled → Sleepy
- deterministic or varied duration, intensity, direction, optional blink, and optional secondary-bounce choices
- Character Lab Behaviours tab with package-generated triggers, Notice → Inspect chaining, Cancel, speed, deterministic mode, and cross-system contribution diagnostics
- automated behaviour loading, lifecycle, cancellation, priority, protection, restoration, target loss, determinism, mouth/antenna cleanup, Double Take speed, and 50×-per-behaviour drift validation
- six fixed-frame H.264 evidence clips for Notice → Inspect, Double Take, Stretch, Yawn, Startled, and Microsleep
- package-owned `armLift`, `armSpread`, `armTuck`, `armReach`, and `armReset` primitives resolved through `left_arm` / `right_arm`
- independently eased arm tracks with intensity, duration, translation, rotation, asymmetry, and optional overshoot
- expressive limb choreography for Stretch, Yawn, Startled, and Happy Bounce plus restrained support for Amused, Microsleep, and strong Inspect leans
- automated limb loading, side independence, silhouette thresholds, interruption cleanup, and 50×-per-behaviour drift coverage
- refreshed deterministic H.264 clips for Stretch, Yawn, Startled, and Happy Bounce, with the Milestone 7 Stretch retained as the before comparison
- generic `BehaviourBrain` above `BehaviourRunner`, with no animation choreography in the decision layer
- slowly evolving internal emotional, behavioural, and satisfaction values
- package-configured utility candidates, context modifiers, Calm-default activity density, randomized cooldowns, ten-entry history, family penalties, interruption costs, and small seeded tie-breaking
- frequent threshold-selected Continue Idle decisions and explicit quiet-interval/repetition metrics
- subtle eye/head-only Look Around plus autonomous Milestone 7 behaviours and event-gated Startled
- development simulated targets and environmental events that alter state and utility without directly executing animation
- Ambient, Focused Environment, Active Gameplay, Media Watching, and Sleep / Night manual contexts
- subtle slowly refreshed Sleepy, Focused, and Relaxed ambient expression weights
- fixed-seed replay, automated fake-event mode, candidate reasons, rolling decision log, and a Character Lab Brain tab
- accelerated multi-hour logic validation plus 5/15/30-minute real-time autonomous test mode and counters
- generic environment, imaginary, self-attached, and off-screen attention-target sources consumed unchanged by the existing eye/head system
- creation-anchored internal target waypoints with speed, easing, abrupt direction changes, live velocity, and deterministic fixed-seed replay
- safe temporary target routing and restoration across completion, cancellation, reset, and higher-priority interruption
- target-side semantic Arm Reach selection with the existing package primitive and runtime translation/rotation clamps
- six package-defined self-directed activities: Invisible Dot, Tiny Dance, Inspect Own Hand, Play With Antenna, Watch Something Off-Screen, and Quiet Daydream
- package-owned `self_entertainment` cooldowns, utility/state effects, recent-family pressure, and context-specific suppression/preferences
- Character Lab triggers for every activity plus target-source, family-utility, individual-utility, cooldown, and time-since-family diagnostics
- automated cleanup, self-target following, off-screen validity, target path, arm-limit, cooldown, family-pressure, gameplay-suppression, and repeated-drift validation

Deferred intentionally to later milestones:

- screen capture, cursor watching, application/game detection, taskbar-sitting physics, walking around the desktop, window-edge interactions, speech, LLM features, installers, and automatic updates
