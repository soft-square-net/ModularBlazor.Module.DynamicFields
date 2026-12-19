# Post references (the Reference kind)

[العربية](reference-kind.ar.md)

A **Reference** value points at another post of the tenant: related reading, a source the post cites, or the series or
dossier it belongs to. Authors pick the post; they never type an id.

## The value

```json
{ "key": "<post id>", "text": "<the post's headline when it was picked>" }
```

The item of Content's `content.posts` lookup, so a list shows the headline without asking Content. A multiple value is
an array of them. Nothing else is stored: the address, image and current headline come from Content when a page is
rendered.

## Configuration

```json
{ "key": "related", "label": "Related", "kind": "Reference", "multiple": true,
  "reference": { "postKinds": ["post.news", "post.reportage"], "relation": "Citation" } }
```

| Setting | Meaning |
|---|---|
| `postKinds` | The post kinds (root field keys) a referenced post may be of, at most 20, each once. Picked in the builder from `dynamicfields.post-kinds`. Absent or empty: any post. |
| `relation` | Where JSON-LD puts the post: `Mentions` → `mentions` (the default), `Citation` → `citation`, `IsPartOf` → `isPartOf`. |

A Reference has no `schemaProperty` (the server refuses one): its relation is its schema.org property. It can be indexed
as `keyword` (the post id) or `exists`.

Compiled schemas:

- JSON Schema: `"x-reference": "post"`, `"x-post-kinds": [...]`, `"x-relation": "citation"`.
- The dialect (2026-12, `reference` vocabulary): `"refKind": "post"`, `"postKinds": [...]`, `"relation": "citation"`.

## The builder and the editor

- **Builder** (Values step → Settings): "Post kinds" (an autocomplete over `dynamicfields.post-kinds`, several; empty
  means any post) and "Relation". The schema.org property select is replaced by a note.
- **Editor**: the platform's lookup picker over `content.posts` (live posts, newest first, with its filters), its `Kind`
  filter locked to the configured kinds.

## Validation

1. **Shape**, in both engines (legacy and schema, the same issues): a lookup item's codes, `lookup-not-item`,
   `lookup-key`, `lookup-text`, `lookup-unknown-member`.
2. **Content's answer** (`content.posts`, in-process or through the gateway; one request per set of kinds):

| Code | When |
|---|---|
| `reference-not-found` | No post with that id was ever published. |
| `reference-not-of-kind` | The post is not of the configured kinds (`kinds` lists them). |
| `reference-unavailable` | Content cannot answer (not installed, unreachable): every reference is an issue, so content is never accepted unchecked. |

A post that was published and then unpublished still resolves (Content answers it with a "(unpublished)" mark), so a
stored reference never breaks.

## Rendering (`DynamicFields.Rendering`)

A display shows a Reference value as:

- `card` (the default): `<article data-df-card data-df-role="reference" data-df-relation="…">` with the post's image
  (`img`, or `amp-img` with `layout="responsive"` on AMP, which needs the image's size), its headline linked to the post
  (`[data-df-card-title]`) and its summary (`[data-df-card-summary]`, cut to 240 characters);
- `link`: the headline linked.

The host gives the posts in `RenderSources.Posts` (by id: `RenderPost(Title, Url, Summary, Image, Type, PublishedAt,
Live)`); `RenderNeeds.Collect(...).Posts` lists the ids to look up. A post the host does not know shows the headline it
was picked with, without a link; a post that is not live (`Live: false`, marked `data-df-gone`), or a reference inside
another link, shows its headline without a link. Style the card with theme tokens only (no colors of its own).

## JSON-LD

Every Reference value of the post, on the root or in any content, goes on the post under its relation:

```json
"citation": { "@type": "NewsArticle", "@id": "https://…/news/budget", "url": "https://…/news/budget", "headline": "Budget passes" }
```

`POST /content/jsonld` takes `references` (by post id: `JsonLdReference { url?, headline?, type? }`, in
`DynamicFields.Contracts`), and `PageJsonLd` reads `RenderSources.Posts` (an absolute `http(s)` address only). Without
them a reference is a `CreativeWork` with the headline it was picked with, and no address.
