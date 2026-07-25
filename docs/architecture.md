# Architecture

## Stack decision

Desktop Buddy uses Godot 4.7 Mono and C# targeting .NET 8. This decision is based on the character and rendering requirements: Godot provides a high-performance 2D scene graph, native local transforms, SVG import, animation facilities, and Windows transparency/always-on-top controls.

Character Lab remains the opaque development environment. Desktop Mode creates the same package-driven `CharacterRuntime` (rig, expressions, attention, motion, behaviours, simulated environment, personality, and Behaviour Brain) and applies only desktop-window policy around it.

## Package boundary

`CharacterPackageLoader` knows only the generic package schema:

```text
character.json -> identity, rig file, semantic role mappings
rig.json       -> generic nodes, parent links, local transforms, anchors, visual assets
expressions.json -> expression channels, bounds, timing, priority, and mouth-shape mappings
behaviours.json -> semantic sequences, lifecycle phases, runtime actions, variation, and interruption policy
primitives.json -> semantic limb endpoints, timing, easing, asymmetry, and overshoot
personality.json -> character-specific autonomous utility biases and default activity density
autonomy.json  -> state rates, utility candidates, cooldowns, contexts, and fake-event timing
assets/        -> package-owned visuals
```

It does not know that Buddy has antennae, feet, a chest accent, or any particular node name. Missing optional anatomy is therefore harmless: only nodes present in the selected package are created.

## Runtime hierarchy

Every rig entry becomes a transform-bearing `Node2D`. If the entry has an asset, a centered `Sprite2D` is attached beneath it and offset by the package's optional anchor value. An anchor of `(0, 0)` preserves the source visual's center as its pivot. The rig's parent links then produce the runtime hierarchy. A head child, for example, automatically follows body and locomotion transforms without engine-side anatomy logic.

`RuntimeRig` is the generic development-time access layer around that hierarchy. It indexes package ids to runtime nodes, applies local transform edits, owns selection state, performs simple sprite-rectangle hit testing, and restores the immutable package transform definitions. Parent-child propagation remains Godot scene-graph behaviour; neither the inspector nor reset code flattens world transforms.

The Character Lab builds its hierarchy tree and semantic-role list directly from the loaded package. Its debug overlay is a separate Character Lab-only canvas item. It reads runtime transforms and sprite rectangles to draw anchors, names, selection outlines, and bounds, but it is not part of character rendering and can be disabled with independent toggles.

## Eye and attention foundation

`EyeAttentionSystem` resolves `primary_eye_left`, `primary_eye_right`, `pupil_left`, `pupil_right`, and `head` through the package's semantic-role mapping. It never branches on Buddy's rig node ids. Missing mappings are retained as development diagnostics; eye tracking and head tracking expose separate availability flags so Character Lab can continue in an eyes-only or inspection-only state instead of crashing.

Character-specific timing and geometry live under `eye_attention` in `character.json`. The eye system maps normalized directions into per-eye pixel limits calculated from the semantic eye visuals. Buddy's current limits are 18% of eye width and 14% of eye height. Eye openness scales each semantic eye vertically, including its pupil subtree, so closure compresses the visible eye without discarding the logical pupil direction.

The blink state machine is advanced by elapsed time rather than frame counts. It supports normal, slow, and double sequences; only normal blinks enter the randomized autonomous 3–7 second schedule. Attention uses exponential smoothing with fast `Glance` and slower `Look` profiles. Significant changes start pupil motion immediately and hold head recruitment for the configured follow delay. A dead zone and magnitude threshold keep small motion primarily in the eyes. When a target disappears, pupil and head goals persist independently before easing back toward neutral.

Attention sources implement `IAttentionTarget`, a world-space active point with no Character Lab dependency. The lab owns a mutable simulated implementation and a removable overlay. A future cursor, screen region, game object, or video-region source can provide the same interface; preview pixels are normalized against package-configured horizontal and vertical distances before reaching pupil or head logic.

## Layered transform composition

`RuntimeRig` is the single owner of runtime rig-node transforms. Each node keeps an immutable package definition and a separate mutable runtime base used by the Character Lab inspector. Runtime systems submit offsets to named layers instead of writing final node properties:

```text
position = runtime base + attention + expression + direct pose + behaviour + micro motion + secondary motion
rotation = runtime base + attention + expression + direct pose + behaviour + micro motion + secondary motion
scale    = runtime base × attention × expression × direct pose × behaviour × micro motion × secondary motion × eye animation
```

