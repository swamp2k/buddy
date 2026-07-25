# Milestone 6 manual tests

Run the Character Lab with the Godot .NET/Mono executable:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --editor --path .
```

Use the **Expressions** tab. Its sliders and preset list come from the loaded package; the resolved-state block shows active weights, eye/brow/mouth/head/body/arm/antenna channels, and motion multipliers.

## A — Intensity, blending, and recovery

1. Move **Curious** gradually from `0` to `1` and back.
2. Set **Curious** to `0.8`, then **Sleepy** to `0.3`.
3. With **Sleepy** still active, raise and clear **Startled**.
4. Press **Clear All**.

Verify changes ease rather than snap, two sliders remain active, Startled opens the sleepy eyelids without deleting Sleepy, and every expression layer returns cleanly to the package base.

## B — Attention, blink, breathing, and antenna composition

1. Select **Curious**, then enable and drag the simulated target in **Eyes**.
2. Trigger a blink while tracking.
3. Return to **Expressions**, select **Sleepy**, and repeat.
4. With Curious active, move the target quickly or trigger a head tilt in **Motion**.

Verify pupils and delayed head attention continue, Curious tilt layers on top, sleepy eyes reopen only to their half-lidded baseline, breathing remains subtle, and antenna springs lag/settle around the configured expression pose.

## C — Readability without mouth dependence

Rapidly compare **Curious**, **Sleepy**, and **Focused** with **Hold Neutral** between selections. Inspect eyes, brows, head angle, posture, and antenna silhouette before looking at the mouth.

Verify Curious reads interested/wondering, Sleepy reads tired, and Focused reads concentrating without looking angry. Then compare Amused, Excited, Startled, Confused, and Playful for their broad emotional category.

## D — 120 px scale

Enable **120 px preview** and compare Curious, Sleepy, Focused, Excited, and Startled. The eyes, silhouette, head angle, posture, and antennae must carry the distinction; tiny mouth details are not sufficient.

## Repeatable evidence

Generate nine isolated full-size stills plus five 120 px checks:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --path . --log-file .godot/expression-capture.log -- --capture-expressions
```

Record the smooth `Neutral → Curious → Sleepy → Excited → Neutral` sequence:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone6-expressions.avi --fixed-fps 60 --path . --log-file .godot/expression-video.log -- --capture-expression-video
```

The delivered MP4 is the same 1280×800, 60 FPS sequence converted to H.264 for convenient playback. The smoke test covers package loading, unknown ids, clamping, transitions, coexistence, bounds, priority override/recovery, blink baselines, attention composition, antenna pose/spring composition, transform cleanup, required mouth assets, missing anatomy, and all earlier milestone regressions.

Autonomous emotion selection, emotional state evolution, personality scoring, semantic behaviours, and the Behaviour Brain remain intentionally outside Milestone 6.
