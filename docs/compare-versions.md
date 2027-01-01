# Compare versions (R4)

[العربية](compare-versions.ar.md)

The field builder can show what changed between two versions of a field, or between two revisions of one of its
displays, in a window beside the builder. The window only reads: it restores nothing. To bring an old display revision
back, the Displays tab still has "Copy into the draft".

## Opening it

| Where | Button | What it compares first |
|---|---|---|
| The builder's header (a field published at least once) | **Compare versions** | The saved draft against the newest version when the draft has changes; else the newest version against the one before it |
| The Displays tab (a display published at least once) | **Compare revisions** | The revision shown against the draft (or the newest revision against the draft) |

The window is a MudTail window (`Module.DynamicFields/compare-versions`): you can move it, resize it, minimise it and keep
working in the builder. It compares what is **saved**. When the builder has unsaved changes, the window says so: save
the draft, then click **Compare** again.

Pick the two sides in **Older** and **Newer** (each version or revision with its date and author, and the draft), use
**Swap** to turn them round, and **Compare**.

## The Changes tab

A sentence first ("Version 2 → Draft: 5 changes: 1 added, 1 removed, 3 changed, 0 moved."), then chips with the
number of changes per area (each moves the focus to its section), then one section per area:

| Area | What it lists |
|---|---|
| Basics | Title, description, schema.org type, "can be a post", URL prefix, editor dialog, dialect; a display's title and the field versions it fits |
| Values | Values added or removed (by key and label); label, help, schema.org property, translatable, unit |
| Kinds | A value's kind (Text, Choice, Asset, …) |
| Widgets and pickers | A value's widget or picker |
| Search index (x-index) | How Search indexes a value: as, name, facet, sort |
| Validation | Required, multiple, shortest and longest length, smallest and largest value, options, accepted files, lookup binding |
| Groups | A value's group; groups added, removed or renamed |
| Order | Values that moved (one value moved up is one move, not every value it passed) |
| Style | Style values added, removed or changed (values offered, default, type, per screen size) |
| Child fields | Children allowed, how many, and the pinned version |
| Form modes | Modes added or removed; a mode's label, description, groups, whether it shows the style, its values (added, removed, moved) and their widgets; the default mode |
| Device views | A display's device tree added or removed (Default, Mobile, Tablet, Desktop, AMP) |
| Nodes | A display's nodes added, removed, moved (to another parent, or another place) and changed (kind, value shown, shown as, tokens, condition, options, texts) |

Each line says what happened in words (added, removed, changed, moved), the key it is about, which part changed and
the value before and after. Before is struck through and after underlined; screen readers hear "before:" and "after:".
Colour is only a second signal, never the only one.

Nodes are matched by their `id`, which a display keeps across revisions; a node is "moved" when its parent changed or
when it left the longest common order of its parent's nodes.

## The Raw tab

Monaco's diff editor (MudTail, loaded on demand), **side by side** or **inline**, with **Previous change** and **Next
change**. For a field you choose:

- **Node schema**: the schema content made with each side is checked against, in the DynamicFields dialect, as
  `GET /fields/{key}/versions/{n}` gives it (`schema`). The draft's is compiled as the version it would publish, its
  children pinned to their newest published versions.
- **Definition**: each side as stored (the field snapshot: values, style, children, groups, form modes).

For a display, the Raw tab shows its definition: `{ title, fits, trees }`.

JSON reads left to right in both languages. In the editor, Alt+F1 lists its keyboard commands.

## The API

| Method and route (under `/api/dynamicfields`) | Permission | Answer |
|---|---|---|
| `GET /fields/{key}/compare?from=&to=` | `dynamicfields.read` | `FieldComparisonDto`: `{ key, from, to, changes }`; each side `{ side, number, isDraft, publishedAt, publishedBy, definition, schema }` |
| `GET /fields/{key}/displays/{display}/compare?from=&to=` | `dynamicfields.read` | `DisplayComparisonDto`: `{ field, key, from, to, changes }`; each side `{ side, revision, isDraft, publishedAt, publishedBy, definition }` |

`from` and `to` are a version (or revision) number, `draft`, or `latest` (also empty or `0`: the newest). A side that
does not exist is a 404; a side that is not a number, `draft` or `latest` is a 400.

Each change is `{ area, op, path, subject, aspect, from, to }`: `area` and `op` as above (`Added`, `Removed`, `Changed`,
`Moved`), `path` a JSON Pointer into the definition (`/properties/headline/widget`, `/trees/mobile/n12/as`), `subject`
the key of the value, style, mode or node, `aspect` the part that changed (`widget`, `maxLength`, `index`, …) and
`from`/`to` its compact JSON before and after (null: not there). Aspects are compared by their JSON, so a setting added
to values later shows up as a change of the Values area without a code change. Left-out, `null`, `false` and `[]` read
the same, so a version written before a setting existed does not show a change.

Code: `Core/Comparison` (`FieldComparison`, `DisplayComparison`), the use cases `CompareFieldVersions` and
`CompareDisplayRevisions`, and the window `Dialogs/VersionCompareWindow.razor` with its state in `Dialogs/VersionCompare.cs`.

## Accessibility

- The window's tabs are a tablist: arrow keys (mirrored in Arabic), Home and End; the panel is focusable.
- The pickers have visible labels; the sentence summing up the comparison is also announced (a polite live region).
- Area chips are links to their section headings, which take the focus.
- Changes are told by words, strike-through and underline; colour only adds to them. Keys and JSON are marked
  left to right (`bdi dir="ltr"`) inside Arabic text; values are `dir="auto"`, so Arabic labels read correctly.
- The Monaco editor has an accessible name ("Node schema: Version 2 against Draft").
- Not yet checked with a real screen reader (NVDA, Narrator) or by measuring contrast in a browser.
