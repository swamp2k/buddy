# Milestone 7.1 manual tests

## Silhouette review

Open each H.264 clip and judge the action without relying on the face or diagnostics:

1. **Stretch**: compression, outward opening, high asymmetric extension, hold, delayed lowering, small overshoot, neutral settle.
2. **Yawn**: sleepy onset, slow upward/outward lift, body stretch, extended hold, lazy lowering.
3. **Startled**: immediate outward/upward arm snap with recoil, very short hold, fast recovery.
4. **Happy Bounce**: open anticipation, arm-supported rise, slight landing lag, neutral settle.

The primary Stretch before/after comparison is:

- before: `artifacts/milestone7-stretch.mp4`
- after: `artifacts/milestone7-1-stretch.mp4`

The after clip should remain understandable from Buddy's outline and should be obviously more expressive than the retained Milestone 7 clip.

## Subtle support

- **Amused** uses only a tiny tuck during the body bounce.
- **Microsleep** lets both arms settle slightly lower during onset and gives the right arm a tiny wake twitch.
- **Inspect** keeps both arms quiet until a strong lean, then moves only the target-opposite arm slightly outward.
- **Notice** and **Double Take** remain eye/head driven.
- Cancel or interrupt Stretch, Yawn, Inspect, and Microsleep at different phases; no arm layer may remain after recovery.

## Automated regression gate

```powershell
dotnet build DesktopBuddy.csproj
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --import --path . --log-file .godot/import.log
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --path . --log-file .godot/smoke.log -- --smoke-test
```

The smoke suite validates the five package primitives, independent side control, primary-behaviour arm thresholds, subtle-behaviour limits, target-opposite Inspect selection, quiet Double Take arms, interruption cleanup, and the existing 50 executions of every behaviour without transform drift.

## Refreshed evidence

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone7-1-stretch.avi --fixed-fps 60 --path . --log-file .godot/m7-1-stretch.log -- --capture-behaviour=stretch
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone7-1-yawn.avi --fixed-fps 60 --path . --log-file .godot/m7-1-yawn.log -- --capture-behaviour=yawn
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone7-1-startled.avi --fixed-fps 60 --path . --log-file .godot/m7-1-startled.log -- --capture-behaviour=startled
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone7-1-happy-bounce.avi --fixed-fps 60 --path . --log-file .godot/m7-1-happy-bounce.log -- --capture-behaviour=happy_bounce
```

Every corresponding log must contain `BUDDY_BEHAVIOUR_VIDEO_OK` and no `ERROR:` lines. The checked playback files are the matching `.mp4` files in `artifacts/`.
