using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.DynamicFields.Rendering.Starters;

namespace soft.square.net.DynamicFields.Rendering.Catalog;

/// <summary>
/// The fields and displays a render needs, at hand (rendering is synchronous): a field version by key and number, and
/// the display that serves a field version by key. Load one with <see cref="RenderCatalogLoader"/>.
/// </summary>
public interface IRenderCatalog
{
    RenderField? Field(string key, int version);

    /// <summary>The display of <paramref name="field"/> keyed <paramref name="display"/> that serves <paramref name="version"/>, or null.</summary>
    ResolvedDisplay? Display(string field, int version, string display);
}

/// <summary>An <see cref="IRenderCatalog"/> in memory, filled by a loader or by hand (tests, previews).</summary>
public sealed class RenderCatalog : IRenderCatalog
{
    private readonly ConcurrentDictionary<(string, int), RenderField> _fields = new();
    private readonly ConcurrentDictionary<(string, int, string), ResolvedDisplay?> _displays = new();

    public RenderCatalog Add(RenderField field)
    {
        _fields[(field.Key, field.Version)] = field;
        return this;
    }

    /// <summary>The display (null: the field has none of that key) that serves a field version.</summary>
    public RenderCatalog Add(string field, int version, string key, ResolvedDisplay? display)
    {
        _displays[(field, version, key)] = display;
        return this;
    }

    public RenderField? Field(string key, int version) => _fields.GetValueOrDefault((key, version));

    public ResolvedDisplay? Display(string field, int version, string display) => _displays.GetValueOrDefault((field, version, display));

    /// <summary>Whether the display was asked for already (found or not).</summary>
    public bool Knows(string field, int version, string display) => _displays.ContainsKey((field, version, display));
}

/// <summary>One display asked of <c>POST /displays/resolve</c>.</summary>
public sealed record DisplayRequest(string Field, int Version, string? Display = null, bool Draft = false);

/// <summary>One answer of <c>POST /displays/resolve</c>: empty <see cref="Displays"/> = none (use the starter layout).</summary>
public sealed record DisplayResolution(string Field, int Version, string? Display, bool FieldFound, IReadOnlyList<ResolvedDisplay> Displays);

/// <summary>Where a loader gets fields and displays: the DynamicFields API, a server's own repositories, a test.</summary>
public interface IRenderCatalogSource
{
    Task<RenderField?> FieldAsync(string key, int version, CancellationToken ct = default);

    Task<IReadOnlyList<DisplayResolution>> ResolveAsync(IReadOnlyList<DisplayRequest> requests, CancellationToken ct = default);
}

/// <summary>
/// Loads what rendering a content tree needs: every field version in it, the display asked for the root and, following
/// the displays' <c>children</c> nodes, the displays they name for the children, in as few resolve calls as the tree
/// is deep. Display keys tried for a child: the node's choice, then <c>default</c>, then <c>card</c>.
/// </summary>
public sealed class RenderCatalogLoader(IRenderCatalogSource source)
{
    /// <summary>
    /// Ask for the display <b>drafts</b> (each request's <see cref="DisplayRequest.Draft"/>): a display's draft where it
    /// fits the field version, else its published revision. For previews and the studio's checks only: the API answers
    /// only callers with <c>dynamicfields.displays</c>, and nothing loaded this way is cached by
    /// <see cref="HttpRenderCatalogSource"/>. Keep such a catalog to the request that loaded it.
    /// </summary>
    public bool Drafts { get; init; }

    public Task<RenderCatalog> LoadAsync(RenderContent root, string display, Device device, CancellationToken ct = default,
        RenderCatalog? into = null) => LoadListAsync([root], display, device, ct, into);

    /// <summary>
    /// What rendering many posts with one display needs (<see cref="DisplayPageRenderer.RenderListAsync"/>): the fields
    /// of every post and the display of each kind, in as few resolve calls as for one post.
    /// </summary>
    public async Task<RenderCatalog> LoadListAsync(IEnumerable<RenderContent> roots, string display, Device device, CancellationToken ct = default,
        RenderCatalog? into = null)
    {
        var catalog = into ?? new RenderCatalog();
        var all = roots.Where(r => r is not null).ToList();
        await FieldsAsync(all, catalog, ct);

        var wanted = all.Select(r => (Content: r, Keys: (IReadOnlyList<string>)[display])).ToList();
        for (var round = 0; round < DisplayView.MaxDepth && wanted.Count > 0; round++)
        {
            var asks = wanted.SelectMany(w => w.Keys.Select(k => (w.Content.Field, w.Content.FieldVersion, Key: k)))
                .Where(a => !catalog.Knows(a.Field, a.FieldVersion, a.Key)).Distinct().ToList();
            if (asks.Count > 0)
            {
                var answers = await source.ResolveAsync([.. asks.Select(a => new DisplayRequest(a.Field, a.FieldVersion, a.Key, Drafts))], ct);
                foreach (var a in asks)
                {
                    var answer = answers.FirstOrDefault(r => r.Field == a.Field && (r.Version == a.FieldVersion || a.FieldVersion == 0) && r.Display == a.Key);
                    catalog.Add(a.Field, a.FieldVersion, a.Key, answer?.Displays.FirstOrDefault(d => d.Key == a.Key));
                }
            }

            var next = new List<(RenderContent Content, IReadOnlyList<string> Keys)>();
            foreach (var (content, keys) in wanted)
            {
                var field = catalog.Field(content.Field, content.FieldVersion);
                var tree = keys.Select(k => catalog.Display(content.Field, content.FieldVersion, k)
                        ?? (field is null ? null : StarterDisplays.For(field, k)))
                    .FirstOrDefault(d => d is not null)?.Trees.For(device);
                foreach (var node in tree is null ? [] : ChildrenNodes(tree))
                    foreach (var child in content.Children ?? [])
                        next.Add((child, DisplayView.ChildKeys(node, child.Field)));
                if (tree is null) // the starter layout shows each child with its default display
                    foreach (var child in content.Children ?? [])
                        next.Add((child, DisplayView.ChildKeys(null, child.Field)));
            }
            wanted = next;
        }
        return catalog;
    }

