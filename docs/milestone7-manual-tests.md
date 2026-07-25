# Milestone 7 manual tests

## Character Lab

Open the project with the Godot .NET editor, select the **Behaviours** tab, and keep **Deterministic Mode** enabled for repeatable comparisons:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --editor --path .
```

The tab is generated from `characters/buddy-01/behaviours.json`. It exposes all nine direct triggers, a selected-behaviour Run button, Cancel, Notice → Inspect chaining, Behaviour Speed, and live phase/contribution diagnostics.

## Required subjective checks

1. Run **Notice → Inspect** with the target on one side. Confirm pupils begin first, the attention head follows, Curious rises, then the deliberate tilt and grounded lean form one readable action.
2. Run **Double Take**. Confirm the first look is calm, the brief look-away and pause read clearly, and the return snap is faster without becoming fear.
3. Run **Inspect**, then press **Cancel** during the lean. Confirm the lean and Curious expression release through Recover instead of snapping.
4. Set Sleepy to `0.5` in Expressions, then run **Startled**. Confirm the reaction is brief and Sleepy becomes visible again after recovery.
5. Run **Yawn**. Confirm lowered eyelids, yawn mouth, upward stretch, arms, antennae, slow blink, and recovery coordinate without forcing sleep.
6. Run **Microsleep**. Confirm the gradual heavy blink and head drop, short stillness, second drop, sudden wake, left/right check, tiny pause, and neutral return feel like a charming lapse rather than a simple eye toggle.
7. Repeat at `0.5x` and `1x`. Diagnostic labels should explain contributions but the action should remain understandable when they are ignored.

## Automated regression gate

```powershell
dotnet build DesktopBuddy.csproj
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --import --path . --log-file .godot/import.log
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --path . --log-file .godot/smoke.log -- --smoke-test
```

The smoke suite covers definition loading, unknown ids, target validation, phase progression, completion and cancellation cleanup, priority interruption, protected cancellation, previous-expression restoration, target loss, deterministic variation, Double Take speed contrast, mouth/antenna reset, all Milestones 1–6 regressions, and 50 executions of every behaviour without base-transform drift.

## Video evidence

Each command records deterministic 1280×800, 60 FPS lossless working footage. Convert the AVI to H.264 with `ffmpeg` for convenient playback.

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone7-notice-inspect.avi --fixed-fps 60 --path . --log-file .godot/m7-notice-inspect.log -- --capture-behaviour=notice_inspect
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone7-double-take.avi --fixed-fps 60 --path . --log-file .godot/m7-double_take.log -- --capture-behaviour=double_take
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone7-stretch.avi --fixed-fps 60 --path . --log-file .godot/m7-stretch.log -- --capture-behaviour=stretch
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone7-yawn.avi --fixed-fps 60 --path . --log-file .godot/m7-yawn.log -- --capture-behaviour=yawn
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone7-startled.avi --fixed-fps 60 --path . --log-file .godot/m7-startled.log -- --capture-behaviour=startled
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone7-microsleep.avi --fixed-fps 60 --path . --log-file .godot/m7-microsleep.log -- --capture-behaviour=microsleep
```

The checked evidence files are the corresponding `.mp4` files under `artifacts/`. Every capture log must contain `BUDDY_BEHAVIOUR_VIDEO_OK` and no `ERROR:` lines.
