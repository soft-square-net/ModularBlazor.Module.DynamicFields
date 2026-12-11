# Template library: what DynamicFields provides

The designer's field templates are DynamicFields displays. DynamicFields keeps their data and permissions; the
designer and other modules reach them only through the `dynamicfields.displays` lookup and two registered dialogs
([العربية](template-library.ar.md)).

## Display metadata

All optional, kept in the draft and in each published revision, so revisions version them like the trees:

| Field | Shape | Limits |
| --- | --- | --- |
| `description` | `{ "ar": "…", "en": "…" }` | up to 300 characters per language |
| `tags` | `["مقال-طويل", "photo"]` | up to 12; words of letters (any script) and digits joined by `-`; lower-cased |
| `previewAssetId` | a Storage file id (GUID) | a curated preview image; without it the library draws a live or skeleton preview |

`origin` is derived, never stored: `starter` (installed by a system pack), `mine` (created by the caller), `tenant`.

## Permission `dynamicfields.displays.draft`

Create a new display as a draft only (`POST /fields/{key}/displays`), never change or publish one.
`dynamicfields.displays` includes it. Give it to the default roles that hold `contentdesigner.arrange` (Designer,
Desk editor). DynamicFields never checks a Content Designer permission.

## Dialog `Module.DynamicFields/pick-display` (`picker:display`)

Needs `dynamicfields.read`. Opens in Arabic and RTL when the UI is Arabic.

```jsonc
// parameters: PickerParameters
{ "multiple": false, "selected": ["block.image/card"], "values": ["block.image"] } // values[0]: the field key (required)
// result: PickerResult
{ "ids": ["block.image/side-by-side"],
  "items": [{ "id": "block.image/side-by-side", "text": "جنبًا إلى جنب", "detail": "side-by-side" }] }
```

Ids are `{field}/{display}`, the keys of `dynamicfields.displays`. Cancel returns no result.

## Dialog `Module.DynamicFields/save-display-draft` (`editor:display-draft`)

Needs `dynamicfields.displays.draft` or `dynamicfields.displays`. The user edits the titles, the description and the
tags; a draft is created and never published.

```jsonc
// parameters
{ "field": "block.image",
  "trees": { "default": { "kind": "stack" }, "amp": { } },   // or "tree": { ... }, saved as Default
  "title": { "ar": "جنبًا إلى جنب", "en": "Side by side" },  // suggested titles
  "description": { "ar": "…" }, "tags": ["long-read"],        // optional suggestions
  "key": null,                                                 // optional; null: made from the English title
  "culture": "ar", "dir": "rtl" }                              // optional; default: the UI's culture
// result
{ "field": "block.image", "key": "side-by-side", "id": "block.image/side-by-side",
  "title": { "ar": "جنبًا إلى جنب", "en": "Side by side" }, "published": false }
```

## Skeleton previews

`DynamicFields.Rendering` has `SkeletonRenderer` and the `<DisplaySkeleton>` component: they draw a display tree as
placeholders in the browser (bars for text, boxes at the asset's aspect ratio, containers keeping their layout), in
Arabic and RTL by default.