The current layers are `Attention`, `Expression`, `DirectPose`, `Behaviour`, `MicroMotion`, `SecondaryMotion`, and `EyeAnimation`. Addition and multiplication make layer order immaterial for the channels currently used. Attention owns pupil position and lightweight head position/rotation; expressions own configured brow/head/body/arm offsets; direct antenna requests own `DirectPose`; core motion owns behaviour head/body offsets; semantic arm motion owns behaviour-layer arm offsets; breathing owns only the body micro-motion layer; reactive springs own `SecondaryMotion`; blinking owns eye scale. This lets expression posture, physical lag, pupil tracking, head follow, head tilt, body lean, arm acting, and breathing remain active together without overwriting one another.

Package transforms are never mutated. Inspector edits update the runtime base and the current layers are recomposed on top. Inspector fields display that base rather than the final animated value, while the motion live-state panel displays final transforms. `Reset Selected Node` restores its package base and clears all runtime layers for that node. `Reset Entire Rig` clears expression weights and antenna pose state, stops core and arm motion, centers attention, then restores every package base and clears all layers.

## Secondary expression and follow chains

`SecondaryMotionSystem` resolves only configured semantic component roles, currently `secondary_expression_left` and `secondary_expression_right`, plus each component's generic motion-source role. Buddy's package maps those roles to its stem nodes and lists its tip node as a softer descendant. The runtime system never checks Buddy-specific ids. A package with no mapped secondary roles continues normally and reports development diagnostics.

Each chain stage measures the frame-to-frame global position and rotation of its configured source. Rotation and translation below package thresholds are discarded. Meaningful source deltas displace a local reactive rotation opposite the source motion; a damped spring then returns that offset to zero. The root stage follows the semantic source (Buddy uses `head`), and each descendant follows the previous configured stage, so a tip receives inherited head motion plus the stem's delayed motion. Per-side package values provide slight asymmetry without runtime randomness or idle noise.

The spring uses semi-implicit integration subdivided to the package's fixed step (Buddy uses 1/120 second). Incoming elapsed time, source impulses, output rotation, and velocity are clamped. A transform change beyond the configured teleport distance or angle clears physical state rather than generating an impulse. This keeps the simulation stable at Character Lab speeds from `0.1x` through `2x`, and prevents load/reset/debug edits from launching anatomy.

Direct pose and physical response are separate states:

```text
package transform
+ inspector runtime base
+ direct pose (smoothed toward Perk, Droop, Forward, or Asymmetry request)
+ behaviour / primitive offsets inherited through the hierarchy
+ secondary spring offset
= final local transform
```

The direct-pose value has its own damped target follow and remains present when secondary simulation is disabled. The reactive spring always returns toward zero around that moving direct pose. `AntennaBounce` is an impulse into the reactive velocity rather than an authored oscillation. `AntennaReset` clears direct targets, direct/spring velocities, and offsets. `RuntimeRig` emits reset notifications: a full reset clears every secondary state, while selected-node resets snap all motion sources and clear a directly reset secondary stage. `SnapToCurrentPose` is also available for initialization and teleport-safe synchronization without simulation.

## Expression resolution and rig driving

`characters/<id>/expressions.json` owns the expression vocabulary, base channel values, per-channel limits and blend modes, timing, priority, mouth-shape assets, and character-specific tuning. `CharacterPackageLoader` validates the schema and numerical safety bounds without requiring any Buddy-specific node id. `ExpressionManager` only transitions requested weights and resolves channels; it does not inspect attention, personality, or decide what Buddy should feel.

Additive channels resolve as weighted offsets from the package base, so Curious and Sleepy can both contribute. Override channels resolve from low to high priority, interpolating each priority group over the lower result. Buddy uses this for eye openness: a full Startled reaction replaces Sleepy eyelids, then naturally reveals Sleepy again as the reaction exits. All resolved numeric values are clamped to package rules after blending. Mouth shape is the highest-priority active discrete choice and uses a short texture crossfade/scale transition instead of vector morphing.

`ExpressionRigDriver` maps those generic channels through semantic roles. Eye openness becomes the procedural blink baseline; pupils and attention remain independent. Head/body/brow/arm offsets use the `Expression` transform layer. Motion speed and amplitude subtly scale breathing. Antenna channels become direct-pose targets inside `SecondaryMotionSystem`, whose separate physical spring continues reacting around that pose. Missing roles, mouth visuals, or secondary chains produce diagnostics and leave the remaining channels functional.

## Core motion primitives

`CoreMotionSystem` resolves only the generic `head` and `body` semantic roles. Character-specific limits and timings come from the package's `motion` and `breathing` sections. The reusable entry points are head tilt, head turn, head bob, lean, squash, stretch, bounce, recoil, settle, and breathe. Squash/stretch compensate body Y position around the configured grounding pivot so the package's feet remain near their original floor line; child anatomy such as the chest accent and head mount follows the body hierarchy automatically.

