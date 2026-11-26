# Battle HUD pile and button sprites

The 18 PNGs use raster artwork from the built-in imagegen tool, with `../Piles_Detail.png` as the reference for every call. SVG and shapes assembled from primitives were not used. The export uses raster masks, resampling, placement, and state shading on the generated art. The cyan piece is also generated raster art. Count numerals appear only in the contact sheet.

The draw and discard thicknesses share the same top-card source pixels. Their outlines reuse the generated empty-card art, with the discard card's slant baked into the PNG. Sprite transforms are at 0°. The six button sprites use the same outer alpha mask. The button PNGs retain the existing 164×164 dimensions and are displayed at the requested 84×84 screen pixels.

`layout.json` uses the top-left of the 1920×1080 screen as the coordinate origin. Pile and tag offsets are relative to their anchors as marked. The contact sheet uses the existing battle capture at those positions with counts 7, 3, and 1. The visible gaps above the HP frame in that preview are 12, 13, and 12 screen pixels. The HP frame rectangle follows the estimate in the request. The zero-count tag and number use full opacity, matching the sampled tag faces and numeral brightness in the reference. The count slot uses centered 20 px Segoe UI Bold as the preview and layout value.

## Verification

- Reopened all 18 PNGs and compared every stored RGBA pixel to the export buffer.
- All 16 binary sprites have alpha values of exactly 0 and 255, including the outer edges. Intermediate coverage appears in the two empty outlines.
- Transparent pixels carry neighboring edge RGB. The last column counts adjacent zero-alpha pixels with nonzero RGB after reopening each PNG. The exports use straight alpha.
- Compared 33,479 draw and 18,265 discard pixels inside the top card per family across the three thicknesses. Their RGBA values are identical.
- Compared all six button alpha masks pixel for pixel. The two pressed paper icons move down by exactly 2 PNG pixels before shading.
- Measured a 23 px advance for two bold numerals at the specified 20 px type size. The count slot is 24 px wide.
- Reviewed the 1600×1220 contact sheet on both backgrounds, the 1:1 battle crop, the thickness overlays, and the six 84×84 button states.

| File | PNG px | Alpha | Alpha range | Intermediate alpha pixels | Adjacent transparent pixels with RGB |
| --- | ---: | --- | ---: | ---: | ---: |
| `DrawPile_Thin.png` | 240×260 | Binary | 0–255 | 0 | 721 |
| `DrawPile_Mid.png` | 240×260 | Binary | 0–255 | 0 | 746 |
| `DrawPile_Thick.png` | 240×260 | Binary | 0–255 | 0 | 763 |
| `DiscardPile_One.png` | 240×260 | Binary | 0–255 | 0 | 550 |
| `DiscardPile_Mid.png` | 240×260 | Binary | 0–255 | 0 | 591 |
| `DiscardPile_Thick.png` | 240×260 | Binary | 0–255 | 0 | 630 |
| `DrawPile_Empty.png` | 240×260 | Soft | 0–148 | 2,135 | 1,372 |
| `DiscardPile_Empty.png` | 240×260 | Soft | 0–132 | 1,540 | 1,049 |
| `ExhaustPile.png` | 240×260 | Binary | 0–255 | 0 | 542 |
| `Pile_CountTag.png` | 68×52 | Binary | 0–255 | 0 | 55 |
| `Pile_HoverMark.png` | 68×52 | Binary | 0–255 | 0 | 45 |
| `Pile_FlyCard.png` | 88×120 | Binary | 0–255 | 0 | 24 |
| `Button_Map_Normal.png` | 164×164 | Binary | 0–255 | 0 | 87 |
| `Button_Map_Hover.png` | 164×164 | Binary | 0–255 | 0 | 87 |
| `Button_Map_Pressed.png` | 164×164 | Binary | 0–255 | 0 | 87 |
| `Button_Deck_Normal.png` | 164×164 | Binary | 0–255 | 0 | 87 |
| `Button_Deck_Hover.png` | 164×164 | Binary | 0–255 | 0 | 87 |
| `Button_Deck_Pressed.png` | 164×164 | Binary | 0–255 | 0 | 87 |

## Imagegen prompts

All calls used the built-in imagegen tool with transparent background enabled and the canonical `Piles_Detail.png` as the sole image reference. The blocks contain the submitted prompt text.

### Draw pile thicknesses

