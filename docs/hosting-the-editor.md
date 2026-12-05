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
