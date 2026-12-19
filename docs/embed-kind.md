# Embeds (the Embed kind)

[العربية](embed-kind.ar.md)

An **Embed** value shows a post or a video of another site in a post: a tweet, a YouTube video, an Instagram post, a
Facebook video. Authors paste its address; the editor shows a preview card. Research #19.

## The value

A JSON string: the item's https address, at most 2048 characters, as the author pasted it (a list of them when the
value is multiple). The provider and the item's id are read from the address every time; nothing else is stored.

| Provider | Key | Addresses | AMP |
|---|---|---|---|
| X | `x` | `x.com/{user}/status/{id}`, `twitter.com/...` | `amp-twitter` |
| YouTube | `youtube` | `youtube.com/watch?v=`, `youtu.be/`, `/shorts/`, `/embed/`, `/live/` | `amp-youtube` |
| Instagram | `instagram` | `instagram.com/p/`, `/reel/`, `/tv/` | `amp-instagram` |
| Facebook video | `facebook` | `facebook.com/{page}/videos/{id}`, `/watch/?v=`, `/reel/{id}` | `amp-facebook` |
| Web page | `iframe` | any https address on a host the tenant lists | `amp-iframe` |

## Configuration

```json
{ "key": "url", "label": "Address", "kind": "Embed", "required": true, "embed": { "providers": ["youtube", "x"] } }
```

`providers`: the providers this value takes, each once; absent or empty: any the tenant allows. An Embed has no
`schemaProperty` (the server refuses one): another site's content is not part of the post's JSON-LD. It can be indexed
as `keyword` or `exists`. Displays show it as `embed` (default) or `link`.

The starter **`block.embed`** has `url` (Embed, required) and `caption` (Text, 300), the width and align styles, and a
starter `default` display. Every starter body and section takes it; a tenant installed before gets it by running the
body upgrade (`POST /catalog/starter-fields/body-upgrade`) or installing it from the starter library.

## Tenant and host settings

Section `DynamicFields:Embeds` (the Host Modules page):

| Setting | Default | Meaning |
|---|---|---|
| `Providers` | `x,youtube,instagram,facebook` | The providers every tenant allows. `iframe` is off unless listed. |
| `Tenants:{tenant}` | | A tenant's own list instead (empty: none). |
| `IframeHosts` | empty | The hosts the `iframe` entry accepts (a host and its subdomains), comma-separated. |
| `TenantIframeHosts:{tenant}` | | A tenant's own hosts instead. |
| `OEmbedTimeoutSeconds` | `5` | How long one oEmbed request may take (1 to 30). |
| `OEmbedCacheMinutes` | `60` | How long an oEmbed answer is kept (a failure: one minute). |
| `FacebookAccessToken` | empty | `app-id|client-token`: Instagram and Facebook answer oEmbed only with one. |

## Checks

The engines check the shape (a string of 1 to 2048 characters, `not-embed`); then, the same for both engines: the
address is one a provider has (`embed-unknown`), the field takes that provider (`embed-not-in-field`) and the tenant
allows it (`embed-not-allowed`). Nothing is fetched to check a value. Texts in Arabic and English
([issue codes](issue-codes.md)).

## oEmbed previews

`GET /embeds/preview?url=` (read right) answers what an address is: provider, item id, canonical address, the player's
address, whether the tenant allows it, and the provider's oEmbed title, author and thumbnail. The server asks only the
provider's own oEmbed endpoint (a fixed host; the address is a query value, so it cannot be pointed elsewhere), with
the timeout, reading at most 64 KB, and keeps the answer. Only plain text is kept: the provider's `html` is never read.
`GET /embeds/settings` lists every provider, whether the tenant allows it, and the iframe hosts.

## Rendering (DynamicFields.Rendering)

- **Web pages:** `figure[data-df-embed][data-df-provider]` with a consent placeholder (`[data-df-embed-consent]`: the
  title, author, a note on what loading does, a `button[data-df-embed-load]` and a link to the provider). The player, an
  iframe of the provider's own embed page built from the id (YouTube's no-cookie domain, X with do-not-track), waits in
  an inert `template[data-df-embed-frame]`: nothing of the provider loads (no frame, script or image) until the click.
  `EmbedMarkup.ConsentScript` does the swap; `PageDocument` adds it inline to pages that need it. No provider script is
  ever used.
- **AMP pages:** the provider's AMP component, responsive; `PageDocument` adds its extension script.
- **Previews** (`Preview`: the studio, the builder): a card (`[data-df-embed-card]`) with the provider, title, author,
  thumbnail and a link; no frame, no script.
- A provider the tenant no longer allows (`RenderSources.EmbedProviders`) shows as a link.
- Texts follow the page's culture (Arabic or English); styles are the host's (data attributes, theme tokens, logical
  properties for RTL).

## The host's part

- `RenderNeeds.Collect(...).Embeds` lists the addresses; ask `GET /embeds/preview` for each (cached) and pass
  `RenderSources.Embeds` (`RenderEmbed(Title, AuthorName, ThumbnailUrl)`) and `RenderSources.EmbedProviders` from
  `GET /embeds/settings`.
- Style `[data-df-embed]`, `[data-df-embed-consent]` and `[data-df-embed-card]` with the theme's tokens, light and dark.
