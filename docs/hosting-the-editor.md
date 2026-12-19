# Hosting the node editor

Other modules show DynamicFields' node editor in two ways, and never reference this module:

1. **As a dialog**: `Module.DynamicFields/edit-content`, opened by id through `IModuleDialogs`.
2. **Inline, in one of their own panes**: the dock panel `Module.DynamicFields:node-editor`, mounted with the
   platform's `mb-module-panel` root component.

The Content Designer uses both:

- **E2**: double-clicking a value on the canvas opens the dialog on that value.
- **E3**: Properties shows the panel for the selected content.

[العربية](hosting-the-editor.ar.md)

## The dialog: opening on a value, read only

The dialog takes these parameters, alongside the ones in the README (`field`, `version`, `content`, `style`, `nodeId`,
`group`, `suggestions`, `postId`, `culture`, `mode`):

| Parameter | Meaning |
| --- | --- |
| `focus` | A value key, such as `"image"`. The editor opens on that value: its row is outlined and takes the keyboard focus. If the form mode would hide the value, the whole form opens instead. An unknown key changes nothing. |
| `readOnly` | `true` shows the values without letting them change. One disabled fieldset covers inputs, pickers and lookups. There is no Save button, only Close. |
| `reason` | Why the dialog is read only, such as "Held by Sara until 10:30". It is shown above the form. Without it, the dialog says "You can read these values, not change them." |

```csharp
await ModuleDialogs.ShowAsync("Module.DynamicFields/edit-content",
    new { field = "block.image", content, style, nodeId, focus = "image", readOnly = !canEdit, reason });
```

## A field's own editor dialog

A field may name another module's dialog that edits its content instead of the generic editor (the field's
`editorDialog`, for example `"Module.Media/edit-image"`). The field builder lists the candidates with a picker; the id
is never typed.

### Offering a dialog

A dialog is offered as a content editor when it declares the capability `editor:content`:

```csharp
[ClientDialog("Module.Media/edit-image", Title = "Edit image",
    Provides = new[] { "editor:content", "editor:read-only" })]
```

| Capability | Meaning |
| --- | --- |
| `editor:content` | The dialog edits one content node and accepts the parameters below. Only dialogs that declare it are listed in the builder (`IModuleDialogs.FindProviders`, read from the catalog, no module loaded). |
| `editor:read-only` | The dialog honours `readOnly`: it shows the values, changes nothing, and has no Save. **A dialog that doesn't declare it gets a disabled button in the Studio** wherever the values may not be changed, with the reason as its description. |

DynamicFields' own `Module.DynamicFields/edit-content` declares both, as does `Module.DynamicFields/edit-image`, the
image dialog ([image-field.md](image-field.md)).

Declare a `Title` too: the builder's picker and the Content Designer's "Open the editor" button show it (read from
`FindProviders("editor:content")`).

### The parameters a field dialog must accept

The caller always supplies these run-time parameters. A dialog must accept them all, and must ignore the ones it does
not use rather than fail. A field never overrides them.

| Parameter | Type | Meaning |
| --- | --- | --- |
| `field` | string | The field's key, such as `"block.image"`. |
| `version` | number? | The field version the content was written with; none or 0: the newest. |
| `content` | object | The node's values, keyed by value key. |
| `style` | object | The node's style choices. |
| `nodeId` | string? | The node's id. Return it unchanged: translations and design overlays key on it. |
| `readOnly` | bool? | `true`: show the values, change nothing, no Save (only Close). Honoured only by a dialog that declares `editor:read-only`; other dialogs are not opened read only. |
| `reason` | string? | Why it is read only, such as "Held by Sara until 10:30". Show it above the form. |
| `focus` | string? | A value key to open on: outline that value and give it the keyboard focus. An unknown key changes nothing. |
| `richTextReadOnly` | bool? | `true`: the rich text values are shown, not changed, while the others stay editable. With nothing else to change there is no Save. |
| `richTextReason` | string? | Why the rich text values are read only. Show it under each of them. |
| `postId` | string or number? | The post the node belongs to, for suggestions and lookups. |
| `culture` | string? | The language being edited, such as `"ar"`. Text values are in that language. |

The dialog closes with `{ field, version, nodeId, content, style }`; a caller needs at least `content` and `style`. Content and the Content Designer still check and
save the answer, so the server stays the rule: a dialog that ignored `readOnly` is refused at save, after the user
has done the work. That is why read-only support is declared, not assumed.

### Which dialog opens

The field's own dialog when the user's catalog has it (`IModuleDialogs.IsAvailable`), otherwise
`Module.DynamicFields/edit-content`. A stored id that is no longer available is kept: the builder shows it, marked
"not available", and saves it back unchanged, so the field's dialog returns when its module is installed again.

## The inline panel

The panel is a dock panel of a **hosting point** that no dock lists:

```csharp
[assembly: DockPanel("node-editor", "Values", typeof(NodeEditorPanel),
    ForStudio = "contentdesigner.values", ForContext = new[] { "dynamicfields.node" })]
```

A host finds it with `IStudioPanels.For("contentdesigner.values")`. It mounts the panel into an element of its own:

```js
Blazor.rootComponents.add(element, 'mb-module-panel',
  { contribution: 'Module.DynamicFields:node-editor', contextKey: 'dynamicfields.node' });
```

The host and the panel talk through the page context (`IPageContext`). The values are JSON in web naming:

| Key | Set by | Value |
| --- | --- | --- |
| `dynamicfields.node` | the host | The request: `{ token, field, version?, content?, style?, nodeId?, postId?, culture?, mode?, focus?, readOnly, reason?, busy, issues? }` |
| `dynamicfields.node.editing` | the panel | The request's token, once, when the user starts changing it. The host may take a lock then. |
| `dynamicfields.node.draft` | the panel | The values not applied yet, `{ token, content, style }`, set again on each change and cleared when they match the request's (Cancel, a new token, the panel closed). Not checked and never saved. |
| `dynamicfields.node.apply` | the panel | The answer: `{ token, n, field, version, nodeId, content, style }`, after the server checked the values (`validate-node`). |

How the two work together:

- **`token`** changes whenever the host's values change: loaded again, saved, or changed by someone else. The panel then
  shows the new values and drops what was typed. A host builds the token from what it shows, for example the content
  id and the time it was loaded.
- **`draft`** lets the host act while the user types. The Content Designer checks each one (`validate-node`) and shows
  what it finds in its Problems panel and on its canvas. A host may ignore the key.
- **Apply** checks the required values, then asks the server. When both pass, the panel sets `apply` and waits.
- **The host saves.** It saves wherever the values live, clears `apply`, and sets a new request. If it did not save
  (refused, or no right), it clears `apply` and keeps the token: the panel offers Apply again, with what the user typed.
  The panel never saves by itself, so who may change the values stays the host's decision.
- **`busy`**: the host is saving, so Apply waits.
- **`issues`**: the host's own refusals by owner path (`/content/{key}`), shown beside the values.
- **`readOnly` and `reason`** work as in the dialog. The panel shows no Apply or Cancel.
- **The form mode** works as in the dialog: the header's switcher, the user's choice kept per field, and `focus`
  bringing in the whole form when needed. While the same field is shown, the user's switch is kept from node to node.

Cancel puts back the host's values.

## Accessibility

- The panel is a labelled region ("Values").
- The values are one fieldset, whose legend is the field's title.
- The value opened on is a labelled group that takes the focus once.
- The note beside Apply ("Not applied yet", "Saving…") is a polite live region.
- A read-only form is disabled as a whole, so screen readers say it, and the reason is a status message.
