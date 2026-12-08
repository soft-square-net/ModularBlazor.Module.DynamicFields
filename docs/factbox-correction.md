# Factbox and correction blocks

[العربية](factbox-correction.ar.md)

Two starter blocks for newsrooms (proposal #20): a box of key facts beside the story, and an editor's correction,
update or clarification note. Both are ordinary starter fields: every starter body and section holds them, a tenant
installs them with the library (or the body upgrade installs them with the body), and they travel in packs and exports
like any field.

## `block.factbox`

schema.org type `WPSideBar` (a `WebPageElement`).

| Value | Kind | Notes |
|---|---|---|
| `title` | Text, required, ≤ 120 | The box's heading (schema.org `name`); also the `aside`'s accessible name. |
| `items` | Text, required, Multiple, ≤ 300 each | One short fact each, e.g. `Founded: 1952`. A list of short texts, not label/value pairs: DynamicFields has no object kind, and "Label: value" reads the same in both languages. |
| `source` | Text, ≤ 300 | Where the facts come from. |

Style: `tone` (default, muted, accent, inverse), `background` (a theme color, typed token) and `width`.

## `block.correction`

schema.org type `CorrectionComment` (a `Comment`).

| Value | Kind | Notes |
|---|---|---|
| `kind` | Choice, required | `correction`, `update` or `clarification`; picked in the editor, never typed. |
| `text` | Text, required, ≤ 1000 | What was wrong and what is right, or what changed (schema.org `text`). |
| `date` | Date, required | When the note was added (schema.org `datePublished`). |

Style: `spacing`. No new validation codes: a wrong kind, a missing value or a bad date use the existing ones.

## Rendering (DynamicFields.Rendering)

The starter `default` displays, the same markup on web and AMP pages (nothing AMP forbids):

```html
<aside data-df-field="block.factbox" data-df-box="sidebar" aria-label="Key facts" data-mb-tone="accent">
  <div data-df-node="stack" data-df-id="factbox">
    <h2 data-df-property="title">Key facts</h2>
    <ul data-df-property="items" data-df-list=""><li>Deficit: 3.1%</li><li>…</li></ul>
    <div data-df-node="row" data-df-id="source-line"><span data-df-node="text">Source:</span><p data-df-property="source">…</p></div>
  </div>
</aside>

<aside data-df-field="block.correction" data-df-box="note" role="note" data-df-note="correction">
  <div data-df-node="stack" data-df-id="correction">
    <div data-df-node="row" data-df-id="correction-head">
      <span data-df-node="text" data-df-id="label-correction" data-mb-weight="bold">Correction</span>
      <time datetime="2026-12-01" data-df-property="date">1 December 2026</time>
    </div>
    <p data-df-property="text">…</p>
  </div>
</aside>
```

- A block whose schema type is `WPSideBar` renders as `aside` named by its title; a `CorrectionComment` as
  `aside role="note"` with `data-df-note` set to its kind. In a preview both also carry `data-df-preview-card`.
- The labels ("Source:", "Correction", "Update", "Clarification") are the display's own `text` nodes in Arabic and
  English; the correction's label node shows only for its kind (`if: { equals: { kind: … } }`).
- New display view: a Text value may be shown `as: "list"` (`ul[data-df-list] > li`, one item per value).
- Right to left: the page's `dir` applies; the markup has no left or right of its own.

## JSON-LD

- Factbox: nothing. Its facts repeat the story, so none of its values goes to `articleBody` (only `title` maps, to
  `name`, which the body text does not take).
- Correction: corrections and clarifications go on the post as `correction`:
  `{ "@type": "CorrectionComment", "text": "…", "datePublished": "2026-12-01" }` (one object, or a list when there are
  several). An update is left out: it is not a correction, and the post's `dateModified` says it changed.
Both JSON-LD builders do this: Core's `JsonLdBuilder` (the `/content/jsonld` endpoint) and Rendering's `PageJsonLd`.