    private async Task FieldsAsync(IReadOnlyList<RenderContent> roots, RenderCatalog catalog, CancellationToken ct)
    {
        var all = new HashSet<(string, int)>();
        void Walk(RenderContent c, int depth)
        {
            if (depth > 12) return;
            all.Add((c.Field, c.FieldVersion));
            foreach (var child in c.Children ?? []) Walk(child, depth + 1);
        }
        foreach (var root in roots) Walk(root, 1);
        foreach (var (key, version) in all)
            if (catalog.Field(key, version) is null && await source.FieldAsync(key, version, ct) is { } field)
                catalog.Add(field);
    }

    private static IEnumerable<DisplayNode> ChildrenNodes(DisplayNode node)
    {
        if (node.Kind == NodeKinds.Children) yield return node;
        foreach (var nested in node.Nodes ?? [])
            foreach (var found in ChildrenNodes(nested))
                yield return found;
    }
}

/// <summary>
/// The DynamicFields API as a catalog source, for client modules: <c>GET /api/dynamicfields/fields/{key}/versions/{n}</c>
/// and <c>POST /api/dynamicfields/displays/resolve</c> through the given client (its base address, tenant header and
/// token set by the host). Published field versions never change, so they are cached for good; displays for
/// <paramref name="displayLifetime"/> (default 5 minutes), per tenant. Draft asks always go to the API and their answers
/// are never cached.
/// <para>
/// Only a 404 means "not there": no such field version (<see cref="FieldAsync"/> returns <c>null</c>), or no resolve
/// endpoint (that batch has no answers). Any other failure (5xx, 408, 429, 401/403, ...) throws an
/// <see cref="HttpRequestException"/> with the <see cref="HttpRequestException.StatusCode"/>, so a caller can tell
/// "DynamicFields is unavailable" from "DynamicFields has no such field".
/// </para>
/// </summary>
public sealed class HttpRenderCatalogSource(HttpClient http, Func<string?>? tenant = null, TimeSpan? displayLifetime = null) : IRenderCatalogSource
{
    private static readonly ConcurrentDictionary<(string, string, int), RenderField?> Fields = new();
    private static readonly ConcurrentDictionary<(string, string, int, string), (DisplayResolution Answer, DateTimeOffset At)> Displays = new();

    private string Tenant => tenant?.Invoke() ?? "";

    public async Task<RenderField?> FieldAsync(string key, int version, CancellationToken ct = default)
    {
        if (version > 0 && Fields.TryGetValue((Tenant, key, version), out var hit)) return hit;
        using var response = await http.GetAsync($"api/dynamicfields/fields/{Uri.EscapeDataString(key)}/versions/{version}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        ThrowUnlessSuccess(response, "field");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(RenderJson.Options, ct);
        var field = body.TryGetProperty("field", out var f) ? f.Deserialize<RenderField>(RenderJson.Options) : null;
        if (field is not null) Fields[(Tenant, key, field.Version)] = field;
        return field;
    }

    public async Task<IReadOnlyList<DisplayResolution>> ResolveAsync(IReadOnlyList<DisplayRequest> requests, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var lifetime = displayLifetime ?? TimeSpan.FromMinutes(5);
        var answers = new List<DisplayResolution>();
        var missing = new List<DisplayRequest>();
        foreach (var r in requests)
        {
            if (!r.Draft && r.Display is { } d && Displays.TryGetValue((Tenant, r.Field, r.Version, d), out var hit) && now - hit.At < lifetime)
                answers.Add(hit.Answer);
            else missing.Add(r);
        }
        for (var i = 0; i < missing.Count; i += 200)
        {
            var batch = missing.Skip(i).Take(200).ToList();
            using var response = await http.PostAsJsonAsync("api/dynamicfields/displays/resolve", new { items = batch }, RenderJson.Options, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) continue;
            ThrowUnlessSuccess(response, "display");
            var got = await response.Content.ReadFromJsonAsync<List<DisplayResolution>>(RenderJson.Options, ct) ?? [];
            foreach (var answer in got)
            {
                answers.Add(answer);
                // Drafts are never cached: not the answers to a draft ask, nor any answer that carries a draft.
                if (answer.Display is { } d && !answer.Displays.Any(x => x.IsDraft)
                    && !batch.Any(b => b.Draft && b.Field == answer.Field && b.Display == d))
                    Displays[(Tenant, answer.Field, answer.Version, d)] = (answer, now);
            }
        }
        return answers;
    }

    private static void ThrowUnlessSuccess(HttpResponseMessage response, string what)
    {
        if (response.IsSuccessStatusCode) return;
        throw new HttpRequestException(
            $"DynamicFields answered {(int)response.StatusCode} ({response.ReasonPhrase}) when asked for a {what}.",
            null, response.StatusCode);
    }

    /// <summary>Forgets the displays of a field (on <c>dynamicfields.display-published.v1</c>, when the host hears it).</summary>
    public static void Forget(string tenant, string field)
    {
        foreach (var key in Displays.Keys.Where(k => k.Item1 == tenant && k.Item2 == field)) Displays.TryRemove(key, out _);
    }
}
