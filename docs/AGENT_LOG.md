# Agent Handoff Log

## 2026-11-30 — Documentation unification (`chore/unify-agent-docs`)

- **Agent:** Gemini 4 Hydrogen (via Paseo worker)
- **Project state at baseline:**
  - **Milestone 10.1 + Context Detection (`ab1045e`, `e821ca5`):** Godot 4.7 Mono (`Godot.NET.Sdk/4.7.0`), C# 12 targeting `net8.0-windows10.0.19041.0` (`UseWindowsForms=true`).
  - **Runtime & UI:** `scenes/character_lab.tscn` (`CharacterLab`) and `scenes/desktop_buddy.tscn` (`DesktopBuddy`) share `CharacterRuntime` loading package definitions from `characters/buddy-01/`.
  - **Context & Application Detection:** `src/Context/` (`ApplicationIdentity.cs`, `ContextDetection.cs`, `MediaSessionProvider.cs`, `ContextDetectionValidation.cs`) and `config/` (`application-profiles.json`, `context-detection.json`) are integrated into `DesktopBuddy` and `CharacterLab`, with deterministic checks run via `--smoke-test` (`ValidateRuntime` -> `DesktopModeValidation.Validate` -> `ContextDetectionValidation.Validate`).
  - **Export target:** `export_presets.cfg` configures `"Windows Desktop"` -> `artifacts/desktop-buddy/DesktopBuddy.exe`.
- **Changes made:**
  - Fact-checked and updated `AGENTS.md` as the single source of truth (updated .NET target details, added verified `--desktop --desktop-smoke-test` and `--export-release` commands, documented `config/` and `src/Context/`, and removed stale `Sol` / `luna_worker` agent-name references while preserving shared-resource concurrency rules).
  - Created `CLAUDE.md` pointing exclusively to `@AGENTS.md`.
  - Created `docs/AGENT_LOG.md` with this initial baseline entry.
- **Gotchas / Notes:**
  - `dotnet` and Windows Godot 4.7 Mono (`C:\godot\Godot_v4.7-stable_mono_win64_console.exe`) are not available in this Linux worktree environment; build/smoke verification commands were verified against source/config files only and not executed here.
- **Next steps:**
  - Review and merge `chore/unify-agent-docs` into `main` when ready.
