# A file's caption, alt and credit: Media's or the content's own (MD2)

Arabic: [asset-texts.ar.md](asset-texts.ar.md).

Media keeps one description, alternative text, caption and credit per language for every file. A content that shows the
file (an image block, a post's main image) can use them or say something else:

- **An empty value inherits** Media's text for the file, in the page's language.
- **A filled value overrides** it. Every caption, alt and credit written before MD2 is such an override: nothing is
  migrated, those posts keep showing exactly what they showed.
- **A required alt is satisfied by either side**: the content's own, or Media's.

An image's alternative text, description and keywords can be edited together, in one dialog:
[image-field.md](image-field.md).

## Which values are a file's texts ("slots")

For a single (not list) Asset value `image` of a field, the first match of:

| Text | Value |
| --- | --- |
| alt | `imageAlt`, else `alt`, else (an `ImageObject` field) the value published as schema.org `description` |
| caption | `imageCaption`, else, when the field has only this one file value, `caption` or the value published as `caption` |
| credit | `imageCredit`, else, with one file value, `credit` or the value published as `creditText` |

Only single Text or RichText values can be slots. A list of files has none (each file would need its own). The starter
`block.image` has all three (`alt`, `caption`, `credit`); `post.*`'s `image` has `imageAlt`. The rule lives in two
places that are kept the same: `AssetTexts` (DynamicFields.Rendering) and `ContentAssetTexts` (Core).

## Values stay file ids; the published revision pins

A draft's file value is still the file id (= its Media item id), so every reader of contents (Content Designer, Readers,
exports) keeps working. When **Content** publishes a post it writes, into each published content node, the file version
it went live with and Media's texts at that moment:

```json
"$assets": {
  "0193…": { "fileVersion": 3, "texts": { "ar": { "alt": "…", "caption": "…", "credit": "…" }, "en": { … } } }
}
```

That is what readers see until the post is republished or taken down: a new file version, or a changed Media text, does
not change a published post. The pins are not a value of the field: checks skip `$assets`, a draft made from a published
revision drops it (`AssetPins.Strip`).

## Where the texts are resolved

- **Rendering** (`DisplayPageRenderer`, pages and lists): `AssetPins.Resolve` fills each empty slot from the pins in the
  page's culture (`ar-EG`, then `ar`; never another language, which a screen reader would read wrongly). The host asks
  Storage for the pinned versions: `AssetPins.Versions(root)` → Storage's `?fileVersion=` (see Storage's "Pinned
  versions").
- **JSON-LD** (`JsonLdBuilder`): the same, in `JsonLdOptions.Language`.
- **Checks** (both engines): an empty slot whose file is set is not "missing" when it is required; Content checks it at
  publish, when it knows Media's text.

## The edit form

An empty slot whose file is set shows Media's text **greyed**: as the control's placeholder and as a note under it,
"From Media: …", which the control is described by (`aria-describedby`), so a screen reader reads it with the label. A
filled slot shows Media's text beside it with a **Use Media's** button (its accessible name says which value: "Use Media's
Caption instead of this text") that empties the value. The texts come from Media's `POST api/media/files` (best effort:
without Media, or without `media.access`, the note says the published post takes Media's text, and nothing is blocked).

The note is secondary text, not disabled text, so it keeps the theme's contrast; it is italic with `dir="auto"` and the
text in `<bdi>`, so an English credit reads right in an Arabic form.
