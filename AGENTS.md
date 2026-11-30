# Desktop Buddy (`AGENTS.md`)

Single source of truth for agent and contributor guidance in this repository.

## Stack & Environment

- **Engine:** Godot 4.7 Mono (`Godot.NET.Sdk/4.7.0`, GL Compatibility renderer)
- **Language & Target:** C# 12, `.NET 8` (`net8.0-windows10.0.19041.0`, `UseWindowsForms=true`, nullable & implicit usings enabled) in `DesktopBuddy.csproj` / `DesktopBuddy.sln`
- **Platform:** Windows desktop application (`export_presets.cfg` preset `"Windows Desktop"` -> `artifacts/desktop-buddy/DesktopBuddy.exe`)
- Preserve exported Desktop Mode behavior (borderless, transparent, always-on-top, click-through, tray controls, safe placement recovery).
- Do not replace deterministic smoke checks with subjective validation.

## Local Toolchain (Windows Host)

- Use the Godot .NET/Mono build, not the standard non-Mono Godot executable.
- Console executable: `C:\godot\Godot_v4.7-stable_mono_win64_console.exe`
- GUI executable: `C:\godot\Godot_v4.7-stable_mono_win64.exe`
- `NuGet.Config` restores the Godot SDK from the local `godot-local` source (`C:\godot\GodotSharp\Tools\nupkgs`) and uses `nuget.org` for Microsoft targeting packs not installed locally.
- Note: These paths assume the Windows developer host; non-Windows environments without Godot/Windows SDKs cannot execute the Windows build or runtime checks.

## Project Structure & Boundaries

- `src/`: Character-agnostic C# runtime and Character Lab systems (`Animation`, `Attention`, `Autonomy`, `Behaviours`, `CharacterLab`, `CharacterPackages`, `Context`, `Desktop`, `Expressions`, `Runtime`).
- `scenes/`: Godot scenes (`character_lab.tscn` as `run/main_scene` in `project.godot`, `desktop_buddy.tscn` for Desktop Mode).
- `characters/<character-id>/`: Character-specific manifest, rig, expressions, behaviours, primitives, personality, autonomy tuning, and `assets/` (currently `characters/buddy-01/`).
- `config/`: Runtime configuration (`application-profiles.json`, `context-detection.json`).
- `docs/`: Architecture (`architecture.md`), milestone manual test checklists (`milestone*-manual-tests.md`), and handoff log (`AGENT_LOG.md`).
- **Character isolation rule:** Keep character-specific anatomy and artwork in `characters/<character-id>/`. Core code in `src/` may understand generic rig nodes and semantic roles, but must not branch on Buddy-specific node names.

## Build, Smoke Test, and Export Commands

Run from the repository root on Windows PowerShell:

```powershell
# 1. Normal .NET build
dotnet build DesktopBuddy.csproj

# 2. Headless Godot resource import
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --import --path . --log-file .godot/import.log

# 3. Deterministic headless runtime + desktop policy + context validation smoke suite
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --headless --path . --log-file .godot/smoke.log -- --smoke-test

# 4. Desktop-mode smoke validation (launches Desktop scene, verifies Normal height, logs diagnostics, exits)
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --path . -- --desktop --desktop-smoke-test

# 5. Export standalone Windows build
& 'C:\godot\Godot_v4.7-stable_mono_win64_console.exe' --path . --export-release 'Windows Desktop' artifacts/desktop-buddy/DesktopBuddy.exe
```

Interactive / editor launches:

```powershell
# Launch Character Lab
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --path .

# Launch Desktop Mode (supports --safe-mode, --no-always-on-top, --reset-desktop-settings, --context-debug, --application-debug)
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --path . -- --desktop

# Open in Godot Editor
& 'C:\godot\Godot_v4.7-stable_mono_win64.exe' --editor --path .
```

## Required Validation

After relevant changes, run:

1. The normal build (`dotnet build DesktopBuddy.csproj`).
2. Existing deterministic smoke tests (`-- --smoke-test`).
3. Desktop-mode smoke validation (`-- --desktop --desktop-smoke-test`, plus exported `.exe` verification if export/desktop integration changed) when desktop behavior is affected.

Report anything requiring manual visual or Windows desktop integration testing separately (see `docs/milestone*-manual-tests.md`).

## Multi-Agent & Shared-State Rules

- Do not run multiple writing agents concurrently when they may touch shared Godot scenes (`scenes/`), project configuration (`project.godot`, `DesktopBuddy.csproj`, `export_presets.cfg`, `NuGet.Config`, `config/`), runtime state, or smoke-test infrastructure.
- Log architectural changes, environment/config changes, and handoff notes in `docs/AGENT_LOG.md`.
