using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Lookups;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.Share.All;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// A Term value and its vocabulary (a Taxonomies scheme): the builder's choice and its round trip, the editor's chips
/// and the tree picker it opens, and what shows without Taxonomies.
/// </summary>
public sealed class TermValueTests : BunitContext
{
    private const string PickDialog = "Module.Taxonomies/pick-terms";

    /// <summary>Taxonomies' lookups, or none when it is not installed.</summary>
    private sealed class Lookups(bool installed = true) : ILookupService
    {
        public List<string> Resolved { get; } = [];

        private static readonly LookupItem[] Terms =
            [new("1", "Politics") { Extra = new Dictionary<string, string?> { ["SchemeName"] = "Sections" } }, new("2", "Egypt")];

        private static readonly LookupItem[] Schemes = [new("sections", "News sections"), new("topics", "Topics")];

        public Task<IReadOnlyList<LookupDescriptor>> CatalogAsync(bool refresh = false, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LookupDescriptor>>([]);

        public Task<LookupDescriptor?> FindAsync(string key, CancellationToken ct = default) =>
            Task.FromResult(installed
                ? new LookupDescriptor(key, "Module.Taxonomies", key, key, null, null, [], [], [], null, null, "/api/taxonomies/lookups/x")
                : null);

        public Task<LookupPage> SearchAsync(string key, LookupQuery query, CancellationToken ct = default) =>
            Task.FromResult(new LookupPage(key == "taxonomies.schemes" ? Schemes : [], false));

        public Task<IReadOnlyList<LookupItem>> ResolveAsync(string key, IReadOnlyCollection<string> keys, IReadOnlyList<LookupFilter>? filters = null, CancellationToken ct = default)
        {
            Resolved.AddRange(keys);
            return Task.FromResult<IReadOnlyList<LookupItem>>([.. Terms.Where(t => keys.Contains(t.Key))]);
        }
    }

    /// <summary>The dialogs of a host with (or without) Taxonomies: records what the picker was asked, answers as set.</summary>
    private sealed class Dialogs(bool installed = true) : IModuleDialogs
    {
        public List<(string Id, JsonElement Parameters)> Shown { get; } = [];
        public object? Answer { get; set; }

        public Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Shown.Add((dialogId, JsonSerializer.SerializeToElement(parameters, new JsonSerializerOptions(JsonSerializerDefaults.Web))));
            return Task.FromResult(DialogResult.Ok(Answer));
        }

        public bool IsAvailable(string dialogId) => installed && dialogId == PickDialog;

        public IReadOnlyList<ModuleDialogInfo> FindProviders(string capability) =>
            installed && capability == PickerCapabilities.Term ? [new(PickDialog, "Choose terms", [PickerCapabilities.Term])] : [];
    }

    private Dialogs _dialogs = new();
    private Lookups _lookups = new();

