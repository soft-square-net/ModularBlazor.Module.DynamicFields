# Display bundles (export and import)

[العربية](display-bundles.ar.md)

A **bundle** carries displays from one tenant to another, in a file or inside another module's file. ContentDesigner's
design and template files hold one; configuration packs will reuse it. Displays are named by **field key and display
key**, never by a database id.

## The shape (`dynamicfields.displays`, version 1)

```json
{
  "format": "dynamicfields.displays",
  "formatVersion": 1,
  "displays": [
    {
      "field": "block.image",
      "key": "card",
      "revision": 3,
      "title": { "en": "Card", "ar": "بطاقة" },
      "fits": "^1",
      "trees": { "default": { "kind": "value", "property": "image", "as": "image" }, "mobile": null, "amp": null }
    }
  ]
}
```

`revision` is the published revision it came from (0: it was only a draft). A reader refuses a `formatVersion` newer
than it knows and ignores properties it does not know. At most 200 displays.

## Export

`POST /api/dynamicfields/displays/export` `{ "items": [{ "field": "block.image", "key": "card" }] }`
(`dynamicfields.read`) answers `{ bundle, missing }`.

- Each display's newest **published** revision; a display never published goes as its draft, for callers with
  `dynamicfields.displays` only.
- The child displays its `children` nodes name (`displays`, `default`) come with it.
- `missing` lists what was asked for and is not in the bundle: `not-found` or `not-published`.

## Import

`POST /api/dynamicfields/displays/import` `{ bundle, dryRun, replace, expected }` (`dynamicfields.displays`).
Send `dryRun: true` first: it saves nothing and answers one item per display.

| `action` | Meaning |
| --- | --- |
| `create` | The key is free: the display is made, and published when `publish` is true (the file's came from a revision and passes the publishing check) |
| `same` | This tenant's display already shows the same: nothing to do |
| `keep` | A **collision**: a different display has the key. It is kept |
| `replace` | A collision named in `replace`: the file's display is saved as the **draft**. Nothing readers see changes until it is published |
| `blocked` | It can't go here (no such field, or it does not fit the field's versions): left out, with the reason |

- The whole import is **one save**: every display is stored, or none.
- `expected` carries each item's `version` from the preview (-1: it did not exist). A display changed since then
  refuses the import with 409, and nothing is saved.
- A file whose `fits` range names no version of this tenant's field is checked from the field's newest version, and the
  item says so.
- Created and published displays raise `dynamicfields.display-published.v1` as usual.
- Fields themselves are **not** part of a bundle: the tenant needs the same field keys (the starter library, or its own).
