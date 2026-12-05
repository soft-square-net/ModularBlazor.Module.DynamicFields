# Search and sharing defaults per post kind

A post kind (a root field such as `post.news`) can give its posts default search and sharing texts: the page title,
the meta description, the share (Open Graph and X) title and description, and a fallback share image. They work like
Drupal's metatag defaults. A post's own value always wins; a default only fills a gap.

## Where they are set

In the field builder, on the first step, under **Search and sharing defaults** (shown for a root field only). The
defaults are part of the field's draft, so they are saved with it and **published with the version**. Posts made with a
version get that version's defaults. A newer version's defaults reach a post when the post moves to that version.
Configuration packs carry them inside the field's draft ([configuration-packs.md](configuration-packs.md)).

| Default | Stands in for | Example |
|---|---|---|
| Default page title | the whole `<title>` when the post has no SEO title | `{headline} \| {site}` |
| Default description | the meta description when the post has none | `{summary}` |
| Default share title | `og:title` (and so `twitter:title`) when the post has no Open Graph title | `{headline}` |
| Default share description | `og:description` (and so `twitter:description`) | `{section}: {summary}` |
| Fallback share image | the social image when the post has neither its own share image nor a main image | a Storage file |

The site's title template (`{title} – {site}`, from Module.Seo's policy) is **not** added to a default page title:
write `{site}` where you want it. A post's own SEO title, or the headline, still goes through the template.

## Tokens

| Token | Value |
|---|---|
| `{headline}` | the post's title value (`headline`, else `name`) |
| `{site}` | the publication's name in the page's language |
| `{section}` | the first section (`articleSection`, else `genre`); a term's name in the language |
| `{summary}` | the `abstract`, else the description, else the start of the body (at most 160 characters, cut at a word) |
| `{author}` | the first byline (`author`), else the first member named as an author |
| `{date}` | the publication date, written in the language on the Gregorian calendar (`5 December 2026`) |

An unknown token, or a token whose value is empty, renders as nothing. A separator left alone at either end or doubled
(`Headline | ` with no site name) is removed. The builder lists unknown tokens under each template. A template that
renders empty is skipped, as if it were not set.

## The order of precedence

| Value | Order |
|---|---|
| Title | `seoTitle` → default page title → headline |
| Description | `description` → default description |
| Share title | `ogTitle` → default share title → `seoTitle` → headline |
| Share description | `ogDescription` → default share description → description (as resolved) |
| Share image | `ogImage` → main image → fallback share image |

X's own values (`xTitle`, `xDescription`, `xImage`) fall back to the share values, as before.

The page's JSON-LD uses the fallback share image as `image` when the post has no image of its own or in its contents,
so the rich-result check (`POST /content/rich-result`) does not report a missing image that the page has. A default
that resolves too long still gets Module.Seo's usual length warnings, and the message names the template.

## For other modules

- **Rendering** (`soft.square.net.DynamicFields.Rendering`): `PageHead.Build` applies the defaults.
  `SeoHead.Resolve(root, catalog, sources, culture, siteName)` gives each resolved value, where it came from (`Post`,
  `Default`, `Fallback`, `None`), the post value that replaces it and the template. `RenderNeeds.Collect` includes the
  fallback image's id, so hosts look it up with the rest. A host needs a Rendering package from this version on.
- **API**: `POST /api/dynamicfields/content/seo-defaults` `{ root, culture?, siteName?, names? }` returns the same
  (`names`: the names of the terms, concepts and members the post names, by id). Module.Seo's checks read it, so a post
  that relies on a default is checked on the resolved text and gets no "missing" warning.
- **Field JSON**: a version's `field.seoDefaults` `{ title, description, shareTitle, shareDescription, image }`.

## Limits

Each template has at most 300 characters; the image is a file id of at most 128. Only a root field has defaults.