    private void Host(bool taxonomies = true)
    {
        _dialogs = new Dialogs(taxonomies);
        _lookups = new Lookups(taxonomies);
        Services.AddLocalization();
        Services.AddSingleton<IModuleDialogs>(_dialogs);
        Services.AddSingleton<ILookupService>(_lookups);
        Services.AddSingleton(Substitute.For<IHttpClientFactory>());
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static FieldSnapshot Field() => new()
    {
        Key = "post.story",
        Version = 1,
        Title = "Story",
        SchemaType = "NewsArticle",
        Properties =
        [
            new FieldProperty { Key = "section", Label = "Section", Kind = PropertyKind.Term, TermScheme = "sections" },
            new FieldProperty { Key = "topics", Label = "Topics", Kind = PropertyKind.Term, Multiple = true, TermScheme = "topics" }
        ],
        Style = [],
        Children = []
    };

    private static ContentEditorState State() =>
        new(Field(), JsonSerializer.SerializeToElement(new { section = "1", topics = new[] { "2" } }), null);

    // ---- the builder --------------------------------------------------------------------------------------------

    [Fact]
    public void The_builder_keeps_a_terms_vocabulary_and_drops_it_for_other_kinds()
    {
        var state = FieldBuilderState.From("block.sample", new FieldDraft
        {
            Title = "Sample",
            SchemaType = "CreativeWork",
            Properties = [new FieldProperty { Key = "section", Label = "Section", Kind = PropertyKind.Term, TermScheme = "sections" }],
            Style = [],
            Children = []
        });

        var row = state.Properties.ShouldHaveSingleItem();
        row.TermScheme.ShouldBe("sections");
        row.ToModel().TermScheme.ShouldBe("sections");

        row.TermScheme = " ";
        row.ToModel().TermScheme.ShouldBeNull();

        row.TermScheme = "sections";
        row.Kind = PropertyKind.Text;
        row.ToModel().TermScheme.ShouldBeNull();
    }

    [Fact]
    public void The_vocabulary_is_chosen_from_the_schemes()
    {
        Host();
        string? chosen = "unchanged";
        var cut = Render<VocabularyPicker>(p => p.Add(x => x.Id, "v").Add(x => x.Value, null).Add(x => x.ValueChanged, (string? v) => chosen = v));

        cut.FindAll("option").Select(o => o.TextContent).ShouldBe(["Any vocabulary", "News sections (sections)", "Topics (topics)"]);
        cut.Find("select#v").Change("topics");
        chosen.ShouldBe("topics");
        cut.Find("select#v").Change("");
        chosen.ShouldBeNull();
    }

    [Fact]
    public void A_vocabulary_that_is_gone_stays_chosen_and_marked()
    {
        Host();
        var cut = Render<VocabularyPicker>(p => p.Add(x => x.Id, "v").Add(x => x.Value, "old"));

        cut.Find("select#v").GetAttribute("value").ShouldBe("old");
        cut.FindAll("option").Select(o => o.TextContent).ShouldContain("old (not found)");
    }

    [Fact]
    public void Without_Taxonomies_the_key_can_still_be_typed()
    {
        Host(taxonomies: false);
        string? typed = null;
        var cut = Render<VocabularyPicker>(p => p.Add(x => x.Id, "v").Add(x => x.ValueChanged, (string? v) => typed = v));

        cut.FindAll("select").ShouldBeEmpty();
        cut.Find("input#v").Input(" sections ");
        typed.ShouldBe("sections");
        cut.Markup.ShouldContain("cannot be published");
    }

    // ---- the editor ---------------------------------------------------------------------------------------------

    [Fact]
    public void Terms_show_by_name_and_are_chosen_in_the_tree_of_their_vocabulary()
    {
        Host();
        var state = State();
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, state));

        cut.FindAll(".df-chip bdi").Select(c => c.TextContent).ShouldBe(["Politics", "Egypt"]);
        cut.Find(".df-chip").GetAttribute("title").ShouldBe("Sections");

        _dialogs.Answer = new
        {
            ids = new[] { "2", "3" },
            items = new[] { new { id = "2", text = "Egypt", detail = "World / Egypt" }, new { id = "3", text = "Cairo", detail = "World / Egypt / Cairo" } }
        };
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Choose terms…").Click();

        var (id, parameters) = _dialogs.Shown.ShouldHaveSingleItem();
        id.ShouldBe(PickDialog);
        parameters.GetProperty("multiple").GetBoolean().ShouldBeTrue();
        parameters.GetProperty("scheme").GetString().ShouldBe("topics");
        parameters.GetProperty("selected").EnumerateArray().Select(e => e.GetString()).ShouldBe(["2"]);
        cut.FindAll(".df-chip bdi").Select(c => c.TextContent).ShouldBe(["Politics", "Egypt", "Cairo"]);
        state.Content()["topics"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["2", "3"]);
    }

    [Fact]
    public void A_single_term_is_changed_or_removed()
    {
        Host();
        var state = State();
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, state));

        _dialogs.Answer = new { ids = new[] { "5" }, items = new[] { new { id = "5", text = "Sport", detail = "Sport" } } };
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Change the term…").Click();

        _dialogs.Shown.ShouldHaveSingleItem().Parameters.GetProperty("multiple").GetBoolean().ShouldBeFalse();
        state.Content()["section"]!.GetValue<string>().ShouldBe("5");

        cut.FindAll(".df-chip-remove")[0].Click();
        state.Content()["section"].ShouldBeNull();
        cut.FindAll("button").Select(b => b.TextContent.Trim()).ShouldContain("Choose a term…");
    }

    [Fact]
    public void Without_Taxonomies_the_ids_stay_and_the_editor_says_why()
    {
        Host(taxonomies: false);
        var state = State();
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, state));

        cut.FindAll(".df-chips-input").ShouldBeEmpty();
        cut.FindAll("input").Select(i => i.GetAttribute("value")).ShouldContain("1");
        cut.Markup.ShouldContain("The Taxonomies module is not installed");
        state.Content()["topics"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["2"]);
        _lookups.Resolved.ShouldBeEmpty();
    }
}
