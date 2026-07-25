# Milestone 5 manual tests

Run the Character Lab with the Godot .NET/Mono executable:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --editor --path .
```

Use the **Secondary** tab for direct-pose controls, simulation ON/OFF, live tuning multipliers, and per-stage pose/spring diagnostics. Use the shared animation-speed selector in **Motion** for slow-motion comparison.

## A. Fast head turn

1. In **Eyes**, enable the simulated target and drag it far left.
2. Wait for the head and antennae to settle.
3. Drag the target quickly to the far right.
4. Repeat at `0.25x`.

Verify eyes still move first, the head follows, stems lag the head, tips lag the stems, and decreasing oscillation ends after the head without visible jitter.

## B. Core-motion reactions

Trigger **Tilt Left/Right**, **Bounce**, and **Recoil** in **Motion**. Then run the complete inspect sequence at `1x` and `0.25x`.

Verify bases stay attached, recoil produces the strongest but still limited response, breathing does not create continuous wobble, and the inspect sequence remains eye-led while antennae settle last.

## C. Direct pose composition

1. Press **Perk** in **Secondary**.
2. Move the target, trigger head tilt, and trigger body bounce.
3. Repeat with **Droop**, **Forward**, **Asymmetry Left**, and **Asymmetry Right**.

Verify the requested pose remains recognizable while physical offsets react around it. A single configured component should still respond if testing another package; no configured components should produce diagnostics, not a crash.

## D. Impulse, freeze, and reset

1. Press **Bounce** in **Secondary** and watch the spring settle without a looped timeline.
2. Turn **Secondary Motion ON/OFF** off while a direct pose is active, repeat a head turn, then turn it on.
3. Create a strong response and immediately press **Reset Entire Rig**.

Verify OFF removes spring motion but preserves the direct pose, re-enabling starts from the current source without a stored impulse, and reset returns to package pose with no launch or stuck velocity.

## Repeatable evidence

Static pose screenshots plus a deterministic head-turn and inspect run can be generated with:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --path . --log-file .godot/secondary-capture.log -- --capture-secondary
```

It writes neutral, perk, droop, and asymmetric PNGs under `artifacts/`. Add Godot's `--write-movie artifacts/milestone5-secondary.avi --fixed-fps 60` before `--path` to record the complete run, including the head turn and inspect sequence. The GUI renderer is required because headless mode has no viewport texture.

The smoke test covers configuration and role resolution, missing roles, threshold behavior, two-stage response, clamps, convergence, non-finite protection, direct/spring independence, impulse input, disable behavior, reset, teleport protection, and time-scale changes. Emotional expression blending and autonomous behavior remain Milestone 6+ work.
