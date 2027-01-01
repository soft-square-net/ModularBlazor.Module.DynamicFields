# Schema diagram

The field builder's **Schema** tab (shown for a field that exists) draws a published version's JSON Schema, the one the
API exports (`GET /fields/{key}/versions/{number}`), as MudTail's JSON Diagram Viewer: a diagram of cards joined by
curves, a tree of the same JSON, search, and the picture saved as SVG or PNG.

- **Version:** any published version, the newest first. A field with no published version shows nothing yet.
- **Schema:** the node schema (the whole, in the DynamicFields dialect), or the schema of the content or of the style alone.
- **Right to left:** the viewer follows the page's direction, so in Arabic the diagram runs from right to left and the
  Arabic labels (`title`) read correctly. The keys and the JSON itself stay as the API wrote them.
- **Needs:** the host's UI.MudTail from Platform 1.0.0-preview.52 or later, which ships the `json-diagram` plugin. On an
  older host the tab says the diagram cannot be shown; nothing else changes.
- It reads only: there is no editor, so nothing here changes a field.
