# Checking only what changed (proposal #24)

[العربية](partial-validate.ar.md)

`POST /content/validate` checks the whole post tree on every save. `POST /content/validate-partial` gives the same
answer when the caller sends only what changed. A subtree the caller has not changed since DynamicFields last checked
it travels as its **content hash** alone, a *stub*. `/content/validate` and `/content/validate-node` are unchanged.

## The request

```http
POST /api/dynamicfields/content/validate-partial?publish=false
```

The body is `{ "root": PartialNode }`. A `PartialNode` is either of these:

- **A node in full.** This has the members of `/content/validate`'s `ContentNode`: `field`, `fieldVersion`, `content`,
  `style`, `children` and `nodeId`. Its `hash` is null or absent. Its children are `PartialNode`s too, so each one can
  itself be in full or a stub.
- **A stub**, `{ "hash": "<64 hex digits>" }`. This is the [content hash](#the-content-hash) of a subtree that
  DynamicFields has checked before. Only `hash` is read, and a stub has no `children` because its hash covers them.

```json
{
  "root": {
    "field": "post.news", "fieldVersion": 1, "nodeId": null,
    "content": { "headline": "Final day at the venue" }, "style": { "layout": "wide" },
    "children": [
      { "hash": "df1c550218e6dcb8898cfb024512f224d26294fc537c72cc20bfa6f82405da0f" },
      { "field": "block.image", "fieldVersion": 1, "content": { "asset": "asset_22" } }
    ]
  }
}
```

A changed node is sent in full, and so are its ancestors, since their hashes changed with it. Siblings and every other
unchanged subtree are stubs. A whole unchanged tree is a single stub at the root.

A null or absent `content` or `style` means no value. The checks treat the two alike, and so does the hash.

`publish=true` works as it does for `/content/validate`: a withdrawn file's placeholder becomes an issue instead of a
warning.

## The answer

```json
{ "valid": false, "issues": [ … ], "warnings": [ … ], "missing": [], "hash": "f72517…" }
```

- When `missing` is empty, `issues` and `warnings` are the same as `/content/validate` gives for the whole tree,
  compared by path, code, message and args. Their **order may differ**. `hash` is the root's content hash, which a
  caller can use to check that its own hash code agrees with DynamicFields.
- When `missing` is not empty, DynamicFields no longer has those stubs. Each entry is the stub's JSON Pointer in the
  request (`""` for the root, `/children/0`, …). Nothing was checked, `valid` is false and `hash` is null. Send the
  request again with those subtrees in full, or send the whole tree to `/content/validate`. The store is held in memory
  per instance, so a restart, another replica or eviction can cause this.

## What DynamicFields does

1. **Restores the stubs** from its store of checked subtrees, which is kept per tenant and keyed by hash.
2. **Runs the tree rules over the whole tree** with the module's engine: the root, allowed children and pinned versions,
   child counts, node ids (their form and uniqueness), and the node and depth limits.
3. **Checks each node's own values** (content and style) once per hash, engine and language. A node whose values were
   checked before reuses that node's issues. This always happens for a stub, and also for a full node whose hash is
   already known. Other nodes are checked and kept.
4. **Runs the reference checks over the whole tree**, as a full check does: lookups, users, embeds and withdrawn files.
   They ask the owning modules, whose answers change over time, so these checks are never skipped. Each check is one
   batched request per tree.
5. **Keeps every node** of the tree, so that the next save can send stubs.

A published field version never changes, and a hash names its subtree's content exactly, so a kept entry never goes
stale. The store is bounded at `DynamicFields:CheckedSubtreesSize` nodes (default 20000, all tenants together). The
least recently used entries leave first. A value of `0` keeps nothing, so every stub is then missing.

A unit test enforces the equivalence (`PartialValidateTests`). It builds random trees of the sample kinds and of
the whole starter library, with good and bad values, under both engines. It then makes random single-node edits: new
content, one value, the style, the node id, a child added, removed or moved, or another field version. For each edit it
checks that the partial answer equals the full one.

## The content hash

The hash is SHA-256 over canonical JSON, written as 64 lowercase hex digits. It is a Merkle hash, so a parent covers
its children through their hashes. .NET callers use `ContentHash` from the `soft.square.net.DynamicFields.Contracts`
package: `ContentHash.Of(node)` and `ContentHash.Subtrees(root)` (JSON Pointer → hash). `PartialTree.Against(current,
known)` builds the request: every subtree of `current` whose hash is in `known` becomes a stub. Pass it the
`Subtrees(...).Values` of the tree you last sent. A subtree that moved keeps its hash, so it becomes a stub too.

### The algorithm, for other languages

1. Hash each child first. A missing child (JSON `null` in `children`) is written as `null`.
2. Write the node as the canonical JSON of this object, with the members in this order (which is also their sorted
   order):
   `{"children":[<child hashes as strings>],"content":<content>,"field":<field>,"fieldVersion":<int>,"nodeId":<string>,"style":<style>}`
   - `children` is always present: `[]` when there are none, whether the list is absent or empty.
   - `content` and `style` are left out when they are absent or `null`.
   - `nodeId` is left out when it is null. `field` is written as `null` if it is missing.
3. Take SHA-256 of the UTF-8 bytes, and write it as lowercase hexadecimal.

Canonical JSON:

| Part | Written as |
| --- | --- |
| White space | none |
| Object | members sorted by name, ordinal (UTF-16 code units); a repeated name keeps its members' order |
| Array | in order |
| String | by its value (`"A"` is `"A"`), escaping only `"` → `\"`, `\` → `\\`, `\b \f \n \r \t`, other U+0000–U+001F → `\u00xx` (lowercase); everything else as UTF-8 |
| Number | its JSON text unchanged: `1.50` stays `1.50`, so `1.5` and `1.50` differ |
| `true` `false` `null` | as is |

Numbers keep their text on purpose. A caller that rewrites a number, for example a database that normalizes `1e2` to
`100`, only gets a different hash. That is a cache miss and the node is checked again. It never gets a wrong answer.

### Test vectors

```text
block.paragraph v1, nodeId "n1", content {"text":"<p>Hi</p>","b":[1.50,true,null]}, style {"align":"center"}, no children
canonical: {"children":[],"content":{"b":[1.50,true,null],"text":"<p>Hi</p>"},"field":"block.paragraph","fieldVersion":1,"nodeId":"n1","style":{"align":"center"}}
hash:      df1c550218e6dcb8898cfb024512f224d26294fc537c72cc20bfa6f82405da0f

post.news v1, content {"headline":"Ünïcode \"q\"\n"}, no style or nodeId, children [the paragraph above]
canonical: {"children":["df1c5502…5da0f"],"content":{"headline":"Ünïcode \"q\"\n"},"field":"post.news","fieldVersion":1}
hash:      f725177802a7aaf4dde9f995773a13fc1377838024c19082e18edead9779e377
```

These vectors were computed with Python's `hashlib` and are checked by `ContentHashTests`.

## A caller's save, step by step

1. On load, keep the hashes of the stored tree: `known = ContentHash.Subtrees(saved).Values`.
2. On save, send `PartialTree.Against(current, known)` to `/content/validate-partial`.
3. If `missing` is not empty, send it again with `PartialTree.Full(current)`, or call `/content/validate`. Each try
   primes DynamicFields' store.
4. Refuse the save on `issues`, as you would for `/content/validate`. After saving, `known` becomes the hashes of
   `current`.
