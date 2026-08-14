# Desktop Buddy project notes

## Local toolchain

- Use the Godot .NET/Mono build, not the standard Godot executable.
- Console executable: `C:\godot\Godot_v4.7-stable_mono_win64_console.exe`
- GUI executable: `C:\godot\Godot_v4.7-stable_mono_win64.exe`
- The project targets .NET 8, restores the Godot SDK from the local package source, and uses NuGet.org for Microsoft targeting packs not installed with the local SDKs.

## Verification commands

```powershell
dotnet build DesktopBuddy.csproj
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --import --path . --log-file .godot/import.log
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --path . --log-file .godot/smoke.log -- --smoke-test
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --editor --path .
```

Keep character-specific anatomy and artwork in `characters/<character-id>/`. Core code may understand generic rig nodes and semantic roles, but must not branch on Buddy-specific node names.

## Environment

- Godot 4.7 Mono
- C#
- Windows desktop application
- Preserve exported desktop-mode behavior
- Do not replace deterministic smoke checks with subjective validation

## Required validation

After relevant changes, run:

1. The normal build.
2. Existing deterministic smoke tests.
3. Desktop-mode smoke validation when desktop behavior is affected.

Report anything requiring manual visual or Windows integration testing separately.

## Delegation boundaries

The primary Sol agent owns milestone design and architecture.

Use `luna_worker` for:

- implementing a clearly defined class or subsystem change
- adding deterministic tests
- wiring approved configuration
- fixing a reproduced defect
- documentation updates tied to the implementation

Do not delegate simultaneously to multiple writing agents when they may touch
shared Godot scenes, project configuration, runtime state, or smoke-test infrastructure.
