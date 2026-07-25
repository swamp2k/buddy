# Milestone 3 manual tests

Run Character Lab with the Godot .NET executable:

```powershell
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --path .
```

Open the **Eyes** tab in the right inspector. Keep the optional **Attention** debug toggle off when judging character quality; use it afterward to inspect the raw targets.

## A — Basic notice

1. Disable **Enable Simulated Target** and press **Center Eyes**.
2. Enable the target. Its reset position is above and to Buddy's right.
3. Confirm the pupils begin moving before the head.
4. Confirm the head joins after a short, visible-but-subtle pause.
5. Disable the target.
6. Confirm Buddy holds the last look briefly, the pupils ease toward neutral, and the head settles later.

## B — Moving target

Drag the gold target by its center through left, center, upper right, and lower right. Confirm pupil motion is smooth and stays inside both eyes. Make tiny movements near the current location and confirm they produce mostly eye motion without head jitter. Make a large move across Buddy and confirm the head follows only after the glance.

## C — Blink during tracking

With the target enabled away from center, press **Blink**, **Slow Blink**, and **Double Blink** in turn. Confirm the eyes vertically compress, pupils do not escape the eye shapes, and the reopened eyes retain their target direction. Confirm no blink moves the head by itself.

## D — Idle

Disable the target, press **Center Eyes**, and leave **Autonomous Blinking** enabled for several minutes. Confirm intervals vary within a relaxed rhythm, drift is low-amplitude and irregular, and Buddy sometimes remains still rather than continually scanning. Disable autonomous blinking and confirm only the three manual buttons trigger closure.

## Debug readout

Enable the **Attention** debug toggle beneath the preview to display the source line, normalized target direction, eye target, and current head-follow direction. The live readout in the Eyes tab also shows blink phase, motion profile, openness, and time until the next autonomous blink.
