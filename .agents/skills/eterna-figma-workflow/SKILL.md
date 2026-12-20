---
name: eterna-figma-workflow
description: Use when translating an authorized Eterna Figma design into Razor/CSS or reviewing design tokens, responsive behavior, component mapping, and visual fidelity.
---

# Eterna Figma and design-to-code workflow

1. Use this workflow only when a Figma file/design is supplied or an authorized Figma connection is available. This skill does not install, connect, or configure a plugin.
2. Read `src/Eterna.Web/AGENTS.md`; inspect current design tokens, reusable Razor components, breakpoints, and motion conventions before proposing code.
3. Map design variables to existing Eterna tokens and components first. Preserve Coolvetica/IBM Plex, `#CDEA80`/`#262626`, custom CSS, and the current Razor/JavaScript stack.
4. Identify desktop, tablet, and mobile states, keyboard/focus behavior, semantic structure, and reduced-motion expectations before implementation.
5. Call out any design request that conflicts with accessibility, established brand rules, or the existing architecture. Do not silently invent missing responsive states or interactions.
6. Compare the implemented page with the supplied frames at representative viewports and report visual differences. State clearly when verification used screenshots/emulation rather than physical hardware.

Canonical references: `src/Eterna.Web/wwwroot/css/tokens.css`, shared Razor components/layouts, page-specific CSS/JS, and root `AGENTS.md`.
