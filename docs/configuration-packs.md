# Fields and displays in configuration packs

[العربية](configuration-packs.ar.md)

A configuration pack carries a tenant's setup from one tenant to another as one versioned file. The platform builds and
installs packs (**Administration → Packs**, or a tenant seed); each module adds its own part. This module's part holds
**fields** and **displays**. It needs platform `1.0.0-preview.21` or newer.

## What the part holds

`dynamicfields.pack-part`, version 1:

| Property | What it is |
| --- | --- |
| `fields` | Each field's `key`, the published `version` it came from (0: it was only a draft) and its `draft`: values, style choices, children, groups, form modes, URL prefix, search and sharing defaults ([seo-defaults.md](seo-defaults.md)) |
| `displays` | A [display bundle](display-bundles.md) |

Everything is named by key. An export adds the child fields of every chosen field and the fields of every chosen
display. It takes each field's newest published version, and the draft only for a field never published. Media values are
field values, so they travel with their field; the files themselves do not.

## Installing

The report names what happens to every field and display before anything is saved.

| In this tenant | Result |
| --- | --- |
| No such key | **Create**. Published as version 1 when the pack's came from a published version, else a draft |
| The same | **Skip**. Installing a pack twice changes nothing |
| Different, same key | **Conflict**: this tenant's is kept. Choose *replace* and the pack's is saved as the **draft** only; publish it yourself |

These **block** the install, and then nothing is saved:

- a post field's URL prefix belongs to another published post field;
- a child field is neither in the tenant nor in the pack;
- a display does not fit its field;
- publishing would be refused (indexed Search names, lookup bindings);
- you lack `dynamicfields.manage` (fields) or `dynamicfields.displays` (displays).

All of this module's part is saved in one transaction. When a later module's part fails, the platform asks this module to
undo: it removes what it created and restores the drafts it replaced, but leaves anything changed since.

## Limits

- Version numbers belong to the tenant: a created field starts at version 1, whatever it was at the source.
- A tenant seed installs without a user, so it does not check that lookup bindings exist.
- Two fields that contain each other, both new to the tenant, cannot be published by a pack: publish one by hand first.
- Starter library fields are ordinary fields: a tenant that changed one sees a conflict.
- At most 200 fields and 200 displays.