Primitives have a start pose, elapsed duration, direction, intensity, easing, optional overshoot, priority, and sampled lifecycle. Calm pose motions use eased attack/hold/release curves. Bounce and recoil use restrained multi-stage curves. Settle uses a damped spring and explicitly finishes at neutral. All behavior output is clamped again at composition time to the package's head-tilt, body-lean, squash, and stretch safety limits.

`ArmMotionSystem` is a parallel generic track for the `left_arm` and `right_arm` semantic roles. `characters/<id>/primitives.json` owns the actual translation/rotation endpoints and side asymmetry for `armLift`, `armSpread`, `armTuck`, `armReach`, and `armReset`. Each side interpolates independently on the `Behaviour` layer, may override duration/easing/overshoot per action, holds its target until the next arm request, and resets exactly to identity during behaviour cleanup or a rig reset. Core code never names a character-specific arm node.

Only the milestone's minimum priority model exists:

- `Micro`: breathing; composed independently beneath larger motion.
- `Normal`: manual pose primitives and inspect motion.
- `Reaction`: recoil and explicit settle; may interrupt normal motion.

A lower-priority primitive cannot replace an active higher-priority primitive. Starting recoil during inspect cancels the inspect lifecycle and recovers through its own damped curve. Removing the inspect target from any notice/tilt/lean/watch phase captures the current pose and transitions through release delay, body release, head release, and settle without resetting transforms.

## Semantic behaviour sequencing

`BehaviourRunner` is a generic coordinator above the existing systems. It loads `characters/<id>/behaviours.json`, validates the small action vocabulary, and executes ordered `Enter`, `Active`, and `Recover` steps before reporting `Complete`. Runtime actions request an expression weight, existing core-motion primitive, semantic arm primitive, blink, attention override, or secondary pose. They never name a rig node. This is deliberately a compact sequence format rather than a universal visual scripting language.

The runner exposes current behaviour, phase, elapsed time, priority, interruptibility, target requirement, sampled duration/intensity variation, and active contributions. Deterministic mode selects stable midpoint variation and a consistent direction. Normal mode samples configured duration, intensity, left/right choice, and optional action chances. Behaviour speed is applied to the runner and all composed systems in the Character Lab.

Before entering a behaviour, the runner snapshots every expression target weight. Recover steps release temporary expression, core motion, and arm contributions gradually; final cleanup restores the snapshot exactly, clears manual attention and speed overrides, resets antenna direct poses, and returns core and arm motion to neutral. A temporary Startled expression therefore reveals the previous Sleepy weight again rather than clearing the emotional baseline. Cancellation and target loss jump to the package's Recover steps, while a higher-priority replacement begins from the current physical pose and lets existing expression transitions fade naturally.

The semantic priority model is intentionally small: Ambient, Normal, and Reaction. A lower priority cannot interrupt a higher one. Fully and Soft interruptible sequences may be replaced; Briefly Protected sequences reject interruption until their short configured window ends. A cancel request during that window is remembered and begins recovery as soon as protection expires.

Notice, Inspect, and Double Take require an active `IAttentionTarget`. Notice relies on the existing eye-first and delayed-head tracking. Inspect composes the proven inspect motion sequence with a posture-free Curious Attention expression, antenna interest, pupil exploration, optional blink, and explicit settle; only a strong lean recruits the target-opposite arm as a small counterbalance. Double Take temporarily overrides the target direction to look away, then releases back to the real target with a 2.35× tracking-speed contribution so the second shift is visibly faster. Losing a required target enters recovery and never leaves a manual attention or arm override active.

## Autonomous behaviour brain

`BehaviourBrain` is a generic decision layer above `BehaviourRunner`. The Brain owns no action steps and never writes rig transforms. It evolves bounded internal state, consumes simulated context, scores package-configured candidates, and requests a semantic behaviour id only when the winning utility clears the current context/density threshold. `BehaviourRunner` remains the only layer that coordinates expressions, attention, core motion, arms, and secondary motion.

Utility is composed from base desire, continuous-state influences, character personality bias, context modifiers, target/event novelty, time since last use, satisfaction, ten-entry recent history, recent-family pressure, cooldown state, engagement interruption cost, and a small fixed-seed tie-break. A cooldown makes a candidate unavailable rather than merely unlikely. Startled is also unavailable without a live sudden-event influence. When no available candidate clears the threshold, the selected result is `continue_idle`; breathing, blinking, and idle eye drift continue without a noticeable action.

