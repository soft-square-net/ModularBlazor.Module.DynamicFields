# The field builder: stepper, form modes, preview, find and filter (DynamicFields v2, P3)

[العربية](stepper-builder.ar.md)

P3 turns the field builder into a stepper like Drupal's "Add field" flow, adds **form modes** (named editor layouts),
moves the preview into a window you open when you want it, and adds a **Find and filter** step for how Search indexes
each value.

## The steps

| # | Step | What you do |
|---|---|---|
| 1 | Basics | Key (new fields only), title, description, whether a post can be made of it and its URL prefix; under *Advanced*, another module's editor dialog, picked from those that declare `editor:content` |
| 2 | Schema.org type | The type of content (NewsArticle, ImageObject, …); its suggested values can be added in one click |
| 3 | Values | What an author fills in; each value has its own flow (below) |
| 4 | Rules | Optional: calculated values, when a value shows, can be changed or is required, validation and comparisons ([value rules](field-rules.md)) |
| 5 | Style | Theme choices (typed style, P2) |
| 6 | What it can contain | Child fields and how many |
| 7 | Form modes | Named editor layouts besides the whole form |
| 8 | Find and filter | Which values Search indexes, and how |
| 9 | Review and publish | A summary, what still needs attention (each item links to its step), Create / Save / Publish |

A **new field** is a stepper: Back and Next under each step, the current step marked for screen readers
(`aria-current="step"`), Create on the last step. An **existing field** shows the same steps as **tabs** (arrow keys,
Home and End; mirrored in Arabic), with Save draft and Publish in the page header. Each step shows a count, ✓ when it is
done and ! when something needs attention. Moving to a step puts the focus on its heading ("Step 3 of 9: Values").

### A value's own flow

Open a value in the Values step to go through its parts (tabs, arrow keys):

1. **Kind**: label, key, kind, schema.org property, group, required, list, translated.
2. **Settings**: what the kind has: lengths, range, options, accepted files, the list (lookup) binding, the people
   picker's starting unit.
3. **Widget and picker**: the control in the whole form, and for Asset, Keyword and Term values the picker dialog the
   value prefers.
4. **Help**: the help text shown under the value.

### Widgets

| Kind | Widgets (first = default) |
|---|---|
| Text (one value) | `input` (one line), `textarea` |
| Integer, Decimal (one value) | `input`, `slider` (needs a minimum and a maximum) |
| Boolean (one value) | `checkbox`, `switch`, `radios` (Yes / No) |
| Choice | `select`, `radios`, `buttons`; a list: `checkboxes`, `buttons` |
| Asset, Keyword, Term | `picker` (Choose… beside the id), `id` (typed only); one asset also `player` (the video player, the default when it accepts videos only) |
| Others (rich text, dates, web address, lookup, person; lists of text or numbers) | one fixed control |

A value's `widget` and `picker` are stored on the value (`FieldProperty.Widget`, `FieldProperty.Picker`) and compiled
into the version schema as the `ui` vocabulary's `widget` and `picker` keywords. The server refuses a widget the kind
does not have, a slider without both limits, and a picker on another kind or that is not a dialog id.

**Pickers**: the picker list offers the dialogs in your catalog that provide the kind's capability
(`picker:asset`, `picker:keyword`, `picker:term`), then the dialogs known by id (`Module.Media/pick-asset`,
`Module.Storage/pick-files`, …). A preferred picker that is not installed for an editor falls back to that list; with no
picker at all, the id is typed.

## Form modes

A form mode is a smaller or rearranged editor for the same field: a quick edit with the headline and the image, a Studio
panel, an SEO form. Each mode chooses:

