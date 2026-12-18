# The image field: an image with its alternative text, description and keywords

Arabic: [image-field.ar.md](image-field.ar.md).

An image here is a file together with the words that describe it. An author chooses or uploads the picture and writes the
words beside it, in one dialog.

## Adding it to a field

In the builder's **Values** step: **Add an image (with alt text, description and keywords)**. It adds four values:

| Value | Kind | Notes |
| --- | --- | --- |
| `image` | Asset, accepts `image/*` | published as schema.org `image` (`contentUrl` in an `ImageObject`) |
| `imageAlt` | Text, up to 250 characters | the alternative text, required while the image is set |
| `imageDescription` | Text, up to 1000 characters | |
| `imageKeywords` | Keyword, a list | |

When the field already has an image value without a description or keywords (a new post has one), the button reads
**Add alt text, description and keywords to "Image"** and gives that value the texts instead of adding a second image.

Or choose the widget **Image with alt, description and keywords** on a single Asset value that exists (the value's
*Widget and picker* part): the value then accepts images, and the texts it lacks are added.

The alternative text is required outright when the image is required, and otherwise by a rule, "required when the image
is set", so a post with no picture asks for no alternative text. As for every file's texts, an empty one takes Media's
text and counts as filled once a file is set, also where Media is not installed: nothing fills it there.
The check that needs Media is Content's, at publish: a post whose alternative text is empty, when Media has none for the
file in the post's language, is refused.

The starter `block.image` has `alt`, `description` and `keywords`. An installed library gets the two new values with a
starter update.

## What is stored

The image stays a plain file id, and its texts are values of their own. So everything that works for files and texts
works here: Media's texts ([asset-texts.md](asset-texts.md)), version pins, withdrawals and holds, translation, and the
values' rules (required when, show when, patterns).

Which values are an image's texts, for a single Asset value `photo`:

| Text | Value |
| --- | --- |
| alt | `photoAlt`, else `alt`, else (an `ImageObject` field) the value published as `description` |
| description | `photoDescription`, else, in an `ImageObject` with only this file, `description` |
| keywords | `photoKeywords`, else, in the same case, `keywords` |

The rule lives in two places that are kept the same: `ImageValues` (Core) and `ImageTexts` (DynamicFields.Rendering).

The image widget is the default of a single Asset value that accepts only images and has a description or keywords of
its own. A widget that was chosen (by the value or by a form mode) wins. An image value with only an alternative text
keeps the file picker.

## Editing

The form shows the image as one card (picture, file name, texts) with **Edit image…** and **Remove**. Edit opens
`Module.DynamicFields/edit-image`:

- **Choose from library…** opens the file picker (`picker:asset`: Module.Media's, else Module.Storage's). When Media
  knows the file, an empty description and keywords are filled with Media's (copied when picked). The alternative text is
  left empty to inherit Media's.
- **Upload…** saves the file with `Module.Storage/save-file` (images up to 25 MB). Published pages can only show files in
  public folders.
- Without Media and Storage, the file's id is typed. Without the Keywords module, keywords are typed as words (Enter or a
  comma adds them).

The dialog declares `editor:content` and `editor:read-only`, so a field may name it as its editor dialog
([hosting-the-editor.md](hosting-the-editor.md)). It then edits the whole node (the other values are below the image),
checks it on the server and closes with `{ field, version, nodeId, content, style }`, as `edit-content` does.

The content form opens it on one image instead: it passes `value: "<the image's key>"` (and the field as `definition`,
so a draft in the builder's preview works), and it closes with `{ content, files, concepts }`. The node is checked when
it is saved.

## What a page says

- The alternative text is the `alt` of the rendered image.
- In JSON-LD (the server's and DynamicFields.Rendering's), the image's `ImageObject` gets `description` (the
  description, else the alternative text) and `keywords` (the concepts' names, or the typed words). This applies only to
  an image with a description or keywords value of its own; other content is published as before.
- The default display of `block.image` shows the picture, caption and credit, not the description or keywords. Add them
  to a display to show them.
