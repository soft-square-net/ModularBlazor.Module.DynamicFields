# Displays (design)

Status: **reviewed design**. Built so far (wave 1a): the display model, its checks, drafts, revisions and publishing,
the API below, `dynamicfields.display-published.v1`, `block.body` and `block.section`, `schemaProperty` on child rules
and the starter `seo` values. Wave 2a: `DynamicFields.Rendering` (the renderer, the head, JSON-LD, renditions, the
`<FieldDisplay>` component), the starter displays (in the library, used when a tenant has none of a key), custom kind
registration and the golden files. Wave 3b: the field builder's Displays tab (below, "Editing"). Wave 5b: draft
resolve (below, "Revisions and publishing") and the rich-text hook ([The rich-text hook](#the-rich-text-hook)). Not yet: installing
starter displays into a tenant and locked nodes (later waves). Limits chosen: 200 nodes and 12 levels per tree, 50 displays per field.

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
   - [Lists](#lists)
   - [Formats](#formats-the-personalized-formatter)
8. [The body tree](#the-body-tree)
9. [schema.org and JSON-LD](#schemaorg-and-json-ld)
10. [SEO](#seo)
11. [Editing](#editing)
12. [Rendering in other modules](#rendering-in-other-modules)
13. [ContentDesigner](#contentdesigner)
14. [Existing posts and templates](#existing-posts-and-templates)
15. [Open points](#open-points)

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

A tree is made of nodes. Every node has a `kind` and a stable `id` (unique in the display, kept across revisions, so
ContentDesigner's overrides can name it), may carry `tokens` (the existing `StyleVocabulary`: width,
alignment, spacing, tone, text size, heading level, aspect ratio, columns and layout, and since P2 the typed tokens
text color, background, font, font size and rows, see [typed-style.md](typed-style.md); responsive where they are today)
and may carry an `if` condition.

### Layout nodes

| Kind | What it does |
| --- | --- |
| `stack` | Its children one under another |
| `row` | Its children side by side; wraps on narrow screens unless told not to |
| `grid` | Its children in columns (`columns` token, responsive). A child may take several of them: its `span` token (below) |
| `media` | A media child beside a text child (media start or end) |
| `tabs` | Tabs: a strip of titles and the chosen page under it. It holds only `tab` nodes |
| `tab` | One tab page: its title is `label` (per language, required), its children stand one under another |
| `divider` | A line between parts |
| `link` | Wraps its children in a link to the content's page (or to a URL value). Terms, authors, files and links inside it are text: HTML has no link in a link |

Tabs need no script: a hidden radio button per page does the switching, so they work on public pages and with the arrow
keys. The first page is open, and every page is in the markup, so search engines read them all and print shows them all.
A page whose `if` doesn't hold loses its tab too; put a condition on a page whose values may be empty. AMP pages, and tabs
inside a `link`, show the pages one under another, each under its title.

```json
{ "kind": "tabs", "children": [
  { "kind": "tab", "label": { "en": "Story", "ar": "القصة" }, "children": [ { "kind": "value", "property": "body", "as": "rich" } ] },
  { "kind": "tab", "label": { "en": "Photos", "ar": "الصور" }, "if": { "has-value": "image" }, "children": [ { "kind": "value", "property": "image", "as": "image" } ] }
] }
```

A node directly inside a `grid` may carry a `span` token: how many columns it takes, `1` to `12`, or `full` for the whole
row (responsive, like `columns`). An image on a quarter and a title on the rest:

```json
{ "kind": "grid", "tokens": { "columns": "4" }, "children": [
  { "kind": "value", "property": "image", "as": "image" },
  { "kind": "value", "property": "headline", "as": "heading", "tokens": { "span": "3" } }
] }
```

A span never adds columns: one wider than the grid on some screen takes the whole row there. So with
`"columns": { "base": "1", "md": "4" }` the same title stands under the image on phones. Outside a grid the token does
nothing (the check warns), and AMP pages ignore it: their grid fits as many equal columns as there is room for. In the
designer it is **Column span**, in the properties of anything directly inside a grid.

**By page width**, under Columns and under Column span, opens one row per width: the first value is for the narrowest
pages, the others from 640, 768, 1024 and 1280 px of page content (`sm`, `md`, `lg`, `xl`). Ticking it on a grid of 4
starts with 1 column on narrow pages and 4 from 768 px; unticking keeps the widest page's value.

In the designer, **Tabs** in the Toolbox comes with two pages, and **Tab page** adds one to the tabs around the selected
node (or new tabs when there are none). Click a title to open its page; what you drop on a title goes into that page.

### Value nodes

`value` binds one property of the field and shows it **as** something. The choice depends on the property's kind:

| Property kind | *as* |
| --- | --- |
| Text | `heading` (level from the token), `text`, `badge` |
| RichText | `rich` (sanitized markup), `excerpt` (cut to N lines, plain) |
| Integer, Decimal | `number` (format), `rating` |
| Date, DateTime | `date` (`short`, `long`, `relative`: "2 hours ago") |
| Boolean | `badge` shown only when yes (its label set on the node) |
| Asset | `image` (aspect, size), `video`, `audio`, `download`, `video-player` |
| Keyword, Term | `tags`, `chips` (linked) |
| Url | `link`, `embed` |
| Choice, Lookup | `text`, `badge` |
| User | `byline` (names resolved by the host) |

`video-player` is MudTail's video player. The web page gets `<div data-mud="video" data-src=…>` around a plain
`<video>`, titled from the content's `name`/`headline` value, with its `thumbnailUrl` as the poster and its `adPlan`
text value (the ad breaks) inline; the host turns it into the player with `mudtail.video.site.js` (Module.Site adds it
to post pages). AMP pages show `video`. Without the script, readers get the browser's player.

In the form, a single video value takes the `player` widget by default when its `accept` lists videos only: the player
on the chosen file, **Choose…**, and **Ad breaks…** (the video editor) when the field has a text value keyed `adPlan`.
The starter video fields have one. The editor places ad breaks; it does not cut or re-encode the video.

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
| `POST /displays/resolve?displays=draft` | The same with the **drafts**: each display's draft where it fits the field version, else its published revision |
| `POST /fields/{key}/displays/{display}/check?publishing=` | Check a draft (the body) without saving it: 200 with `valid`, `errors`, `warnings`, `fits` and the draft as it would be saved. `publishing=true` checks as publishing does (a page display's missing roles are errors). Needs only `dynamicfields.read`; tools that write displays (the AI's format creation) repair with it before a person saves |

**Draft resolve.** A studio's checks render with the design being edited, while publishing checks (and readers get)
the published displays. `displays=draft` on the query (or `"displays": "draft"` in the body, or `draft: true` on one
item) asks for drafts. Only callers with `dynamicfields.displays` get them (others: 403). Drafts are read from the
database on every call, never go into the resolve cache, carry `isDraft: true` and revision 0, and the answer has
`Cache-Control: no-store`. In the library, `RenderCatalogLoader.Drafts` and `<FieldDisplay Drafts="true">` ask for
them; `HttpRenderCatalogSource` never caches a draft answer. A catalog loaded with drafts belongs to the request that
loaded it.

Publishing raises `dynamicfields.display-published.v1` (field, display key, revision, fits) through the outbox.

## Starter displays

The starter library gets displays for its fields: `card`, `teaser`, `list-item` and `full` for the posts; `default`
for each block; `full` for `block.body` and `block.section`. A tenant **copies** a starter display, then edits the
copy. Starter displays are never changed in place, and installing never overwrites a tenant's display.

When a field has no display of its own for a request, the renderer uses the library's **starter display** of that key
if there is one and it fits the field's version; only then does it use the field's **starter layout**: a stack of the
field's values in order, each as its kind's first *as*, then its children. So the fallback is: the tenant's display →
the starter display → the starter layout. A host can turn the middle step off (`UseStarterDisplays`).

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

## Lists

A **list display** shows a post in a list: the site's home, section and tag pages, Content's lists, related posts. The
starter library gives every starter post kind three (`StarterListDisplays`, trees in `StarterDisplays`):

| Key | Title (en / ar) | Arrangement |
| --- | --- | --- |
| `card` | Card / بطاقة | The image on top (16:9), the section, the title, two lines of the summary, the date: for grids |
| `teaser` | Teaser / تشويقة | A square image beside the title, three lines of the summary, the date: for a column of stories |
| `list-item` | List item / عنصر قائمة | A small square image, the title, one line of the summary, the date: for long lists and sidebars |

- Each is a link to the post's page. The title is a heading at the **level the list gives** (h2 under the page's h1,
  h3 under a section's h2), never `<h1>`. Images are lazy, with `srcset` and `sizes` from Storage's renditions. Dates
  are never relative in a list (lists are cached).
- **Rendering a list** (`DisplayPageRenderer.RenderListAsync`): many posts with one display key and one heading level.
  Each item is a `DisplayListItem` (the content in the list's language, its page's address, optionally its own
  `RenderSources`). A kind without that display uses its starter display of the key, then its **starter layout** —
  in a list its values only (no body), in a link to its page. The result has the whole list's HTML (`<ul>`, `<ol>` or
  unwrapped) and each item's own HTML and report. `RenderCatalogLoader.LoadListAsync` loads what every item needs in
  one resolve call per depth.
- **JSON-LD for site pages** (`SiteJsonLd`): `BreadcrumbList` (Home › Section › Post), `ItemList` (positions run on
  across pages: `RenderedList.ItemList(startPosition)`), `CollectionPage` (address, name, description, language,
  `about` the concept or term with its `sameAs`, `isPartOf` the site, its breadcrumb and list), `Graph` and `Script`.

## Formats (the Personalized Formatter)

A **format** is a page display of a post kind: `full` is the **Standard** format, and every display keyed `full-…` is
another one. The starter library adds four to every starter post kind (`StarterFormats`, trees in `StarterDisplays`):

| Key | Title (en / ar) | Arrangement |
| --- | --- | --- |
| `full` | Standard / قياسي | The head, the lead image, the body |
| `full-visual` | Visual / مرئي | The lead image first and edge to edge; the body through `block.body`'s `visual` display (galleries, videos, images first) |
| `full-skim` | Skim / تصفّح سريع | The summary large with the keywords beside it, a smaller lead image |
| `full-long-read` | Long read / قراءة مطوّلة | One reading column, a large title, more space between parts |
| `full-listen` | Listen / استماع | The body through `block.body`'s `listen` display (audio first), the lead image after it |

- A format is a page: **every** page key (`full` and `full-…`) must show the SEO roles in every tree (`DisplayRules.IsPageKey`).
- Formats change emphasis and the place of the head and media, never the text's order, so every format is the same
  page for search engines. Readers may be served any of them; the canonical page is the editor's choice.
- Rendering a post in a format needs nothing new: Content's `GET /posts/{id}/render?display=full-visual` and
  `GET /public/{publicId}/render?display=…`. ContentDesigner suggests and applies formats; Module.Ai creates new ones as drafts.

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

### Keywords and terms as entities

A Keywords concept has a type (Person, Place, Organization, Thing, …), a description and `sameAs` links (Wikidata,
Wikipedia). JSON-LD uses them:

- `about` and `mentions`: a typed object per concept, such as
  `{ "@type": "Person", "name": …, "description": …, "sameAs": [ … ], "url": <the tenant's tag page> }`.
- `keywords`: stays a list of names; that is what search engines read for it.
- A taxonomy term used as the section: `articleSection` (its name), with the term's page as `url` where the type has one.
- The caller's `names` becomes `concepts`: by id, `{ name, type?, description?, sameAs?, url? }`. Content fills it from
  Keywords and Taxonomies. An id given only a name still works as today.
- Concepts and terms are both numbered from 1. A host that renders gives terms in `RenderSources.Terms`, apart from
  `Concepts`, so that a term is never shown under the name of the concept with its id. With `Terms` given (even empty),
  a term the host could not name stays unnamed. A host that gives no `Terms` still has its terms named from `Concepts`.

## SEO

Search engines expect structured data to match what a page shows, and they read a page's outline. Displays and the
renderer make a post's page follow both, without relying on each designer to know the rules.

### SEO roles

Some schema.org properties carry a **role**, set in `SchemaOrgCatalog`:

| Role | Properties | What the renderer does in a page (Full) display |
| --- | --- | --- |
| *title* | `headline` (`name` for types without one) | Always the page's only `<h1>`, whatever the node says |
| *lead image* | `image`, `thumbnailUrl` | `alt`, `width` and `height` always set; loaded eagerly with high priority (it is usually the LCP); every other image is lazy. The alt is the post's `imageAlt` value (otherwise the image's own alt in Storage), never the headline |
| *byline* | `author` (and staff authors) | Shown, with links to the author pages the host gives |
| *date* | `datePublished`, `dateModified` | A `<time datetime>` with the same values as JSON-LD |

**The renderer applies the roles**; a display can't break them. Any other `heading` in a page display is pushed to h2 or
lower, so there is never a second `<h1>`. In list displays (`card`, `teaser`) the title is a heading at the level the
host's place gives (h2 or h3 inside a list), never `<h1>`.

In the starter Full displays these nodes are **locked**: a tenant's copy can style and move them, not remove or demote
them. Publishing a Full display in which a role is missing, or in which a device tree (AMP too) leaves it out, is an
**error**.

### Heading levels from the outline

An author or designer chooses "heading"; the **level comes from the outline**: the body's sections are h2, a section
inside a section h3, and so on (up to h6), and a heading inside a block is one below its section. A display can't set a
level, so levels never skip. The heading level token stays for the *size* of a heading, apart from its level.

### The page's head

The renderer (server render) writes the head from the same post and its `seo` values:

- `<title>` and `og:title` from the headline (or an SEO title when the kind has one);
- the meta description and `og:description` from `description`;
- `og:image` from the lead image, with its size;
- the canonical URL, `hreflang` for each published language (and `x-default`), and `amphtml` (and, on the AMP page, its
  canonical);
- the JSON-LD, one `<script type="application/ld+json">` in the head of the web page and of the AMP page (AMP allows it as
  a non-executable script). It is written by `JsonLdText`: letters (Arabic) as they are, and `<`, `>`, `&` and the line
  separators U+2028/U+2029 escaped, so no value can end the script or open a comment. The host may add to it (Module.Site
  writes the trail, the publisher's logo and `dateModified` into the same `@graph`).

The library also writes the whole document (`RenderedDisplay.Document`): `<html lang dir>`, charset, viewport, the head
and the host's stylesheets. On an AMP page it adds `<html amp>`, the AMP runtime, the extension script of each AMP
component the body uses, the AMP boilerplate and the host's CSS in `<style amp-custom>` (at most 75,000 bytes).

### Who owns what: a new SEO module

SEO reaches past fields (links, the rendered outline, keywords, translations, sitemaps), so a new module,
**`Module.Seo`**, owns it. DynamicFields keeps what is about fields.

| DynamicFields | Module.Seo |
| --- | --- |
| SEO roles in `SchemaOrgCatalog`, and the renderer applying them | The tenant's SEO policy and its content checks (`POST /seo/check`) |
| JSON-LD (`JsonLdBuilder`), and the page's head written by the renderer | Sitemaps (with Google News) and robots.txt, served through Site; the primary host |
| Display checks (roles, locked nodes, AMP components) | Manual redirects (posts' own redirects stay in Content) |
| `DynamicFields.Rendering`, which Module.Seo uses to render the page it checks | IndexNow pings on publish, change and takedown; keyword links in the body (below) |

Content's post editor and the ContentDesigner studio call `POST /seo/check`. Content's publish step doesn't know
Module.Seo: it asks every provider of the platform's **publish check contract** (`IPublishCheck`), of which Module.Seo
is one, and stops on a rule set to "blocks". Content owns the override (`content.publish-override`). Without
Module.Seo installed, nothing is checked or blocked, and the renderer still applies the roles and writes a basic head.

Module.Seo has its own proposal: [ModularBlazor.Module.Seo, docs/design.md](https://github.com/soft-square-net/ModularBlazor.Module.Seo/blob/docs/design/docs/design.md).

### Checks and the tenant's SEO policy

Content checks run in Content's post editor (an **SEO** panel) and in the ContentDesigner studio, on the post's values
and its page, which Module.Seo renders itself in the site's resolution order. A **tenant policy** in Module.Seo sets each rule to **off**, **warning** or **blocks
publishing**:

| Rule | Starter policy |
| --- | --- |
| An image without alternative text | Blocks |
| No headline, or no description | Blocks |
| Headline longer than 60 characters (110 for Google News) | Warning |
| Description shorter than 50 or longer than 160 characters | Warning |
| None of the post's keywords in the headline or description | Warning |
| No internal link in the body | Warning |
| Body text under N words (the tenant sets N) | Warning |
| A link whose text is empty or only "here" / "more" | Warning |
| A translation without its own headline and description | Warning |

Blocking rules are checked again on publish (through `IPublishCheck`), so a post can't be published around the panel;
only a member with `content.publish-override` can publish past them, and that is recorded.
Display checks (roles, locked nodes, AMP components) are not part of the policy: they are always errors.

### Keyword links in the body

The concepts attached to a post (`keywords`, `about`, `mentions`) become highlighted links where they appear in its
body. A Keywords concept has a slug, labels per language (with alternative labels) and `sameAs` links.

- **Matching**: each concept's labels in the post's language, alternative labels included, whole words only.
- **Only the first occurrence** of each concept is linked, up to a number per post the policy sets. Never inside a
  heading, an existing link, a quotation or a caption.
- **Target**: the concept's page on the tenant's site (its tag page, from the slug); when the tenant has no tag pages,
  the concept's first `sameAs` link, with `rel` as the policy sets for external links.
- **Look**: the `keyword-link` style token, which displays and ContentDesigner's overrides can change.
- **At render time**: links are never written into the content, so renaming, merging or removing a concept changes
  every post at once.
- **Control**: the policy turns it on or off for the tenant; an author can turn it off for one post, or unlink one
  occurrence (stored on the post as a small exception list).

Module.Seo provides the matching (a text pass over the rendered body); the renderer asks for it when the module is
installed.

### What the SEO design asks of displays

The Module.Seo design (`page-rules.md`, `site-and-crawl.md`, `dependencies.md`) adds these to DynamicFields and the
renderer:

- **Images**: the renderer writes `srcset` from Storage's renditions (WebP, AVIF, JPEG at 320–1920 px) and the ratio
  crops around the image's focal point (16:9, 4:3, 1:1 for JSON-LD; 1.91:1 for social cards; 3:4 for story posters),
  with `width` and `height` always set and `fetchpriority="high"` on the lead image. `max-image-preview:large` on post
  pages.
- **Head**: `<title>` from a per-language template, `og:*` and `twitter:*` from two optional social sets (Open Graph
  and X) with fallbacks to the SEO values, `hreflang` only for published translations, `noindex` and `canonical` from
  the post's `seo` values.
- **New nodes**: `seo.related` (related posts, registered by Module.Seo as a custom kind) and `paywall` (a boundary;
  `isAccessibleForFree` and a `hasPart` with its `cssSelector`).
- **New starter kinds and blocks**, each with starter displays: `post.live` (`LiveBlogPosting`) with `block.update`;
  `post.story` (Web Stories, edited in the studio's story mode); `post.recipe`, `post.event`, `post.fact-check`;
  `block.correction` and `block.sources` for every kind.
- **JSON-LD**: image credit and license, video key moments (`Clip`), `workTranslation`, datelines as `Place`,
  `citation`, `correction`, and the new kinds' types.
- **AMP is optional per tenant** (off for new tenants): when off, display AMP trees and the studio's AMP view are
  hidden. Web Stories stay AMP pages either way. The editors read Module.Seo's setting (its site settings, `amp`); when
  Module.Seo can't say, they offer AMP. While AMP is off, a display's AMP tree is kept as it is but blocks nothing:
  DynamicFields' API reads the same setting when it saves or publishes a display and reports the AMP tree's problems as
  warnings.

## Editing

The same definition is edited in two places.

### The field builder's Displays tab

- A list of the field's displays: add, copy from a starter, rename, delete.
- The **built-in displays** the field's pages use now, each with **Customize**: it opens this tenant's own copy under the
  same key. They are in the list, and in the preview while nothing is open. A field the starter library doesn't know is
  offered the starter posts' displays that fit it.
- An outline of the tree (add a node, drag to nest, remove) and a property grid for the selected node: *as*, options,
  tokens, condition.
- A **device switcher** (Default, Mobile, Tablet, Desktop, AMP), with "Copy the Default tree into this device" and
  "Remove this device's tree".
- A live preview with sample content or a chosen post, in each device and language.
- Unsaved changes ask before another display, another tab of the builder, another page or a reload drops them.
- Draft, publish (with `dynamicfields.displays`), revisions, and what the display fits. This bar stays in view; the
  field's own save buttons are hidden on this tab unless the field itself has changes, and then they name the field.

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
links. That is the same contract as `POST /content/jsonld` today; that endpoint moves onto the library's `PageJsonLd`
in a follow-up, so JSON-LD has one builder.

**Caching**: renderers cache resolved displays and rendered HTML by (tenant, field, display, revision, device,
culture, content version). On `dynamicfields.display-published.v1` Content and ContentDesigner drop what they hold for
that field. Nothing rendered with display drafts is cached.

### The rich-text hook

Keyword links (Module.Seo's `Seo.Linking`, [Keyword links in the body](#keyword-links-in-the-body)) are added at render
time, in every place that renders: Content's render, the studio, Module.Seo's checks. The renderer offers one hook for
that, `IRichTextProcessor`, registered through DI so each host plugs in the same library:

```csharp
services.AddRichTextProcessor<KeywordLinker>();          // scoped by default

public sealed class KeywordLinker : IRichTextProcessor
{
    public int Order => 0;                                // lower first; then registration order
    public bool Accepts(RichTextContext c) => c.Place == RichTextPlace.Body;   // the default
    public string Process(string html, RichTextContext c) =>
        RichTextHtml.MapText(html, text => /* link the first match of each concept */ text);
}
```

The contract:

- **When.** Once for each rich-text value a display shows `as: rich` (not `excerpt`, which is plain), once per item of
  a multiple value, in document order, synchronously. Fetch what it needs before the render (the post's concepts come
  in `RenderSources.Concepts`; anything else through a scoped service).
- **Input.** The value's HTML, already sanitized: only `p br strong b em i u s sub sup a ul ol li blockquote h2..h6 span
  code mark`, no attributes but `href` and `rel` on links, text HTML-encoded, headings already at the outline's level.
- **Context** (`RichTextContext`): the culture, the device, the mode (page or list), AMP, preview, the value's
  **place**, the content, its field, the property and the display node (with its id), the depth and item index, the post
  being rendered (`Root`), the host's `Sources` and `Page`, and `State`, one dictionary shared by every call of a render
  (for "first occurrence only" and "at most N per post").
- **What to skip.** Inside a value, headings, links, quotations and code are elements (`h2`..`h6`, `a`, `blockquote`,
  `code`); `RichTextHtml.MapText` calls back only for text outside them (`RichTextHtml.SkippedElements`). Whole values
  that are headings, links (inside a display's `link` node), quotations (a `Quotation` field or a `citation`), captions
  (`caption`, `creditText`) or code (`SoftwareSourceCode`) have that **place**, and a processor is called for them only
  when its `Accepts` says so; by default it isn't.
- **Output.** Written as is, not sanitized again: keep the markup well formed, encode what you insert, and on AMP pages
  insert only AMP-valid markup.
- **Failure.** A processor that throws leaves that value as it was (before that processor); the render's report says so.
- **Override.** `DisplayRenderRequest.RichText` and `<FieldDisplay RichText>` replace the registered processors for one
  render; an empty list turns them off.
- **Custom node kinds** render their nested nodes after the rest of the page, so a rich-text value inside one comes last
  in the hook's order.

## ContentDesigner

- **Block templates are replaced by displays.** A placement picks a display, and the Properties grid gets a **Display**
  row.
- A block's resolution order: the placement's display → the field's `default` display → a custom node kind's renderer
  → the starter layout.

### Overrides and the canvas toolbar

The display is the shared design; a placement may **override** its look on one page without changing the display.

- **The toolbar.** Hovering or selecting an item on the canvas shows a small floating toolbar of icon buttons, like a
  WYSIWYG editor's, above the item (below it near the canvas's top edge): tone and color, weight (bold), text size,
  alignment (start, center, end), width, spacing, "hide in this view", and "⋯" to open the full Properties grid.
  Keyboard: it follows the selection and is reachable with Tab; each button has a name and a tooltip.
- **What it acts on.** The item under the pointer: the whole block (its tokens), or **one node inside the block's
  display** (the caption, the credit, the heading), named by the node's `id`.
- **Values.** The existing style tokens, and for color either a theme **tone** (primary, muted, accent, danger, …,
  with dark-mode variants) or a **custom color**. A custom color is stored as a value; it has no dark-mode variant
  unless one is given, and a contrast check against its background warns when it is hard to read.
- **Views.** An override is set in the current device view (Mobile, Tablet, Desktop, AMP); the other views inherit it
  unless they have their own, as ContentDesigner's views work today. An "All views" toggle sets it for every view.
- **Stored in ContentDesigner**, in the design: `{ placement, view, node?, tokens }`. The order applied is the display
  → its device tree → the placement's overrides for the view.
- **SEO stays.** The toolbar can change a heading's size and weight, not its level, and can't hide a role node
  (title, lead image, byline, date). See [SEO](#seo).
- **Promote.** "Save to display draft" moves a placement's overrides into the field's display draft (the node's tokens,
  per device tree), so every page gets them after publishing. This replaces "Save as block template".

### Text formatting in the canvas

On a rich text node, selecting words shows **bold, italic and link** in the toolbar. That edits the **content's value**,
not the design:

- it needs the right to edit that content (for a shared content placed in the body, only its assignee);
- it goes through Content like any other edit (draft, review, translation of the current language only);
- the studio shows it as a content change, apart from design changes.
- The **`items` part becomes the body**: a part that renders the body tree with its displays. Each section is also a
  part that can be placed on its own.
- The Structure panel shows the body tree.
- `BlockRendererRegistry` and the eight hand-written block components move into starter displays, and
  `FallbackBlock` into the starter layout.

## Existing posts and templates

To be planned in detail in a later review (rollout and migration):

- A one-time migration wraps each post's top-level blocks in a new `block.body`. The old `articleBody` text, if any,
  becomes the body's first paragraph. Post kinds then allow only the body (plus lead and related fields).
- Each ContentDesigner block template becomes a display draft on its field (or, when it was used on one page only, that
  placement's overrides). Its views become device trees; its part
  order and hidden parts become the tree's order and leave out nodes. Placements that named the template name the
  display.

## Open points

- Rollout order and phases: see the Module.Seo rollout plan (`docs/rollout.md`); displays come first.
- The node limit per tree, and the exact depth limit.
- Whether a list display may use `children` at all (cost on long lists).
- How a custom kind's options are described to the editors (a small schema on the attribute).
- The SEO policy's exact limits: see the Module.Seo proposal.
