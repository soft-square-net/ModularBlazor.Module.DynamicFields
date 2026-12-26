# Typed style (DynamicFields v2, P2)

[العربية](typed-style.ar.md)

A field's style properties are choices from the theme, never CSS. Since P2 each one has a **type** that says what kind
of choice it is, which values it may offer and which control an editor shows.

| Type | Values | Editor control | Stylesheet attribute |
|---|---|---|---|
| `Token` | the property's own list (`full, wide, half`) | a select | `data-mb-{key}` |
| `Color` | theme colors: `primary, secondary, surface, text, muted, accent, inverse, brand-1, brand-2` | swatch, select, **Choose…** (`picker:color`) | `data-mb-fg` / `data-mb-bg` |
| `Font` | theme fonts: `body, heading, serif, sans, mono` | "Aa" sample, select, **Choose…** (`picker:font`) | `data-mb-font` |
| `Scale` | `xs, sm, md, lg, xl, 2xl, 3xl, 4xl` | a select | `data-mb-font-size` |
| `Count` | `1` to `12` | a select | `data-mb-columns`, `data-mb-rows` |

**Colors are theme tokens only** (agreed 2026-11-28). There is no hex value and no inline CSS: a theme color follows the
dark theme, works in AMP and in the Studio. A `custom` token with a checked hex value may come later.

## The base set

`StylePresets` offers, one click each in the builder:

| Key | Type | Notes |
|---|---|---|
| `foreground` | Color | text color, `data-mb-fg` |
| `background` | Color | `data-mb-bg` |
| `align` | Token | start, center, end |
| `font` | Font | default `body` |
| `fontSize` | Scale | responsive, default `md` |
| `weight` | Token | normal, bold; responsive, default `normal`, `data-mb-weight` (shared since 2026-12-08) |
| `radius` | Token | Border radius: none, xs, sm, md, lg, xl, 2xl, 3xl, 4xl, full; responsive, `data-mb-radius` |
| `shadow` | Token | Shadow: none, 2xs, xs, sm, md, lg, xl, 2xl; responsive, `data-mb-shadow` |
| `textShadow` | Token | Text shadow: none, 2xs, xs, sm, md, lg; responsive, `data-mb-text-shadow` |
| `columns` | Count | responsive, default 3 |
| `rows` | Count | responsive |
| `width`, `spacing`, `tone`, `level`, `aspect`, `layout`, `size` | Token | as before |

`radius`, `shadow` and `textShadow` are Tailwind's `rounded-*`, `shadow-*` and `text-shadow-*` utilities: the same names
and the same values, from MudTail's `design-tokens.json`. The renderer writes the attribute, not the class
(`data-mb-radius="lg"` looks like `rounded-lg`), so a value can differ per screen size and works on AMP; editors show the
class name next to each value. A picture directly inside a rounded block takes its corners.

## The model and the API

- `StyleProperty` gains `type` (`Token`, `Color`, `Font`, `Scale`, `Count`; absent means `Token`). Additive: old drafts,
  old versions and old clients read as before.
- A typed property may leave `values` empty: it then offers its type's whole set. It may list part of the set instead.
  Once saved, `values` always holds what may be chosen, so content is checked the same way for every type.
- Saving refuses a typed value outside its set (`#ff0000`, `red`, `comic-sans`, `13`).
- `GET /catalog/schema-org` returns `styleTypes`: each type's values and picker capability. Editors, the builder and the
  Content Designer's Studio read this one list instead of keeping their own.
- The compiled node schema (dialect `2026-12`) adds `styleType` to a typed style value and writes the stylesheet attribute
  in `styleToken` (`fg`, `bg`, `font-size`). The `style` vocabulary's meta-schema declares `styleType`. The legacy
  `x-` schema has `x-styleType`.
- Both validation engines check typed values against `values` (an `enum`), so their parity tests cover typed styles.

## Migration

- Nothing changes in published versions: their properties have no type and read as tokens.
- A draft is migrated when it is next saved (`FieldRules.UpgradedType`): a token property whose key is a typed token of
  the vocabulary (`columns`, `rows`, `foreground`, `background`, `font`, `fontSize`) and whose values all belong to that
  type becomes that type, keeping its values. `columns` with `1..6, 12` becomes a Count. A property whose values don't
  fit (`columns: 1, auto`) stays a token.
- The builder and the content editor show an old property with the type the migration gives it, so its picker works
  before it is saved.

## Displays

Display node tokens use the same vocabulary (`StyleVocabulary.Values`), which now also has `foreground`, `background`,
`font`, `fontSize` and `rows`, and `columns` 1..12. Existing display tokens are unchanged. `DynamicFields.Rendering`
writes `foreground` as `data-mb-fg`, `background` as `data-mb-bg` and `fontSize` as `data-mb-font-size`. The Displays tab
shows a swatch or font sample and the picker for color and font tokens.

## CSS classes

Everything a display draws has a class made from its keys, so a site's stylesheet can reach it without any setting:

| What | Class | Example |
|---|---|---|
| A field's content | the field's key, `-` for each dot | `post.news` → `post-news` |
| One of its values | that, `-`, the value's key as written | `headline` → `post-news-headline` |

```html
<article class="post-news news-lead" data-df-field="post.news">
  <h1 class="post-news-headline" data-df-property="headline">…</h1>
```

**Custom classes**, at the end of the Style step, adds more after the default one, for the whole field and for each value
(`customClasses` in the draft, names separated by spaces, at most 20 of 64 characters). They belong to the field version:
content made with an older version keeps that version's. The default classes need no new version. A class does something
only when the site's stylesheet defines it; Tailwind's names (`md:w-1/2`) can be written, but the site must ship them.
Names that AMP reserves (`-amp-…`, `i-amp…`) are refused.

## Pickers

Each type has preferred pickers; the first installed one is used, else the select:

1. the first dialog in the user's catalog that provides the capability (`picker:color`, `picker:font`), so a module can
   offer a better one (a brand palette);
2. the platform's own dialogs by id, `platform/pick-color` and `platform/pick-font`;
3. none: the select.

The call travels as JSON: `{ multiple: false, selected: [token], values: [tokens offered], label }`, answered with
`{ ids: [token], items: [{ id, text }] }`. An answer outside `values` is ignored. Scale and count have no picker.

The CSS for the new attributes, the `--mb-color-*` and `--mb-font-*` variables and the pickers are in the Platform
(MudTail and the Blazor host). Until the platform package with them is installed, swatches fall back to the MudBlazor
palette and the select is the only control.

## Accessibility

- **Keyboard**: every typed value keeps its native `<select>`; the **Choose…** button is a real button after it in tab
  order. The builder's values are checkboxes in a `<fieldset>` with a legend.
- **Screen readers**: the swatch and the "Aa" sample are `aria-hidden`; each option reads the color's or font's name and
  its token ("Accent (accent)"). The **Choose…** button is named "Choose Text color…". A breakpoint's select is named
  "Text color (md)".
- **Contrast**: colors are theme tokens, so the theme's light and dark palettes decide them; no raw color can be set
  that ignores dark mode. A contrast warning between foreground and background is planned with P4's warnings.
- **RTL**: layouts use logical properties and flex gaps, so the swatch, select and button mirror in Arabic.
- All new texts are in `i18n/ar.json`.
