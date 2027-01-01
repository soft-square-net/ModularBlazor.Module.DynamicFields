# The listing block (`block.listing`)

[العربية](listing-block.ar.md)

A starter block that shows one property listing of the Real Estate module as a card inside a post, such as a news story
about a new project or a market report.

| Value | Meaning |
| --- | --- |
| `listing` (required) | The listing, picked from the `realestate.listings` lookup: `{ "key": "<listing id>", "text": "<its title when picked>" }` |
| `hidePrice` | Yes: the card leaves the price out. Empty or no: the price is shown |

## Using it

1. Install the `block.listing` starter field.
2. Add it to the child rules of your copy of `block.body` (or `block.section`) and publish. No body holds it by itself.
3. Add the block to a post and pick the listing. The picker needs the Real Estate module and the `realestate.read` right.

The picker lists the listings that are on the public site. A stored pick still resolves after the listing has left the
market (sold, expired, withdrawn, hidden): its title is marked "(not on the market)", so the post never breaks.

## What readers see

Content Designer draws the block on the post's designed page and AMP page with the card Real Estate serves for a listing
(`GET /api/realestate/public/listings/{id}/card`). A listing that is not on the market draws nothing, and the editor sees
that it is not on the market. Content's own display render leaves the block out, as it does for `block.posts`.

The values have no schema.org property: JSON-LD does not include them.
