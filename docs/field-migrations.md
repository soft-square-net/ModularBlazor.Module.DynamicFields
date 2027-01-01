# Field-version migrations (proposal #22)

[العربية](field-migrations.ar.md)

A new version of a field can carry a **migration spec**. The spec says how values stored under the previous version
move to the new one. It is declarative, so it can be checked before it is published and tried on samples. It is
applied the same way everywhere by `FieldMigration` in the DynamicFields.Contracts package, which is a pure,
deterministic function.

The spec is stored with the version, as `migration` on the draft and on each published snapshot. Publishing checks the
spec and keeps it with the new version. A first version has nothing to migrate from, so publishing refuses a spec on
one. DynamicFields only describes and checks the move. Content applies it to stored posts and keeps a revision of each
post it changes.

## The spec

```json
{
  "fromVersion": 1,
  "ops": [
    { "op": "rename",     "from": "saidBy", "to": "author" },
    { "op": "move",       "from": "meta.caption", "to": "caption" },
    { "op": "setDefault", "to": "author", "value": "Unknown" },
    { "op": "drop",       "from": "oldNote" },
    { "op": "split",      "from": "name", "separator": " ", "into": [ { "to": "first" }, { "to": "last" } ] },
    { "op": "convert",    "from": "count", "kind": "integer" },
    { "op": "drop",       "from": "tone", "scope": "style" }
  ]
}
```

The ops run in order. `scope` is `content` (the default) or `style`. A key may be a dotted path such as `meta.caption`.

| Op | What it does |
| --- | --- |
| `rename` | Gives the value a new key and keeps its place. |
| `move` | Moves the value to another key or path, which is added last. |
| `setDefault` | Writes `value` when the key has no value. |
| `drop` | Removes the value. |
| `split` | Divides a text at `separator`, or a list by position, into the `into` parts. The last part keeps the rest. |
| `convert` | Turns the value into `kind`: `text`, `integer`, `decimal`, `boolean`, `list` (a list of one) or `single` (the first of a list). |
| `wrap` | Puts children of the node into a new child node of `field` at `version`. Only the body upgrade writes this op. |

**Applying.** A value that is missing is left alone. A target that already holds a value is not overwritten: both
values stay, and the report carries a warning. Its codes are `migration-target-taken`, `migration-not-object`,
`migration-not-splittable`, `migration-split-extra`, `migration-not-convertible` and `migration-list-cut`.

```csharp
var (values, report) = FieldMigration.Apply(spec, valuesJson);
var tree = FieldMigration.ApplyTree(root, "block.quote", [new FieldMigrationStep(2, spec)]);
```

The report has the form `{ changed, changes: [{ op, kind, path, to }], warnings: [ContentIssue] }`. Its paths look like
`/content/saidBy`.

## The check

```http
POST /api/dynamicfields/fields/{key}/migration/check?to=draft
```

The body is the spec. With `to=draft`, the default, the draft is checked against the latest published version. With a
published number N, version N is checked against N-1. The answer is a content report, `{ valid, issues, warnings }`.

**Errors** are things the spec cannot do, or that publishing would refuse:
- the spec is for another version;
- a key that does not exist is read;
- a target is written twice;
- a value of the old version is left over (`migration-left-over`);
- a new required value has no default (`migration-needs-default`).

**Warnings** point at values that might still be missing, for example a required value taken from an optional one
(`migration-may-be-missing`).

## The dry run

```http
POST /api/dynamicfields/fields/{key}/migration/dry-run?to=draft
```

The body is `{ "spec": {...}, "samples": [ContentNode, ...] }`, with at most 50 samples. When it has no samples, one
is made from the old version. Each sample is moved, then validated against the target version. The answer is
`{ check, samples: [{ node, report, issues, warnings }] }`.

## In the field builder

When a field is already published, the Review step shows **How stored values move from version N**.
- Values are always picked from lists, never typed. A step reads a value of the old version and writes a value of the
  draft.
- **Start from the differences** suggests a spec. It drops what the draft no longer has and adds a default for each new
  required value.
- **Dry run** tries the saved draft's spec.
