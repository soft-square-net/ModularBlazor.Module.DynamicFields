# Withdrawn files (MD3 takedown)

[العربية](withdrawn-assets.ar.md)

When a file is withdrawn in Storage, Content makes a system correction of each live post that holds it: the file id in
the asset value becomes a placeholder.

```json
{ "withdrawn": { "reason": "legal|rights|editorial", "at": "2026-12-05T00:00:00Z" },
  "mediaId": "<media item id or null>", "itemId": "<storage item id>", "width": 1200, "height": 675 }
```

No file address, caption, alt or credit. `width` and `height` are optional, but come together.

## Validation

The placeholder is a valid value in both engines, so the published revision that carries it stays valid. An editor has to
replace it before the next publish:

| Check | A placeholder is |
| --- | --- |
| `POST /content/validate`, `POST /content/validate-node` | a warning |
| `POST /content/validate?publish=true` | an issue |

Whoever publishes (Content) has to ask with `publish=true`, or check this itself. A required caption or alt of a withdrawn
file is not reported as missing.

## Rendering

| View | Output |
| --- | --- |
| Default, Mobile, Tablet, Desktop | a `div` with `aspect-ratio` (the display's crop, else the file's size, else 16:9) |
| AMP | a responsive `amp-layout` of the same size; no `amp-img` |

The box says "Image withdrawn" or "صورة محجوبة" (video, audio and download values have their own words), sets `lang` and
`dir`, and holds no link and no file address. Images and videos are `role="img"` with an `aria-label`. The colors are the
variables `--df-withdrawn-bg` and `--df-withdrawn-fg`, with fallbacks of at least 7:1 contrast.

An AMP page takes no `style` attribute, so the AMP box is styled by `WithdrawnAsset.AmpCss` in `<style amp-custom>`.
`PageDocument` adds it when the page holds a box; a host that writes its own AMP head adds it itself.

The renderer does not hide caption, alt or credit values next to the file: Content removes them when it writes the
placeholder.

## JSON-LD and social tags

The withdrawn file is left out. A media block whose own file is withdrawn is left out as a whole. A withdrawn lead image
gives no `og:image` or `twitter:image`.

## The editor

The value shows the placeholder with the reason, **Replace…** (the asset picker; without one, the id field returns) and
**Remove**. Saved untouched, the placeholder stays as it was.