```text
Use case: precise-object-edit. Input image is the canonical Project Vertex Piles_Detail game HUD art sheet. Redraw only the named detail from the specified part of that sheet as one isolated game sprite at high resolution. Match its ink, lightly scratched paper fibers, thin warm-gray edging, material and proportions. Keep edges precise and the alpha truly transparent. Do not include any matte, ground, shadows extending outside the silhouette, count tag, numerals, letters, graphic legend or layout. No display mockup. Straight front view except the in-plane discard card slant where explicitly requested. Thin bevels are rendered artwork, not giant metal rails. Fill 80% of the generated frame. Take the card art from the top row first column, thick draw pile. One tall rectangular charcoal-black card stack, realistic subtly embossed paper, delicate pale beveled border with clipped 8px-equivalent corners, and one small sharp four-ray white ink compass star centered on TOP card. Tall front face width:height about 155:187; square to camera, completely flat front face, with six individual underlying repeated edges offset in very small incremental steps down and left. No tag or cyan highlight. Bare unobstructed lower right corner of top card. Match reference tightly.
```

### Discard pile thicknesses

```text
Use case: precise-object-edit. Input image is the canonical Project Vertex Piles_Detail game HUD art sheet. Redraw only the named detail from the specified part of that sheet as one isolated game sprite at high resolution. Match its ink, lightly scratched paper fibers, thin warm-gray edging, material and proportions. Keep edges precise and the alpha truly transparent. Do not include any matte, ground, shadows extending outside the silhouette, count tag, numerals, letters, graphic legend or layout. No display mockup. Straight front view except the in-plane discard card slant where explicitly requested. Thin bevels are rendered artwork, not giant metal rails. Fill 80% of the generated frame. Take the card art from second row first column, thick discard pile. One splayed bundle of seven softly textured pale ivory paper card backs, all with small clipped corners, a small dark four-point star on the top card. Top card slants CLOCKWISE about 13 degrees (top edge slopes downward to right). Its unobstructed portrait rectangular face has width:height 110:158. Remaining cards extend left and slightly down, just like the reference. No tag or cyan highlight. Bare unobstructed lower right corner of top card. Match reference tightly.
```

### Map button

```text
Use case: precise-object-edit. Input image is the canonical Project Vertex Piles_Detail game HUD art sheet. Redraw only the named detail from the specified part of that sheet as one isolated game sprite at high resolution. Match its ink, lightly scratched paper fibers, thin warm-gray edging, material and proportions. Keep edges precise and the alpha truly transparent. Do not include any matte, ground, shadows extending outside the silhouette, count tag, numerals, letters, graphic legend or layout. No display mockup. Straight front view except the in-plane discard card slant where explicitly requested. Thin bevels are rendered artwork, not giant metal rails. Fill 80% of the generated frame. Take only the bottom-left NORMAL map button from the reference. Centered full frontal square octagonal black-ink paper plate, corners precisely clipped by 10 percent, narrow cool-silver beveled edging. Centered pale ivory three-panel folded paper map icon, three angled adjoining panels, clearly shaded creases, exact folded paper style from reference. All three map panels entirely blank. Absence of cross, plus, glyph, or graphic on the map is essential. No cyan. The plate is the full component and has an alpha-cut octagonal silhouette outside it; no shadow outside it.
```

### Deck button

```text
Use case: precise-object-edit. Input image is the canonical Project Vertex Piles_Detail game HUD art sheet. Redraw only the named detail from the specified part of that sheet as one isolated game sprite at high resolution. Match its ink, lightly scratched paper fibers, thin warm-gray edging, material and proportions. Keep edges precise and the alpha truly transparent. Do not include any matte, ground, shadows extending outside the silhouette, count tag, numerals, letters, graphic legend or layout. No display mockup. Straight front view except the in-plane discard card slant where explicitly requested. Thin bevels are rendered artwork, not giant metal rails. Fill 80% of the generated frame. Take only the second NORMAL button from bottom-left of reference. Centered full frontal square octagonal black-ink paper plate, corners precisely clipped by 10 percent, narrow cool-silver beveled edging. Centered pale ivory three-card fan icon, flat paper cut-out look, three portrait cards with very subtle card-to-card shade. Match reference. No cyan. The plate is the full component and has an alpha-cut octagonal silhouette outside it; no shadow outside it.
```

### Exhaust pile

