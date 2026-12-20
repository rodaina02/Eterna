---
name: eterna-frontend
description: Use when changing Eterna Razor pages, design system, CSS, JavaScript, GSAP/ScrollTrigger animation, responsiveness, accessibility, or brand presentation.
---

# Eterna frontend and design system

1. Read `src/Eterna.Web/AGENTS.md`; inspect the target page, its content catalog, shared layout/components, and relevant CSS/JS before editing.
2. Preserve brand identity: lime `#CDEA80`, charcoal `#262626`, Coolvetica display type, IBM Plex support type, and the established editorial/cinematic visual language.
3. Keep Razor Pages, custom CSS, vanilla JavaScript, and the bundled GSAP 3/ScrollTrigger system. Do not add Bootstrap or a frontend framework.
4. Preserve responsive layouts, keyboard operation, focus behavior, semantic markup, contrast, and reduced-motion handling. Scope animation selectors and clean up ScrollTriggers/listeners consistently with neighboring code.
5. Keep `/design-system` unlinked, `noindex`, and unavailable in Production. Do not change routing or indexing behavior casually.
6. Verify with focused tests and, when browser tooling is authorized/available, inspect relevant viewport and interaction states. Distinguish browser emulation from physical-device validation.

Canonical references: `src/Eterna.Web/wwwroot/css`, `src/Eterna.Web/wwwroot/js`, page content catalogs, `NavigationCatalog`, and `docs/codex-onboarding.md`.
