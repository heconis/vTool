# Design QA: vTool v3 product images

## Reference

- Selected direction: airy white and pale-blue concept with a short headline on the left and the first-run setup window on the right.
- User-requested changes: remove the Windows 11 label and replace the generated character with the original `目あき：口あき.png` artwork without redrawing it.

## Captures checked

- `docs/marketing/product-images/vtool-v3-x-1200x675.png`
- `docs/marketing/product-images/vtool-v3-booth-1200x1200.png`
- `docs/marketing/product-images/vtool-v3-booth-02.png`
- `docs/marketing/product-images/vtool-v3-booth-03.png`
- `docs/marketing/product-images/vtool-v3-booth-04.png`
- `docs/marketing/product-images/vtool-v3-booth-05.png`
- `docs/marketing/product-images/vtool-v3-booth-06.png`

## Comparison result

- Visual hierarchy matches the selected concept: brand, headline, short explanation, benefits, then the product screen.
- The approved white/pale-blue palette, soft depth, rounded window treatment, and spacious composition are preserved.
- The Windows 11 badge is absent.
- The user's source character PNG is placed directly with `object-fit: contain`; it has not been AI-redrawn or restyled.
- The X image uses the approved landscape composition. The BOOTH image adapts the same hierarchy to a square crop so the headline remains readable in product listings.
- Japanese copy, controls, and the character remain inside the capture bounds with no visible clipping or overlap.
- Output dimensions are 1200×675 and 1200×1200 as intended.
- Slides 2–6 follow the same brand lockup, headline scale, pale-blue background, card treatment, and centered footer as the approved square cover.
- The gallery sequence answers five distinct questions without repeating the cover: setup effort, expression options, usable audio sources, OBS behavior, and ongoing convenience.
- All six expression examples use the supplied source PNGs directly. Their eyes, mouths, outlines, and transparency are preserved.
- The added square images are all 1200×1200 with no clipped headlines, character faces, labels, or footer content.

final result: passed
