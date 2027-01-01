# Checks before saving, and rich results (v2 P4)

[العربية](editor-checks.ar.md)

## What the browser checks

The editor (the edit-content dialog and the studio's node editor panel), the builder's preview and the field builder
check what they can before asking the server. The server's check still decides; the browser only saves a round trip.

| Where | Checked in the browser |
| --- | --- |
| A value | required (a caption, alt or credit that Media supplies counts as filled), minimum and maximum length, number range and whole numbers, date, date and time, http or https address, choice options, id length, the most a lookup takes |
| A file value | the field's `accept` list (`image/png`, `image/*`, `.pdf`), when the picked file's type or name is known |
| A value's settings in the builder | camelCase key used once, a label, length and number limits the right way round, a choice with options, valid file types |

The messages read the same as the server's checks (those of `ContentTreeValidator`, which the schema engine also gives), in English or Arabic. The server's
own messages (including the schema engine's) are shown in the same places.

## How problems are shown

- A line above the values says how many to fix (an alert, read once).
- Each control with a problem has `aria-invalid="true"` and is described by its message (`aria-describedby`).
- The focus moves to the first problem in the form's order and scrolls it into view. In the builder, Save goes to the
  Values step, opens the first value with a problem and focuses it.
- Problems of values the form mode leaves out are listed below the form.

## Rich results: one table, read by Module.Seo

DynamicFields keeps no SEO warnings. SEO warnings are Module.Seo's. DynamicFields owns the data they need:

- `GET /catalog/rich-results`: per schema.org type, the Google feature, the required and the recommended properties.
  A type without its own entry takes its nearest ancestor's.
- `POST /content/rich-result` `{ root }`: builds the post's JSON-LD, with the values' [rules](field-rules.md) applied
  (a hidden value is not there, a calculated one is what its formula gives), and answers
  `{ requirement, missing: [{ property, required, valueKey, valueLabel }], complete }`. A file or a keyword the content
  names counts as present. Nothing is stored.

Both need `dynamicfields.read`. To change a requirement, edit `Core/JsonLd/RichResults.cs`, nowhere else.

## Color contrast

There is no contrast check here because no custom color exists: a color style takes theme tokens only, and each token
has a readable partner in light and dark mode. A test fails if a raw color is ever accepted. The Content Designer
keeps its own warning for its custom colors.

## Not covered

- Server messages are not translated by the client.
- A file typed as a bare id is not compared with `accept`; the server and Storage decide.
