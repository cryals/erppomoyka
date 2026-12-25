# SwkWebUI Agent Guidance

This directory holds the SPACE-WEB-KIT (SWK) React/TypeScript/SCSS SPA and vendored `@swk/components` + `@swk/design-system` packages compiled into `Resources/SwkWebUI/` for the SS14 client (`Robust.Client.WebView`).

## Mandatory Skill

Before creating or editing any view, component usage, bridge message, or style here, read `.agents/skills/swk-webui/SKILL.md` and the applicable references under `.agents/skills/swk-webui/references/`.

## Core Rules

- Build components using `@swk/components` and semantic `--swk-*` tokens from `@swk/design-system`; do not hand-roll raw `<select>`, `<table>`, or fake tab controls.
- Never redefine or override reserved `.swk-*` component classes in `src/styles/app.scss`; scope view-specific CSS under a unique view prefix (e.g. `.swk-v-<view>__*`).
- Never reference external internet URLs (fonts, images, CDNs) - `SwkWebViewHost` blocks all non-`http://swk.local` traffic.
- Build and verify with `pnpm build` (runs `tsc --noEmit && vite build` into `../Resources/SwkWebUI`).
- Never add `SPDX-` headers unless explicitly requested, and do not add Arcane edit markers in this Arcane-owned directory.
