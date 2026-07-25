# Milestone 10 manual Windows checks

Run Desktop Mode from the command in the README, then check the following on a real Windows desktop (not the Godot editor preview):

1. The window is transparent, borderless, always on top, and has no rectangular background or taskbar button.
2. Normal desktop clicks pass through outside Buddy. Select **Move Buddy** from the tray, drag Buddy, then select it again to restore click-through.
3. Change Small, Normal, and Large from the tray. Animation timing and autonomous choices remain normal.
4. Pause during an active behaviour. Buddy settles rather than retaining a half-finished pose, has no sad/disappointed expression, and Resume restores calm ambient autonomy.
5. Move Buddy onto each available monitor, exit from the tray, relaunch, and verify it restores visibly. Disconnecting a monitor should cause a bottom-right visible fallback.
6. Confirm Character Lab opens from the tray and Desktop Mode can be safely exited with the tray or Esc. Test `--safe-mode` after deliberately saving an unsuitable position.
7. Leave Buddy running for at least one hour of normal desktop use. Retain the `BUDDY_DESKTOP_DIAGNOSTICS` log lines to assess FPS, static memory, and pause state; assess CPU and process memory with Windows Task Manager.

Not automated: compositor transparency, Windows notification-area presentation, true click-through, multi-monitor/DPI behavior, and subjective one-hour quality/performance acceptance.
