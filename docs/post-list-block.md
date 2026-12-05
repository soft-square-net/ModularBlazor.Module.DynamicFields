# The post list block (`block.posts`)

[العربية](post-list-block.ar.md)

A starter block that shows other posts on a page, such as a front: one post, or the newest posts of a section, a tag or
the whole site, each through its post kind's list display (`card`, `teaser` or `list-item`, see [displays.md](displays.md#lists)).

| Value | Meaning |
| --- | --- |
| `source` (required) | `latest`, `section`, `tag` or `post` |
| `display` | `card` (when empty), `teaser` or `list-item` |
| `post` | The post's public id, for `source: post` |
| `section` | A section term, for `source: section` |
| `tag` | A Keywords concept, for `source: tag` |
| `count` | 1 to 20 posts, 5 when empty |
| `heading` | A heading above the posts (translatable) |

## Using it

1. Install the `block.posts` starter field.
2. Add it to the child rules of your copy of `block.body` (or `block.section`) and publish. No body holds it by itself.
3. Add the block to a post and design it in Content Designer.

Content Designer draws it on the post's designed page and AMP page. The posts' HTML comes from Content's public lists,
so it is the published versions, with their pinned files and the placeholders of withdrawn ones. Content's own display
render (`/posts/{id}/render`, `/public/{publicId}/render`, reader formats) leaves the block out.

The values have no schema.org property: JSON-LD does not include them.
