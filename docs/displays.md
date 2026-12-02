# Displays (design)

Status: **proposal**, for review. Nothing here is built yet.

A **display** is a template that shows a field's content: a declarative tree of layout and value nodes, checked
against the field, published with its own revisions. DynamicFields owns displays. Content, ContentDesigner, NewsRoom,
search and the readers site use them through one shared renderer library. Displays replace ContentDesigner's block
templates and most of its hand-written block renderers.

## Contents

1. [A display](#a-display)
2. [Building blocks](#building-blocks)
3. [Devices](#devices)
4. [Revisions and publishing](#revisions-and-publishing)
5. [Starter displays](#starter-displays)
6. [Custom node kinds](#custom-node-kinds)
7. [Post kinds and their pages](#post-kinds-and-their-pages)
8. [The body tree](#the-body-tree)
9. [schema.org and JSON-LD](#schemaorg-and-json-ld)
10. [Editing](#editing)
11. [Rendering in other modules](#rendering-in-other-modules)
12. [ContentDesigner](#contentdesigner)
13. [Existing posts and templates](#existing-posts-and-templates)
14. [Open points](#open-points)

## A display

- A display belongs to one field and has a **key** that is unique within that field, such as `card`, `teaser`, `list-item`
  or `full`. It also has a title, in the user's languages like field labels.
- It holds a **Default tree**. **Mobile**, **Tablet**, **Desktop** and **AMP** trees are optional (see
  [Devices](#devices)).
- Every tree is checked against the field. A `value` node must name one of the field's properties, its *as* must fit
  that property's kind, and a `children` node may name only fields the field's child rules allow.
- A display is not content. Changing a display never changes or re-validates a post.

```json
{
  "field": "block.image",
  "key": "card",
  "title": { "en": "Card", "ar": "بطاقة" },
  "fits": "^3",
  "trees": {
    "default": {
      "kind": "stack", "tokens": { "spacing": "sm" },
      "children": [
        { "kind": "value", "property": "image", "as": "image", "options": { "aspect": "16:9" } },
        { "kind": "value", "property": "caption", "as": "text", "if": { "has-value": "caption" } },
        { "kind": "value", "property": "credit", "as": "badge", "tokens": { "tone": "muted" } }
      ]
    },
    "amp": { "kind": "value", "property": "image", "as": "image" }
  }
}
```

## Building blocks

A tree is made of nodes. Every node has a `kind`, may carry `tokens` (the existing `StyleVocabulary`: width,
alignment, spacing, tone, text size, heading level, aspect ratio, columns and layout, responsive where they are today)
and may carry an `if` condition.

### Layout nodes

| Kind | What it does |
| --- | --- |
| `stack` | Its children one under another |
| `row` | Its children side by side; wraps on narrow screens unless told not to |
| `grid` | Its children in columns (`columns` token, responsive) |
| `media` | A media child beside a text child (media start or end) |
| `divider` | A line between parts |
| `link` | Wraps its children in a link to the content's page (or to a URL value) |

### Value nodes

`value` binds one property of the field and shows it **as** something. The choice depends on the property's kind:

| Property kind | *as* |
| --- | --- |
| Text | `heading` (level from the token), `text`, `badge` |
| RichText | `rich` (sanitized markup), `excerpt` (cut to N lines, plain) |
| Integer, Decimal | `number` (format), `rating` |
| Date, DateTime | `date` (`short`, `long`, `relative`: "2 hours ago") |
| Boolean | `badge` shown only when yes (its label set on the node) |
| Asset | `image` (aspect, size), `video`, `audio`, `download` |
| Keyword, Term | `tags`, `chips` (linked) |
| Url | `link`, `embed` |
| Choice, Lookup | `text`, `badge` |
| User | `byline` (names resolved by the host) |

An empty value renders nothing. A node may set `placeholder: true` to show `‹label›` in previews and the studio
instead.

### Children

`children` renders the content's child contents (see [The body tree](#the-body-tree)):

- `only` / `except`: field keys to keep or leave out;
- `first`: field keys to put before the rest, in that order (the rest stay in the content's order);
- `displays`: a display key for each child field (`{ "block.image": "card" }`), and `default` for the rest (each
  field's `card`, then its starter layout);
- `limit`: show at most N.

The same child may be shown by two `children` nodes, for example a lead image `first` and then the body `except` it.

Recursion: a child's display may contain `children` again (a section inside the body). The renderer stops at a
**depth of 8** and never renders a content inside itself (loop check). It shows a placeholder in previews and nothing
on a public page.

### Other nodes

- `text`: static text in the user's languages, translated like field labels ("Read more", "Photo:").
- Custom node kinds that modules register (see [Custom node kinds](#custom-node-kinds)).

### Conditions

`if` takes one of:

- `has-value: <property>`
- `equals: { <property>: <value> }`
- `not: { … }`, `all: [ … ]`, `any: [ … ]`

There is no `device` condition: devices have their own trees.

## Devices

A display may hold a tree per device. A device without its own tree uses the **nearest** one, then Default:

| Device | Falls back to |
| --- | --- |
| AMP | Mobile, then Default |
| Mobile | Default |
| Tablet | Desktop, then Default |
| Desktop | Default |

Only Default is required. A device tree replaces the fallback tree completely; it is not a patch. Inside any tree the
responsive tokens still work, so most displays need only Default. The AMP tree may use only nodes that have an AMP
component; the check flags any that don't.

## Revisions and publishing

- Displays live **beside the field**, not inside a field version. A display has one **draft** and numbered
  **published revisions**. Each revision records the field versions it **fits** (a range, such as `^3` for version 3
  and later, until a version removes or changes a property it binds).
- Publishing checks every tree against each field version in the range. A published revision applies everywhere at
  once. Drafts show only in previews and the ContentDesigner studio.
- When a field version is published that a display does not fit, the display keeps serving older content. The builder
  lists the displays to fix, and content made with the new version falls back to the field's starter layout until a
  revision fits it.
- Publishing needs the new permission **`dynamicfields.displays`**. It doesn't go through review.

API, under `/api/dynamicfields`:

| Route | Use |
| --- | --- |
| `GET /fields/{key}/displays` | The field's displays (published revision, draft flag) |
| `GET /fields/{key}/displays/{display}?revision=&draft=` | One display |
| `PUT /fields/{key}/displays/{display}/draft` | Save the draft (checked; unknown custom kinds give warnings) |
| `POST /fields/{key}/displays/{display}/publish` | Publish the draft as a new revision |
| `DELETE /fields/{key}/displays/{display}` | Remove (refused while a placement or post kind names it) |
| `POST /displays/resolve` | Many displays at once, by `(field, version, display)`, for renderers and caches |

Publishing raises `dynamicfields.display-published.v1` (field, display key, revision, fits) through the outbox.

## Starter displays

The starter library gets displays for its fields: `card`, `teaser`, `list-item` and `full` for the posts; `default`
for each block; `full` for `block.body` and `block.section`. A tenant **copies** a starter display, then edits the
copy. Starter displays are never changed in place, and installing never overwrites a tenant's display.

When a field has no display for a request, the renderer uses its **starter layout**: a stack of the field's values in
order, each as its kind's first *as*, then its children.

## Custom node kinds

A module may add node kinds that a tree can't express, such as `embed` (oEmbed, a tweet, a map) or `carousel`. It
registers them with an assembly attribute, like `MenuLink`:

```csharp
[assembly: DisplayNode("embed", typeof(EmbedNode), Amp = typeof(EmbedNodeAmp),
    Accepts = new[] { PropertyKind.Url }, Title = "Embed")]
```

- The kind's web component and, optionally, its AMP component come from the module's client and server assemblies.
- `Accepts` lists the property kinds it may bind; it may also take children.
- DynamicFields keeps a list of the kinds it has seen. A tree that names an **unknown kind** still saves, with a
  warning, and renders its bound values as plain values until a module provides the kind.

ContentDesigner's hand-written block renderers (`BlockRendererRegistry`) become starter displays, plus custom kinds
for what a tree can't express.

## Post kinds and their pages

A post kind has list displays (`card`, `teaser`, `list-item`, …) and a **Full** display. A post's page resolves in this
order:

1. the post's own ContentDesigner design;
2. the kind's default ContentDesigner document template;
3. the kind's Full display;
4. the starter layout.

ContentDesigner gets "Start from the Full display": a new design whose regions and placements come from the Full
display's tree.

## The body tree

### Container fields

Two new starter fields, both nestable:

- **`block.body`**: the post's body. Schema.org: none of its own (see [schema.org](#schemaorg-and-json-ld)).
- **`block.section`**: a titled part of the body (heading, optional anchor), which may contain blocks and sections.

A tenant copies them and **chooses the allowed child fields** (their child rules) before adding the body to a post
kind. Post kinds then contain **one body** (plus lead and related fields) instead of the eight blocks directly.

Filtering what a display shows is the display's job (`only`, `except`, `first`). The content model doesn't change for
it.

### What a body holds

A body or a section may hold, in one order:

- **inline blocks**, written in the post itself;
- **shared contents**: references to the post's shared contents, the pieces Content assigns to writers and units and
  the Desk reviews. A photographer's gallery or an assigned paragraph can sit inside the body or inside a section.

A shared content placed in the body keeps its **assignee, unit and review state**; only its assignee edits its values.
The body's owner can move it, remove it from the body (it goes back to the tray, not deleted) and choose its display.

### Order

**Content owns the body's order**; authors set it. ContentDesigner shows it in that order and may reorder within its
own regions per device view, as it does today.

## schema.org and JSON-LD

The parent's **child rule** for the body says which schema.org property it fills:

```json
{ "fieldKey": "block.body", "min": 1, "max": 1, "schemaProperty": "articleBody" }
```

- DynamicFields checks the property belongs to the parent's type: `articleBody` for an Article and its subtypes,
  `text` for other CreativeWork types.
- `JsonLdBuilder` writes the body subtree's text, in order and with a blank line between, as that property. Images go
  to `image`, galleries to `associatedMedia`, video and audio to `video`/`audio`, quotations to `citation`, as they do
  today for top-level contents.
- The post's own `articleBody` value is removed from the starter posts, so the text has one source.
- The same `schemaProperty` on a child rule serves `relatedLink`, `mentions` and `hasPart` for other children.

## Editing

The same definition is edited in two places.

### The field builder's Displays tab

- A list of the field's displays: add, copy from a starter, rename, delete.
- An outline of the tree (add a node, drag to nest, remove) and a property grid for the selected node: *as*, options,
  tokens, condition.
- A **device switcher** (Default, Mobile, Tablet, Desktop, AMP), with "Copy the Default tree into this device" and
  "Remove this device's tree".
- A live preview with sample content or a chosen post, in each device and language.
- Draft, publish (with `dynamicfields.displays`), revisions, and what the display fits.

### ContentDesigner's studio

- An **edit display** mode on a placement's canvas: the Structure panel shows the display's tree, the Properties grid
  edits the selected node, and the view switcher (Mobile, Tablet, Desktop, AMP) edits the matching device tree.
- It saves to the display's draft. Publishing is the same action and the same permission as in the builder.

### Content's post page

- A **body outline**: folding sections, drag to reorder and nest, and "Add" at each level offering only the fields that
  level allows.
- A **tray** of the post's shared contents that aren't in the body yet, to drag in.
- The idea of "items" (contents not placed by name) goes away.

## Rendering in other modules

One shared library, **`DynamicFields.Rendering`** (a Razor class library with no UI framework dependency), holds the
node renderers for the web and AMP. Two ways to use it:

- **A Blazor component**, for client modules (Content's lists, the NewsRoom board, search):
  `<FieldDisplay Content="node" Display="card" Device="Mobile" />`. Displays are fetched once through
  `POST /displays/resolve` and cached per tenant.
- **A server render**, for the readers site and callers that aren't Blazor: Content serves
  `GET /api/content/posts/{id}/render?display=card&device=mobile&culture=ar` (and by public id). Content owns the post,
  its translations and who may see it, so it hosts the render; it uses the same library through `HtmlRenderer`.

Hosts give the library what DynamicFields doesn't know: asset URLs (Storage), keyword and term names, user names and
links. That is the same contract as `POST /content/jsonld` today.

**Caching**: renderers cache resolved displays and rendered HTML by (tenant, field, display, revision, device,
culture, content version). On `dynamicfields.display-published.v1` Content and ContentDesigner drop what they hold for
that field.

## ContentDesigner

- **Block templates are replaced by displays.** "Save as block template" becomes "Save as a display draft" on the
  field. A placement picks a display, and the Properties grid gets a **Display** row.
- A block's resolution order: the placement's display → the field's `default` display → a custom node kind's renderer
  → the starter layout.
- The **`items` part becomes the body**: a part that renders the body tree with its displays. Each section is also a
  part that can be placed on its own.
- The Structure panel shows the body tree.
- `BlockRendererRegistry` and the eight hand-written block components move into starter displays, and
  `FallbackBlock` into the starter layout.

## Existing posts and templates

To be planned in detail in a later review (rollout and migration):

- A one-time migration wraps each post's top-level blocks in a new `block.body`. The old `articleBody` text, if any,
  becomes the body's first paragraph. Post kinds then allow only the body (plus lead and related fields).
- Each ContentDesigner block template becomes a display draft on its field. Its views become device trees; its part
  order and hidden parts become the tree's order and leave out nodes. Placements that named the template name the
  display.

## Open points

- Rollout order and phases, and what ships first.
- The node limit per tree, and the exact depth limit.
- Whether a list display may use `children` at all (cost on long lists).
- How a custom kind's options are described to the editors (a small schema on the attribute).
