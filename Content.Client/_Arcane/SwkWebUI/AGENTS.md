# SwkWebUI C# Host & Windows Agent Guidance

This Arcane-owned directory holds the C# SPACE-WEB-KIT WebUI host, sandbox-safe JSON layer, sprite capture pipeline, anti-artifact skeleton overlay, client CVars, and `SwkWindow` adapters.

## Mandatory Skill

Before creating or editing files here, read `.agents/skills/swk-webui/SKILL.md` and:
- `.agents/skills/swk-webui/references/legacy-to-webui-migration.md` for migrating Legacy `BoundUserInterface` / `BaseWindow` / `UIController` / `EUI` screens;
- `.agents/skills/swk-webui/references/runtime-bridge-and-constraints.md` for `http://swk.local/*` endpoints, sprites, CVars, and SS14 Sandbox / CEF constraints.

## Core Invariants

- Never use `System.Text.Json`, reflection, `System.Uri`, or `System.UriKind` (rejected by SS14 client sandbox `res.typecheck`). Use `SwkJsonWriter` / `SwkJsonParser` and manual string parsing.
- Always pass bare MIME types (`text/html`, `text/javascript`, `text/css`, `image/png`) without `; charset=utf-8` to CEF responses.
- Never mutate UI trees synchronously inside `FrameUpdate`; wrap UI mutations in `UserInterfaceManager.DeferAction(...)`.
- On BUI fallback to Legacy, always detach `OnClose -= Close` before closing the SWK window and create the legacy window via `this.CreateFallbackWindow<T>()`.
- Every class with `[Dependency]` fields must be `partial` and fields must not be `readonly`.
- Never modify `RobustToolbox/` or add `SPDX-` lines unless explicitly requested.
