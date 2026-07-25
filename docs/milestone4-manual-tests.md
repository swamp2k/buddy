# Milestone 4 manual tests

Run the Character Lab with the Godot .NET/Mono executable:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --editor --path .
```

Use the **Motion** tab for all controls below. The live-state block exposes the active primitive and priority, primitive progress, attention and behavior head offsets, breathing offset, body lean/scale offsets, and final head/body transforms.

## A. Breathing

1. Disable the simulated target in the **Eyes** tab.
2. Leave **Breathing** enabled in **Motion**.
3. Watch at least three cycles at `1x`, then repeat at `0.25x`.

Verify the body expands and rises only slightly, the feet remain close to the floor line, the head follows through the rig hierarchy, cycle timing varies subtly, and the motion does not read as a repeated hop.

## B. Head tilt over attention

1. Enable the simulated target and drag it to one side.
2. Wait for pupil and attention head-follow to settle.
3. Press **Tilt Left** or **Tilt Right**.

Verify the behavior tilt adds to the attention offset in the live state, pupils stay on target, the complete head subtree (including static antenna artwork) follows, and attack/release have no snap.

## C. Lean and deformation

1. Trigger **Lean Left**, then **Lean Right**.
2. Trigger **Squash**, **Stretch**, and **Bounce** separately.
3. During a lean, press **Settle**.

Verify the body shifts as well as rotates, the head/chest remain attached, breathing continues beneath normal motion, squash/stretch keep the feet visually plausible, and settle softly returns every behavior offset to neutral.

## D. Full inspect sequence

1. Start neutral.
2. Press **Run Inspect Sequence**. The lab creates a target if needed.
3. Observe at `1x`, then repeat at `0.25x`.

The readable order should be eyes notice, attention head-follow, curiosity tilt, body lean, watch with micro movement, body release, head release, attention release, and neutral breathing. Debug overlays should not be needed to understand the intent.

## E. Interrupted inspect

1. Start **Run Inspect Sequence**.
2. While tilt or lean is still increasing, disable the simulated target in **Eyes**.

Verify motion stops increasing, recovery begins from the current pose, attention persistence remains visible, there is no snap or stuck primitive, and the live state eventually returns to breathing at Micro priority.

## Repeatable capture

The reliable GPU capture path uses the GUI renderer (not `--headless`, whose dummy renderer has no viewport texture):

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --path . --log-file .godot/motion-capture.log -- --capture-motion
```

It writes:

- `artifacts/milestone4-neutral-breathing.png`
- `artifacts/milestone4-target-focused.png`
- `artifacts/milestone4-full-inspect.png`
- `artifacts/milestone4-returned-neutral.png`

The delivered `artifacts/milestone4-inspect.mp4` is a verified 6.2-second, 1280×800, 30 FPS capture of the same deterministic sequence. It was recorded with Godot's documented `--write-movie` and `--fixed-fps` flags, then converted from the lossless working AVI to H.264 for convenient playback.

Antenna spring motion, expressions, emotions, autonomous behavior selection, and desktop mode remain outside Milestone 4.