```text
Use case: precise-object-edit. Input image is the canonical Project Vertex Piles_Detail game HUD art sheet. Redraw only the named detail from the specified part of that sheet as one isolated game sprite at high resolution. Match its ink, lightly scratched paper fibers, thin warm-gray edging, material and proportions. Keep edges precise and the alpha truly transparent. Do not include any matte, ground, shadows extending outside the silhouette, count tag, numerals, letters, graphic legend or layout. No display mockup. Straight front view except the in-plane discard card slant where explicitly requested. Thin bevels are rendered artwork, not giant metal rails. Fill 80% of the generated frame. Take only the small dark card pile from third row first column; change the symbol into one thin light gray horizontal erasure line across the middle, about 28 percent of face width, no star. Same material as the larger draw pile. Shape clipped corners, barely offset single layer behind, upright, small beveled edges.
```

### Count tag

```text
Use case: precise-object-edit. Input image is the canonical Project Vertex Piles_Detail game HUD art sheet. Redraw only the named detail from the specified part of that sheet as one isolated game sprite at high resolution. Match its ink, lightly scratched paper fibers, thin warm-gray edging, material and proportions. Keep edges precise and the alpha truly transparent. Do not include any matte, ground, shadows extending outside the silhouette, count tag, numerals, letters, graphic legend or layout. No display mockup. Straight front view except the in-plane discard card slant where explicitly requested. Thin bevels are rendered artwork, not giant metal rails. Fill 80% of the generated frame. Draw only the little blank charcoal number tag from lower right of the upper right draw pile. Render at high magnification as isolated wide landscape chip, width to height about 34:26. The LEFT edge is one long rising slash from the bottom-left to the higher-left point about one third across the top edge. The top and bottom are horizontal, right edge vertical with a small clipped corner at bottom right, narrow dark gray/silver bevel, charcoal paper face. Do not put anything at all on its face. No cyan, no white symbols, no numbers.
```

### Hover accent

```text
Use case: precise-object-edit. Input image is the canonical Project Vertex Piles_Detail game HUD art sheet. Redraw only the named detail from the specified part of that sheet as one isolated game sprite at high resolution. Match its ink, lightly scratched paper fibers, thin warm-gray edging, material and proportions. Keep edges precise and the alpha truly transparent. Do not include any matte, ground, shadows extending outside the silhouette, count tag, numerals, letters, graphic legend or layout. No display mockup. Straight front view except the in-plane discard card slant where explicitly requested. Thin bevels are rendered artwork, not giant metal rails. Fill 80% of the generated frame. Draw only the small separate teal accent from the lower right of the reference hover button, enlarged as a crisp tiny right-angle triangle in a very bright cyan teal only. Its two short legs are bottom (horizontal) and right (vertical), the diagonal runs from the bottom left to the upper right. The original uses one narrow dark teal bevel and a small lighter cyan reflection. One isolated solid connected triangle with transparency all around, no plate, no words, no stars, no other piece, no icons, no shadow.
```

### Shuffle card

```text
Use case: precise-object-edit. Input image is the canonical Project Vertex Piles_Detail game HUD art sheet. Redraw only the named detail from the specified part of that sheet as one isolated game sprite at high resolution. Match its ink, lightly scratched paper fibers, thin warm-gray edging, material and proportions. Keep edges precise and the alpha truly transparent. Do not include any matte, ground, shadows extending outside the silhouette, count tag, numerals, letters, graphic legend or layout. No display mockup. Straight front view except the in-plane discard card slant where explicitly requested. Thin bevels are rendered artwork, not giant metal rails. Fill 80% of the generated frame. Draw ONE floating blank ivory card from the shuffling inset, upright and seen straight-on with rotation 0 degrees, isolated. Width to height 44:60, small clipped corners, very detailed subtle ivory paper fibers, central slender four-point muted gray compass star like discard. One layer. Bare cream surface without any marks except the center star. White paper card with barely shaded thickness. Full crisp outline.
```

### Empty pile outlines

```text
Use case: precise-object-edit. Input image is the canonical Project Vertex Piles_Detail game HUD art sheet. Redraw only the named detail from the specified part of that sheet as one isolated game sprite at high resolution. Match its ink, lightly scratched paper fibers, thin warm-gray edging, material and proportions. Keep edges precise and the alpha truly transparent. Do not include any matte, ground, shadows extending outside the silhouette, count tag, numerals, letters, graphic legend or layout. No display mockup. Straight front view except the in-plane discard card slant where explicitly requested. Thin bevels are rendered artwork, not giant metal rails. Fill 80% of the generated frame. Take only the empty thin outline of an upright clipped-corner tall card from row 1 empty column. Bare translucent pale neutral-gray single stroke, 1.0 percent of height thick, interior absolutely transparent and exterior absolutely transparent. Upright flat front view, proportions 155:187. No solid interior, background, board, tag, color accents, words or inner symbols. Whole outline as a single isolated piece.
```
