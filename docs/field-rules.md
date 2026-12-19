# Value rules: calculated values, visibility, validation, comparisons

[العربية](field-rules.ar.md)

A value of a field can carry **rules**: how it is calculated, when it shows, when it can be edited, when it is required,
what it must look like, and how it compares with the field's other values. They are written on the **Rules** step of the
field builder, published with the field version, and applied the same way in the editor, on the server and by the
renderer.

## What a rule does

| Rule | In the builder | In the editor | On the server and on pages |
|---|---|---|---|
| Calculated value | *Calculate it from the other values*, then a formula: `price * seats` | The result, updated while the author types; not an input | Calculated again from the other values; what a client sent for it is ignored |
| When it shows | *When it shows → Only when…* | Hidden until the condition holds; what was typed is kept while the dialog is open, and saving keeps what the content held for it | A hidden value is not required, not checked, and left out of pages and JSON-LD, whatever is stored for it |
| When it can be changed | *When it can be changed → Only when…* | Locked, with "You can change this when …" | A locked value is not required or checked |
| Required | *When it is required*: optional, always, or *Only when…* | Marked required while the condition holds | Refused with `required` while the condition holds |
| Format | *Validation → Format*: email, phone, digits, Arabic or English letters, or a regular expression | Checked on save | `pattern` |
| Number of values | *Validation*, on a list | Said under the value as it changes | `min-items`, `max-items` |
| Earliest and latest day | *Validation*, on a date | Said under the value as it changes | `earliest`, `latest` |
| Compared with another value | *Compared with another value*: Ends **must be after** Starts | Said under the value as it changes | `after`, `on-or-after`, `before`, `on-or-before`, `greater-than`, `at-least`, `less-than`, `at-most`, `same-as`, `different-from` |
| Allowed extensions, file size, image width and height | *Validation*, on a file | Said under the value once Storage has described the file; blocks saving | `file-type`, `file-too-small`, `file-too-large`, `image-too-narrow`, `image-too-short`, for the files the caller describes |

Lengths and number ranges are the value's own limits, as before (they can also be set on the Rules step). Every check can
have a message of its own in English and Arabic; without one the standard message is used, in the reader's language.

### Rules about files

A content value holds only a file's id, so the caller of the check says what it knows of each file, beside the content:

```json
{ "root": { "...": "..." }, "files": { "6f9619ff-8b86-4d11-b42d-00c04fc964ff": { "name": "cover.jpg", "size": 204800, "width": 1600, "height": 900 } } }
```

`files` is optional on `/content/validate`, `/content/validate-node` and `/content/validate-partial` (where it covers the
whole tree, stubs included). A file that is not described, or a fact left out, breaks no rule. Width and height are the
original file's; an image with no size in pixels (some SVGs) passes them. 1 KB is 1024 bytes.

## Conditions

A condition is one or more tests, of which **all** or **any** must hold. A test is a value, a question and what to compare
with. The questions offered depend on the kind of the value looked at:

| Kind of the value looked at | Questions |
|---|---|
| Text, web address | is filled in, is empty, is, is not, contains |
| Number, date | is filled in, is empty, is, is not, more than / after, at least / on or after, less than / before, at most / on or before |
| Choice | is, is not (one or more options), is filled in, is empty |
| Yes / no | is yes, is no |
| Formatted text, any list | is filled in, is empty, contains |
| File, term, keyword, person, lookup item, … | is filled in, is empty, is, is not (by id) |

A hidden value reads as empty to the other rules, so a total does not count a discount that is not shown.

### What saving keeps of a hidden value

Hiding is for readers and for checks; it does not delete anything. Ticking *Free* hides the price, and saving the content
keeps the price it already had, so unticking *Free* later shows it again.

- The editor saves a hidden value **as the content had it when the form opened**. What was typed into it since is not
  saved (the form keeps it until it closes), and a value the content never had is not made up.
- A hidden **calculated** value is not kept: it is worked out again when it shows, and a stored one would only go out of
  date.
- Nothing that reads a content for readers (pages, JSON-LD, SEO, the Studio's canvas) takes a hidden value: they apply the
  rules to what is stored, as they always did.

## Formulas

A formula names the other values by their keys and uses `+ - * /`, comparisons (`= != < <= > >=`), `and`, `or`, `not`,
text in quotes, and these functions:

`concat` `join` `if` `coalesce` `empty` `sum` `avg` `min` `max` `count` `round` `floor` `ceil` `abs` `number` `text` `len`
`words` `upper` `lower` `trim` `left` `right` `replace` `days` `addDays` `year` `month` `day`

```text
price * seats
if(seats > 0, round(price * seats * 1.14, 2), 0)
join(" ", firstName, lastName)
days(starts, ends) + 1
```

Numbers are decimal. A formula that cannot be worked out (a missing value, a division by zero) leaves the value empty. A
Text, Integer, Decimal, Boolean or Date value can be calculated; a list cannot.

## In the draft's JSON

Rules are the value's `rules`; a value without any has no `rules`.

```json
{
  "key": "ends",
  "label": "Ends",
  "kind": "Date",
  "rules": {
    "visibleWhen": { "match": "All", "tests": [{ "key": "format", "op": "Is", "to": ["in person"] }] },
    "earliest": "2026-01-01",
    "compare": [{ "op": "GreaterThan", "other": "starts", "message": { "ar": "يجب أن تنتهي بعد أن تبدأ." } }],
    "messages": { "earliest": { "en": "{label} is in 2026 or later." } }
  }
}
```

A draft whose rules cannot work is refused when it is saved: a key that is not a value of the field, a formula with a
mistake, a question that does not fit the kind, a pattern that cannot be used, or values that depend on each other in a
circle. The builder shows the same problems while the rules are written.

## Where they are applied

- **The editor** (`edit-content`, the Studio's `node-editor`, the builder's preview): `ContentEditorState` evaluates the
  rules on every render; it saves the calculated values worked out and the hidden ones as the content had them.
- **The server**: `validate`, `validate-node` and `validate-partial` apply the rules before they check a content
  (`UseCases/Content/Engine/ContentRules.cs`), so Content's saves and publishes are checked with no change on its side.
- **Pages, SEO and JSON-LD**: the server's JSON-LD and SEO defaults, and `DynamicFields.Rendering` (displays, page head,
  JSON-LD) apply them to what is stored. A consumer gets this with the `soft.square.net.DynamicFields.Rendering` package
  that contains `Logic/`.

One implementation serves both sides: `src/Shared/Value*.cs` is compiled into Core and into `DynamicFields.Rendering`.

## Limits

- Rules relate the values of **one field** (one block, or a post's own values). A rule cannot read a parent's or a child
  block's values.
- A field's JSON Schema (`schema` of a published version) keeps the unconditional parts: a value with a visibility or
  editing condition is not in `required`. The conditional parts are checked by the server's validate endpoints.
- Patterns run without backtracking: look-arounds and back-references are not available.