The fake `SimulatedEnvironmentSource` implements the same generic attention-target contract as Character Lab's manual target. It can emit target appeared/moved/disappeared, sudden, positive, and stimulation-change inputs manually or on sparse randomized schedules. Events only alter temporary utility/state inputs. Target novelty decays, cooldowns and family history remain authoritative, and engaged behaviour is retained unless a reaction or exceptionally novel attention shift wins by a wide margin.

Buddy #1's personality and autonomy tuning live in separate package files. Contexts are manual: Ambient is the baseline; Focused Environment raises quiet thresholds; Active Gameplay strongly suppresses long/large activity; Media Watching increases attention scoring and persistence; Sleep / Night increases sleepiness and rest utility without addressing the user. Activity density changes decision thresholds and intervals, never animation speed.

Ambient Sleepy, Focused, and Relaxed expression targets refresh on a slow several-second cadence and stay at low weights. Semantic behaviour expressions still snapshot, override or augment, and restore this baseline through the existing Runner lifecycle.

Accelerated logic mode uses the identical state evolution, event source, scoring, cooldown, history, and fixed-seed paths without rendering choreography. Runtime mode connects the chosen ids to `BehaviourRunner`. Character Lab exposes both: the Brain tab shows state, candidates, reasons, log, seed, context, density, event triggers, and real-time 5/15/30-minute metrics.

## Self-entertainment and internal attention targets

Milestone 9 adds `self_entertainment` as one autonomous family with six package-defined candidates: Invisible Dot, Tiny Dance, Inspect Own Hand, Play With Antenna, Watch Something Off-Screen, and Quiet Daydream. The Brain still chooses only candidate ids. All choreography remains in `behaviours.json`, and the shared family history/satisfaction pressure prevents several personal activities from becoming a demo reel.

`IAttentionTarget` now identifies its source as environment, imaginary, self, or offscreen without changing the eye/head contract. `BehaviourRunner` owns one temporary `InternalAttentionTarget` while a composed sequence needs it. Imaginary and offscreen paths are anchored to the attention reference at creation, then traverse package-defined waypoints with duration, speed, and easing; abrupt waypoint changes are intentional. Self targets resolve a semantic rig role on every read, so a target attached to an arm or secondary-expression role follows that node's animated global position.

The internal target temporarily replaces the normal environment provider for both eye attention and target-aware core motion. Completion, recovery, cancellation, target release, reset, and higher-priority interruption all restore the previous providers. The dot is never rendered: its only evidence is existing pupil/head tracking, increasing curiosity, target-relative semantic arm reach, misses, and the final watch toward its escape point.

`armReach` remains a package primitive rather than inverse kinematics. The generic `target_side` selector chooses the semantic arm on the target side; runtime layer clamps remain authoritative. Tiny Dance composes small existing head, lean, arm, and secondary-motion actions. Quiet Daydream intentionally uses only soft attention drift, a relaxed expression, a slow blink, and recovery.

Context configuration owns visibility policy. Focused Environment favors Daydream and Off-Screen watching while suppressing energetic activities. Active Gameplay applies the strongest family and threshold suppression and gives back only limited utility to the same two quiet activities. Media Watching prefers Off-Screen watching, and Sleep / Night prefers Daydream. Low stimulation contributes to self-entertainment utility; none of these candidates addresses or requests the user.

Character Lab's package-generated Behaviour controls automatically expose all six manual triggers. Brain diagnostics show each candidate utility and cooldown, the maximum current self-entertainment family utility, and time since the last family selection. The behaviour readout identifies the active target source and position while internal targets remain invisible on the stage.

## Planned boundaries

- `src/CharacterPackages`: package schema, validation, loading
- `src/CharacterLab`: development UI, runtime rig access, selection, and removable debug overlays
- `src/Attention`: procedural eye, blink, normalized-target, persistence, drift, and lightweight head-follow foundation
- `src/Animation`: layered core and arm-motion primitives, secondary-expression springs, easing, interruption, breathing, and inspect composition
- `src/Expressions`: manual expression transitions, channel blending/priority resolution, semantic rig driving, and mouth-shape transitions
- `src/Behaviours`: package-defined semantic sequence execution, cleanup, interruption, priority, and variation
- `src/Autonomy`: safety policy, continuous internal state, simulated events, utility selection, cooldowns, history, metrics, and fixed-seed logic testing
- `characters/<id>`: all character-specific visuals and tuning

The permanent emotional-safety rules sit inside the autonomous candidate boundary. No candidate can reward dependency, punish inactivity, nag, guilt, or require interaction; inactivity creates opportunities for rest, observation, or future self-entertainment instead.