- the **values** it shows, in its **order**, each with its own **widget** in that mode (or the value's own);
- for a root field, the **groups** it shows and their order (a value always shows under its own group);
- whether the **style** section shows.

The **whole form** (`full`) always exists: every value, in the field's order, with its own widget, and the style. A field
has at most 10 modes besides it. Keys are lowercase words joined by `-` (`quick`, `studio-panel`); `full` is reserved.

**Which mode an editor opens with**: the caller's (a dialog opened with `mode`, for example by a Studio panel), else
**the editor's own last choice for that field**, else the field's **default mode**, else the whole form. The choice is
made with the switcher in every editor's header and kept **per user and per field on the server**, through the Platform's
user preferences (module `dynamicfields`, key `form-mode:{fieldKey}`, value the mode's key). Choosing the field's
default forgets the preference, so a later change of the default applies. Shift roles never set it.

**Content is unchanged by modes**: content always holds every value, and the server checks all of them. Values a mode
leaves out keep what they had. When a required value is not in the mode and is empty, the editor says so above the form
with a **Show the whole form** button, and issues on hidden values are listed below the form with their labels.

In the compiled schema, modes are the root's `formModes` (`[{ key, title, values: [{ key, widget? }], groups?, style,
description? }]`) and `defaultFormMode`, in the `ui` vocabulary.

> Platform version: the module still builds against Platform 1.0.0-preview.15, which does not have
> `IUserPreferences` (Platform preview.21). `PlatformFormModePreferences` finds the host's `IUserPreferences` at run
> time; on an older host the choice is kept for the session only, and the switcher says so. Once the module pins
> preview.21 or later, that class becomes direct calls (its comment shows them).

## Preview on demand

The preview is hidden while you build. **Preview** in the step bar opens a **non-modal MudTail window** (dialog
`Module.DynamicFields/field-preview`): you can move, resize and minimise it, and keep editing the builder. The window
follows the unsaved draft on every change (values typed in it carry over), has the form mode switcher, **Check required
values**, and the schema.org data (JSON-LD) the values become, built only while that part is open. **Close preview** (or
leaving the page) closes it. Nothing typed in the preview is saved.

## Find and filter

Marks the values Search indexes so posts can be found, filtered, counted and sorted by them (Desk queues, section
listings, "breaking news without an image"). Per value: **Indexed as** (keyword, text, number, date, or only whether it
is filled in, depending on the kind), **Search name** (empty: `{fieldKey}.{valueKey}`), **Facet** and **Sort**. This edits
the `x-index` keyword of the `index` vocabulary (D1).

The limits are shown and enforced as you edit, and checked again by the server:

| Limit | Why |
|---|---|
| At most 20 indexed values per field | every indexed value is a column in the tenant's search index |
| A Search name once per field, never nested in another (`a.b` beside `a.b.c`) | names become object paths in the index |
| Facet never on full text; sort only on keyword, number and date | facets need exact values; sorting needs an order |
| One type per shared name across the tenant's fields; at most 200 names ever published (`DynamicFields:MaxIndexedNames`) | names are shared filters, and old posts keep theirs; checked when the field is published |

Boolean and web address values cannot be indexed; the step says why.

### Names other fields use

The step reads the tenant's Search names (`GET /catalog/index-names`: every indexed value of every field's newest
published version, with its field, value, kind and type, and how many names the tenant uses of its cap), so the
tenant-wide rules show before the field is saved, not only when it is published:

- **Shared names**: under a value whose name other fields use, the step lists them ("News › Author · Person (member) ·
  Exact value"): those values are filtered together.
- **Clashes**: the same name indexed as another type by another field is shown as an error with the field, value and
  kind; when this value's kind can take that type, one button indexes it the same way.
- **Nesting**: a name that is a path above or below another field's name (`desk` beside `desk.review`) is shown too.
- **Picker**: "Share a name with other fields…" lists the names other fields use that this value's kind can take, and
  picking one sets the name and the type, so names are picked, not retyped.
- The meter says how many of the tenant's names (`DynamicFields:MaxIndexedNames`) are in use.

![The step with a shared name, a clash and a nesting](images/find-filter-names.en.jpg)

The field's own published names are left out (a new version may change them). Without the list (an older server, a
failed read) the step works as before, and publishing still checks everything.

## Accessibility

- Keyboard: every step, part and mode control is a button, link or form control; tabs use arrow keys, Home and End
  (mirrored in right-to-left), with one tab stop each; disabled controls say why (`aria-describedby`).
- Screen readers: the stepper marks the current step, tabs mark the selected one, headings take the focus on a step
  change, the index meter and the switcher's note are live regions, choice buttons expose `aria-pressed`, the switch
  widget is `role="switch"`, radio groups and button groups have labels.
- Contrast: warning texts mix the theme's warning color with the text color (the color alone stays on borders and
  backgrounds), so they keep a readable contrast in light and dark themes.
- RTL: layout uses logical properties (`inline-start`, `inline-end`); codes and JSON stay left to right (`dir="ltr"`).
- Motion: the switch and the live badge respect `prefers-reduced-motion`.
