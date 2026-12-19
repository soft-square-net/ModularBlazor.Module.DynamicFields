# The term field: terms from a vocabulary

Arabic: [term-field.ar.md](term-field.ar.md).

A **Term** value holds terms of the Taxonomies module: a section, a genre, a topic. The field builder says which
vocabulary (taxonomy scheme) it takes them from, and whether it holds one term or several; the author picks them in a
tree.

## In the builder

In the **Values** step, add a value of the kind **Taxonomy term** (or take a suggested one, such as `articleSection`).

- **Vocabulary** (*Settings*): one of the tenant's schemes, listed from the `taxonomies.schemes` lookup, or **Any
  vocabulary**, the default and what older fields have: terms of every scheme, not checked.
- **List (several values)** (*Kind*): one term or several.

Without Taxonomies, or without the right to read it, the scheme's key is typed.

A rule that looks at a Term value ("show the local note while Section is Egypt") picks the term in the same tree,
limited to that value's vocabulary. A list is tested with **contains**.

## Choosing

The form shows the chosen terms as chips by name. **Choose a term…** / **Choose terms…** opens
`Module.Taxonomies/pick-terms` (`picker:term`) with `{ multiple, selected, scheme }`: the vocabulary as a tree, with
expand and collapse, search (case, accents and Arabic letter forms ignored) that keeps the broader terms above each
match, the keyboard (arrows, Home, End, Space, Enter) and right to left in Arabic. Without a picker dialog, the ids are
typed.

## What is stored

The term's id as text (`"3"`), or a list of ids. Content made before is read as it was.

## Checks

- **Content** (`/content/validate`, `validate-node`, `validate-partial`): each term of a value with a vocabulary must
  belong to that scheme (`term-not-in-vocabulary`). When the terms can't be read (Taxonomies not installed or not
  active, or no right to read it) the value is refused (`terms-unavailable`): it is never accepted unchecked. Contents
  runs these checks again when a post is approved, scheduled or published.
- **Publishing the field** needs Taxonomies and an existing scheme.
- **Required** and the other rules work as for any value.

## On the page

Pages and JSON-LD show terms by name (`articleSection` as text, `about` as a `Thing` with its name). A term has one
name, in its scheme's language. On a page in another language, Contents uses the name of the term's linked Keywords
concept in that language when the concept has one, and otherwise the term's own name.
