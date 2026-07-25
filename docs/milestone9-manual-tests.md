# Milestone 9 manual tests

## Character Lab

Open the Godot .NET editor and use the package-generated **Behaviours** and **Brain** tabs:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --editor --path .
```

The Behaviours tab exposes direct triggers for Invisible Dot, Tiny Dance, Inspect Own Hand, Play With Antenna, Watch Something Off-Screen, and Quiet Daydream. Keep Deterministic Mode enabled while tuning a sequence. The live readout shows the internal target source and world position, but the stage deliberately renders no dot or off-screen object.

The Brain tab shows individual utilities and cooldowns, maximum `self_entertainment` family utility, and time since the last self-entertainment selection. Compare Ambient, Focused Environment, Active Gameplay, Media Watching, and Sleep / Night without manually triggering behaviours.

## Subjective acceptance

These checks require human playback judgment and are not established by headless tests:

1. Invisible Dot reads as pupils first, then head, increasing interest, a readable reach and miss, reacquisition, escape watching, pause, and settle. No visible target appears.
2. Tiny Dance lasts roughly 2–5 seconds, stays small, and looks privately rhythmic rather than performed for the user.
3. Inspect Own Hand clearly connects Buddy's gaze to the raised moving hand.
4. Play With Antenna looks curious/playful and never distressed.
5. Watch Something Off-Screen remains subtle and sustains the illusion of space beyond the stage.
6. Quiet Daydream is almost still, includes a slow blink, and returns without a snap.
7. A human-observed 30–60 minute Ambient session retains substantial idle time, balances quiet and playful activity, and does not repeat Invisible Dot often.
8. Active Gameplay contains no elaborate self-entertainment; only rare quiet watching or daydreaming is acceptable.

## Automated gates

```powershell
dotnet build DesktopBuddy.csproj
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --import --path . --log-file .godot/import.log
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --path . --log-file .godot/smoke.log -- --smoke-test
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --path . --log-file .godot/autonomous-30m.log -- --autonomous-test-minutes=30
```

The smoke suite covers generic imaginary-target routing, completion/interruption cleanup, self-target rig following, off-screen validity, arm clamps, fixed-seed Invisible Dot replay, package cooldowns, recent-family pressure, context suppression, low-stimulation utility, and repeated execution without transform/attention drift. It also retains all Milestones 1–8 regression checks.

## Recording evidence

Each command records one deterministic 1280×800, 60 FPS lossless AVI. Convert the same frames to H.264 MP4 for convenient review.

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone9-invisible-dot.avi --fixed-fps 60 --path . --log-file .godot/m9-invisible-dot.log -- --capture-behaviour=invisible_dot
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone9-tiny-dance.avi --fixed-fps 60 --path . --log-file .godot/m9-tiny-dance.log -- --capture-behaviour=tiny_dance
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone9-inspect-own-hand.avi --fixed-fps 60 --path . --log-file .godot/m9-inspect-own-hand.log -- --capture-behaviour=inspect_own_hand
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone9-play-with-antenna.avi --fixed-fps 60 --path . --log-file .godot/m9-play-with-antenna.log -- --capture-behaviour=play_with_antenna
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone9-watch-offscreen.avi --fixed-fps 60 --path . --log-file .godot/m9-watch-offscreen.log -- --capture-behaviour=watch_offscreen
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --write-movie artifacts/milestone9-quiet-daydream.avi --fixed-fps 60 --path . --log-file .godot/m9-quiet-daydream.log -- --capture-behaviour=quiet_daydream
```

Every capture log must contain `BUDDY_BEHAVIOUR_VIDEO_OK` and no error or leak marker. Recording proves the deterministic sequence rendered and completed; it does not replace the subjective checks above.
