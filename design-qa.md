# Design QA

## Scope

- Source of truth: `docs/design/mockups/*.png`
- Implementation: WPF screens in `src/VTool.App`
- Reference viewport: source images normalized to 1200 x 850
- Captured viewport: 1200 x 850 at 100% Windows display scaling
- Comparison evidence: `artifacts/ui-fidelity/comparison-*.png`
- Implementation captures: `artifacts/ui-fidelity/implementation-*.png`

## States compared

| Surface | Reference | Implementation evidence | Result |
| --- | --- | --- | --- |
| First-run image selection | `first-run-image-empty.png` | `comparison-first-run-empty.png` | Passed |
| First-run microphone selection | `first-run-microphone.png` | `comparison-first-run-microphone.png` | Passed |
| Easy settings | `settings-easy.png` | `comparison-settings-easy.png` | Passed |
| Expressions and images | `settings-expressions.png` | `comparison-settings-expressions.png` | Passed |
| Background and display | `settings-background-display.png` | `comparison-settings-background.png` | Passed |
| Advanced audio | `settings-advanced-audio.png` | `comparison-settings-advanced.png` | Superseded by user feedback; recapture pending |
| About and update | `settings-about-update.png` | `comparison-settings-about.png` | Passed |

The implementation uses the active QA profile, installed audio devices, and live update state. Character artwork, device names, selected expression, audio level, background mode, and update availability therefore differ from the static mockups by design.

## Visual review

- Typography: page titles, section labels, supporting copy, buttons, and sidebar hierarchy follow the mockup scale and weight.
- Spacing: the 230 px sidebar, 470 px settings column, preview column, cards, separators, and setup split layout match the source composition.
- Color: white settings surfaces, pale-blue preview surfaces, blue selection states, borders, disabled states, and informational callouts match the accepted palette.
- Components: navigation, segmented selectors, toggle switches, image cards, expanders, audio meter, primary/secondary buttons, and update cards use one shared visual system.
- Assets: character images are rendered without stretching or white-edge artifacts. The executable, windows, task tray, and About page use the accepted legacy vTool icon assets.
- Copy: visible Japanese labels and guidance follow the accepted mockups, with live-state wording retained where required by the application.

## Interaction and accessibility review

- Sidebar navigation was exercised through Windows UI Automation for all primary sections.
- The first-run restart path was exercised end to end: open settings, request restart, confirm, retain the character output window, and open the setup wizard as a separate window.
- First-run image and microphone states were launched with isolated data roots so the user's current settings were not modified.
- Keyboard-focus presentation remains available through native WPF focus behavior.
- Settings remain a separate owned window and do not replace the OBS-captured character output window.

## Comparison history

1. Initial audit found the functional prototype using generic WPF styling and a different information layout.
2. The first implementation introduced shared tokens, the three-column settings shell, setup split view, preview surfaces, and mockup-aligned cards.
3. Final fixes corrected link and disabled text colors, preview background color, advanced-settings density, the About logo, and the functional first-run restart entry point.
4. Fresh captures were placed beside their matching source images and reviewed at the same normalized viewport.

## Remaining low-priority differences

- P3: the live debug profile had no update available, so the update-available copy differs from that mockup state; the update workflow itself was validated earlier in the release test cycle.

## Post-QA user feedback

The advanced-audio mockup was intentionally refined after hands-on validation. Per-application audio input, automatic/manual threshold calibration, clarified expression image roles, shared visual controls, and the accepted vTool icon were implemented and validated in the Release build.

final result: accepted by user
