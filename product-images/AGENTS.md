# Prototype Instructions

Run the local server yourself and open the preview in the browser available to this environment. Do not give the user server-start instructions when you can run it.

Before making substantial visual changes, use the Product Design plugin's `get-context` skill when the visual source is unclear or no longer matches the current goal. When the user gives durable prototype-specific design feedback, preferences, or decisions, record them in `AGENTS.md`.

When implementing from a selected generated mock, treat that image as the source of truth for layout, component anatomy, density, spacing, color, typography, visible content, and hierarchy.

## Approved visual direction

- Use the airy white and pale-blue concept selected by the user.
- Use the user's original `目あき：口あき.png` character art directly; never redraw or restyle it.
- Do not show a Windows 11 badge or platform label in the artwork.
- Keep the message simple: `画像1枚から、すぐ動く。`
- Produce both a landscape X image and a square BOOTH product image from the same editable source.
- The BOOTH gallery continues with five square feature images in this order: quick start, expressions, audio sources, OBS capture, and convenience/continuity.
- Keep each gallery image focused on one purchasing question and reuse the same centered headline, pale-blue background, cards, typography, and footer lockup.

Build app UI in `src/`. Keep `.openai/hosting.json`, `worker/index.js`, `scripts/prepare-sites-build.mjs`, and `tests/sites-worker.test.mjs` intact so the same local prototype can be handed to Sites. Before a Sites handoff, run `npm run build` and `npm run test:sites`; the build must leave `dist/client/index.html`, `dist/server/index.js`, and `dist/.openai/hosting.json`.
