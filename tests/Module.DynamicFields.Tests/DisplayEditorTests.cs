using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Starters;
using soft.square.net.Module.DynamicFields.Displays;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using Core = soft.square.net.WebApi.Modules.DynamicFields.Core;
using RM = soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Module.DynamicFields.Tests;

public class DisplayEditorTests
{
    // ───────────── the starter library, as the tab gets it ─────────────

    /// <summary>A starter field's version 1 as the API serves it (the client's FieldSnapshot).</summary>
    private static FieldSnapshot Snapshot(string key)
    {
        var draft = Core.FieldAggregate.StarterFields.Find(key)!.Draft;
        var snapshot = CoreSnapshot(key, draft);
        return JsonSerializer.Deserialize<FieldSnapshot>(JsonSerializer.Serialize(snapshot, Core.FieldAggregate.FieldJson.Options),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static Core.FieldAggregate.FieldSnapshot CoreSnapshot(string key, Core.FieldAggregate.FieldDraft draft) =>
        new(key, 1, draft.Title, draft.Description, draft.SchemaType, draft.CanBeRoot, draft.Properties, draft.Style,
            [.. draft.Children.Select(c => new Core.FieldAggregate.PinnedChild(c.FieldKey, 1, c.Min, c.Max, c.SchemaProperty))],
            draft.EditorDialog, draft.Groups, draft.UrlPrefix);

    private static RM.RenderField Field(string key) => PreviewContent.Field(Snapshot(key));

    private static DisplayEditor Starter(string field, string key)
    {
        var starter = StarterDisplays.All.Single(s => s.Field == field && s.Key == key);
        return DisplayEditor.From(key, starter.Title, starter.Trees);
    }

    /// <summary>What the API's check says of the draft the editor would save (the server's DisplayRules).</summary>
    private static Core.DisplayAggregate.DisplayCheck Check(string field, DisplayEditor editor, bool publishing = false)
    {
        var json = JsonSerializer.Serialize(editor.ToDraft(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var draft = JsonSerializer.Deserialize<global::soft.square.net.DynamicFields.Contracts.DisplayDraft>(json, Core.DisplayAggregate.DisplayJson.Options)!;
        var version = CoreSnapshot(field, Core.FieldAggregate.StarterFields.Find(field)!.Draft);
        return Core.DisplayAggregate.DisplayRules.Check(field, editor.Key, draft, [version], publishing);
    }

    // ───────────── trees and devices ─────────────

    [Fact]
    public void A_copied_starter_display_saves_without_errors()
    {
        foreach (var starter in StarterDisplays.All.Where(s => s.Field is "block.image" or "post.news" or "block.body"))
        {
            var editor = DisplayEditor.From(starter.Key, starter.Title, starter.Trees);
            var check = Check(starter.Field, editor);
            check.Errors.ShouldBeEmpty($"{starter.Field}/{starter.Key}: {string.Join("; ", check.Errors)}");
        }
    }

    [Fact]
    public void Every_node_gets_an_id_and_keeps_it()
    {
        var editor = Starter("block.image", "default");
        var tree = editor.Tree(RM.Device.Default)!;
        DisplayEditor.Walk(tree).ShouldAllBe(n => !string.IsNullOrEmpty(n.Id));
        DisplayEditor.Walk(tree).Select(n => n.Id).ShouldBeUnique();
        var caption = editor.Find(RM.Device.Default, "caption").ShouldNotBeNull();
        caption.Property.ShouldBe("caption");
    }

    [Fact]
    public void Add_goes_inside_a_layout_node_and_after_any_other()
    {
        var editor = Starter("block.image", "default");
        var root = editor.Tree(RM.Device.Default)!;
        var inside = editor.Add(RM.Device.Default, root, "divider");
        root.Children!.Last().ShouldBeSameAs(inside);

        var caption = editor.Find(RM.Device.Default, "caption")!;
        var after = editor.Add(RM.Device.Default, caption, "value", "credit", "text");
        var list = root.Children!.ToList();
        list.IndexOf(after).ShouldBe(list.IndexOf(caption) + 1);
        after.Property.ShouldBe("credit");
        after.Id.ShouldNotBe(caption.Id);
    }

    [Fact]
    public void Remove_and_move_change_the_parent_s_list()
    {
        var editor = Starter("block.image", "default");
        var root = editor.Tree(RM.Device.Default)!;
        var image = editor.Find(RM.Device.Default, "image")!;
        editor.Move(RM.Device.Default, image, 1).ShouldBeTrue();
        root.Children![1].ShouldBeSameAs(image);
        editor.Move(RM.Device.Default, image, 5).ShouldBeFalse();
        editor.Remove(RM.Device.Default, image).ShouldBeTrue();
        root.Children!.ShouldNotContain(image);
        editor.Remove(RM.Device.Default, root).ShouldBeFalse(); // the root stays
    }

    [Fact]
    public void Drag_to_nest_moves_into_a_layout_node_but_never_into_itself()
    {
        var editor = Starter("block.image", "default");
        var root = editor.Tree(RM.Device.Default)!;
        var row = editor.Add(RM.Device.Default, root, "row");
        var caption = editor.Find(RM.Device.Default, "caption")!;
        var credit = editor.Find(RM.Device.Default, "credit")!;

        editor.MoveTo(RM.Device.Default, caption, row, 0).ShouldBeTrue();
        editor.MoveTo(RM.Device.Default, credit, row, 99).ShouldBeTrue();
        row.Children!.Select(n => n.Id).ShouldBe(["caption", "credit"]);
        root.Children!.ShouldNotContain(caption);

        editor.MoveTo(RM.Device.Default, row, row, 0).ShouldBeFalse();
        var inner = editor.Add(RM.Device.Default, row, "stack");
        editor.MoveTo(RM.Device.Default, row, inner, 0).ShouldBeFalse(); // not into its own child
        editor.MoveTo(RM.Device.Default, row, caption, 0).ShouldBeFalse(); // a value holds no nodes
    }

    [Fact]
    public void Moving_later_within_the_same_parent_lands_where_dropped()
    {
        var editor = Starter("block.image", "default");
        var root = editor.Tree(RM.Device.Default)!;
        var image = editor.Find(RM.Device.Default, "image")!;
        // Dropped after "credit" (index 3 in the list that still holds it).
        editor.MoveTo(RM.Device.Default, image, root, 3).ShouldBeTrue();
        root.Children!.Select(n => n.Id).ShouldBe(["caption", "credit", "image"]);
    }

    [Fact]
    public void A_device_without_a_tree_uses_the_nearest_one()
    {
        var editor = Starter("block.image", "default");
        editor.SourceOf(RM.Device.Amp).ShouldBe(RM.Device.Default);
        editor.SourceOf(RM.Device.Tablet).ShouldBe(RM.Device.Default);

        var mobile = editor.CopyDefaultInto(RM.Device.Mobile);
        editor.SourceOf(RM.Device.Amp).ShouldBe(RM.Device.Mobile);
        mobile.ShouldNotBeSameAs(editor.Tree(RM.Device.Default));
        DisplayEditor.Walk(mobile).Select(n => n.Id).ShouldBe(DisplayEditor.Walk(editor.Tree(RM.Device.Default)!).Select(n => n.Id));

        editor.CopyDefaultInto(RM.Device.Desktop);
        editor.SourceOf(RM.Device.Tablet).ShouldBe(RM.Device.Desktop);

        editor.RemoveTree(RM.Device.Mobile).ShouldBeTrue();
        editor.SourceOf(RM.Device.Amp).ShouldBe(RM.Device.Default);
        editor.RemoveTree(RM.Device.Default).ShouldBeFalse();

        var draft = editor.ToDraft();
        draft.Trees.Mobile.ShouldBeNull();
        draft.Trees.Desktop.ShouldNotBeNull();
    }

    [Fact]
    public void Changing_a_device_tree_leaves_default_alone()
    {
        var editor = Starter("block.image", "default");
        var mobile = editor.CopyDefaultInto(RM.Device.Mobile);
        editor.Remove(RM.Device.Mobile, editor.Find(RM.Device.Mobile, "credit")!);
        editor.Find(RM.Device.Default, "credit").ShouldNotBeNull();
        DisplayEditor.Count(mobile).ShouldBe(DisplayEditor.Count(editor.Tree(RM.Device.Default)!) - 1);
    }

    [Fact]
    public void Signature_tells_a_change()
    {
        var editor = Starter("block.image", "default");
        var before = editor.Signature();
        editor.Title["en"] = "Figure";
        editor.Signature().ShouldNotBe(before);
    }

    // ───────────── the API's issues on the nodes ─────────────

    [Fact]
    public void An_issue_path_finds_its_node()
    {
        var editor = Starter("block.image", "default");
        var caption = editor.Find(RM.Device.Default, "caption")!;
        var path = editor.PathOf(RM.Device.Default, caption);
        path.ShouldBe("/trees/default/children/1");
        editor.NodeOf(RM.Device.Default, path + "/as").ShouldBeSameAs(caption);
        editor.NodeOf(RM.Device.Default, "/trees/default/tokens/x").ShouldBeSameAs(editor.Tree(RM.Device.Default));
        editor.NodeOf(RM.Device.Mobile, path!).ShouldBeNull();
        DisplayEditor.DeviceOf("/trees/amp/children/0").ShouldBe(RM.Device.Amp);
        DisplayEditor.DeviceOf("/title").ShouldBeNull();
    }

    [Fact]
    public void The_api_s_errors_land_on_the_nodes_they_name()
    {
        var editor = Starter("block.image", "default");
        var caption = editor.Find(RM.Device.Default, "caption")!;
        caption.As = "image"; // a Text value can't be an image
        DisplayEditor.SetToken(caption, "size", "huge"); // not a size

        var check = Check("block.image", editor);
        check.HasErrors.ShouldBeTrue();
        // The API answers with "path: message" joined by "; " (ResultExtensions.ToProblem).
        var detail = string.Join("; ", check.Errors.Select(e => e.ToString()));
        var issues = DisplayEditor.ParseIssues(detail);
        issues.Count.ShouldBe(check.Errors.Count());
        issues.ShouldAllBe(i => editor.NodeOf(RM.Device.Default, i.Path) == caption);
        issues.ShouldContain(i => i.Path.EndsWith("/as"));
        issues.ShouldContain(i => i.Path.EndsWith("/tokens/size"));
    }

    [Fact]
    public void A_refusal_without_paths_stays_one_message()
    {
        var issues = DisplayEditor.ParseIssues("Display 'card' of 'block.image' is at version 3, not 2; reload it and try again.");
        issues.Count.ShouldBe(1);
        issues[0].Path.ShouldBe("");
    }

    // ───────────── node values ─────────────

    [Fact]
    public void Tokens_options_and_kind_changes_edit_the_node()
    {
        var node = new DisplayNode { Kind = "value", Property = "caption", As = "text" };
        DisplayEditor.SetToken(node, "tone", "muted");
        DisplayEditor.Token(node, "tone").ShouldBe("muted");
        DisplayEditor.SetToken(node, "tone", "");
        node.Tokens.ShouldBeNull();

        DisplayEditor.SetOption(node, "lines", "2");
        node.Options!.Value.GetProperty("lines").GetInt32().ShouldBe(2);
        DisplayEditor.Option(node, "lines").ShouldBe("2");

        node.Tokens = JsonDocument.Parse("""{ "size": { "base": "sm", "md": "lg" } }""").RootElement.Clone();
        DisplayEditor.IsResponsive(node, "size").ShouldBeTrue();
        DisplayEditor.Token(node, "size").ShouldBe("sm");

        DisplayEditor.ChangeKind(node, "stack");
        node.Property.ShouldBeNull();
        node.As.ShouldBeNull();
        DisplayEditor.MayNest(node.Kind).ShouldBeTrue();
    }

    [Fact]
    public void Every_as_the_tab_offers_is_one_the_api_accepts()
    {
        foreach (var (kind, shownAs) in Enum.GetValues<RM.PropertyKind>().SelectMany(k => NodeKindCatalog.AsFor(k).Select(a => (k, a))))
            Core.DisplayAggregate.DisplayNodeKinds.AsFor[Enum.Parse<Core.FieldAggregate.PropertyKind>(kind.ToString())]
                .ShouldContain(shownAs, $"{kind} as {shownAs}");
    }

    [Fact]
    public void The_tab_s_style_tokens_are_the_api_s()
    {
        NodeKindCatalog.Tokens.Keys.ShouldBe(Core.FieldAggregate.StyleVocabulary.Values.Keys, ignoreOrder: true);
        foreach (var (token, values) in NodeKindCatalog.Tokens)
            values.ShouldBe(Core.FieldAggregate.StyleVocabulary.Values[token]);
    }

    // ───────────── the preview ─────────────

    [Fact]
    public void Sample_content_fills_every_value()
    {
        var field = Field("post.news");
        var sample = PreviewContent.Sample(field, "ar");
        foreach (var p in field.Properties)
            sample.Content.TryGetProperty(p.Key, out _).ShouldBeTrue(p.Key);
    }

    [Fact]
    public void A_post_s_content_of_the_field_is_found()
    {
        var post = JsonDocument.Parse("""
            { "id": 7, "document": { "schemaId": "post.news", "schemaVersion": 2, "content": { "headline": "Root" }, "style": {},
              "children": [ { "nodeId": "n1", "schemaId": "block.image", "schemaVersion": 1, "content": { "caption": "A boat" }, "style": {}, "children": [] } ] } }
            """).RootElement;
        var image = PreviewContent.FromPost(post, "block.image").ShouldNotBeNull();
        image.FieldVersion.ShouldBe(1);
        image.Content.GetProperty("caption").GetString().ShouldBe("A boat");
        PreviewContent.FromPost(post, "post.news")!.Children!.Count.ShouldBe(1);
        PreviewContent.FromPost(post, "block.quote").ShouldBeNull();
    }

    [Fact]
    public void Starters_offered_for_a_field_fit_it()
    {
        var field = Field("block.image");
        StarterDisplays.All.Where(s => s.Field == "block.image").ShouldAllBe(s => DisplaysTab.Fits(s.Trees.Default, field));
        StarterDisplays.All.Where(s => s.Field == "block.quote").ShouldAllBe(s => !DisplaysTab.Fits(s.Trees.Default, field));
    }

    [Fact]
    public async Task The_preview_renders_the_draft_being_edited()
    {
        var field = Field("block.image");
        var editor = Starter("block.image", "default");
        var caption = editor.Find(RM.Device.Default, "caption")!;
        caption.As = "badge";

        var html = await RenderAsync(field, editor, RM.Device.Default, "en");
        html.ShouldContain("Sample caption");
        html.ShouldContain("<img");

        // A mobile tree of its own, without the image: the Mobile preview follows it, Default doesn't change.
        editor.CopyDefaultInto(RM.Device.Mobile);
        editor.Remove(RM.Device.Mobile, editor.Find(RM.Device.Mobile, "image")!);
        (await RenderAsync(field, editor, RM.Device.Mobile, "ar")).ShouldNotContain("<img");
        (await RenderAsync(field, editor, RM.Device.Default, "ar")).ShouldContain("<img");
    }

    private static async Task<string> RenderAsync(RM.RenderField field, DisplayEditor editor, RM.Device device, string language)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<FieldDisplay>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(FieldDisplay.Content)] = PreviewContent.Sample(field, language),
                [nameof(FieldDisplay.Display)] = editor.Key,
                [nameof(FieldDisplay.Device)] = device,
                [nameof(FieldDisplay.Culture)] = language,
                [nameof(FieldDisplay.Catalog)] = PreviewContent.Catalog(field, editor),
                [nameof(FieldDisplay.Sources)] = PreviewContent.SampleSources(language),
                [nameof(FieldDisplay.Preview)] = true,
            }));
            return output.ToHtmlString();
        });
    }

    // ───────────── tabs ─────────────

    private static DisplayEditor Empty() => new("tabs", null, null, new DisplayTrees { Default = new DisplayNode { Kind = "stack" } });

    [Fact]
    public void Tabs_come_with_two_pages_and_a_page_joins_the_tabs_around_it()
    {
        var editor = Empty();
        var tabs = editor.Add(RM.Device.Default, null, "tabs");
        tabs.Children!.Select(p => p.Kind).ShouldBe(["tab", "tab"]);
        tabs.Children!.ShouldAllBe(p => p.Label!.ContainsKey("en") && p.Label.ContainsKey("ar"));

        var words = editor.Add(RM.Device.Default, tabs, "text"); // on the tabs: into the first page
        DisplayEditor.ParentOf(tabs, words).ShouldBe(tabs.Children!.First());
        var page = editor.Add(RM.Device.Default, words, "tab"); // from deep inside: after the page it is in
        page.Kind.ShouldBe("tab");
        tabs.Children!.ToList().IndexOf(page).ShouldBe(1);

        var other = editor.Add(RM.Device.Default, null, "tab"); // no tabs around: new ones
        other.Kind.ShouldBe("tabs");
        other.Children!.Count.ShouldBe(2);
        foreach (var each in other.Children!) editor.Add(RM.Device.Default, each, "divider");
        foreach (var each in tabs.Children!.Where(p => p.Children is null)) editor.Add(RM.Device.Default, each, "divider");
        editor.Title["en"] = "Tabs";
        Check("post.news", editor).Errors.ShouldBeEmpty();
    }

    [Fact]
    public void A_page_moves_between_tabs_but_never_out_of_them()
    {
        var editor = Empty();
        var root = editor.Tree(RM.Device.Default)!;
        var one = editor.Add(RM.Device.Default, null, "tabs");
        var two = editor.Add(RM.Device.Default, null, "tabs");
        var line = editor.Add(RM.Device.Default, null, "divider");
        var page = one.Children!.First();

        editor.MoveTo(RM.Device.Default, page, root, 0).ShouldBeFalse();
        one.Children!.ShouldContain(page);
        editor.MoveTo(RM.Device.Default, page, two.Children!.First(), 0).ShouldBeTrue(); // onto a page: after it
        two.Children!.ToList().IndexOf(page).ShouldBe(1);
        editor.MoveTo(RM.Device.Default, line, two, 0).ShouldBeTrue(); // tabs hold only pages: into the first
        two.Children!.First().Children!.ShouldBe([line]);
        editor.MoveTo(RM.Device.Default, two, page, 0).ShouldBeFalse(); // not into itself
    }

    [Fact]
    public void Changing_to_tabs_and_back_keeps_what_was_held()
    {
        var editor = Empty();
        var row = editor.Add(RM.Device.Default, null, "row");
        var words = editor.Add(RM.Device.Default, row, "text");
        editor.Add(RM.Device.Default, row, "divider");

        DisplayEditor.ChangeKind(row, "tabs");
        row.Children!.Select(p => p.Kind).ShouldBe(["tab", "tab"]);
        row.Children!.First().Children!.ShouldBe([words]);

        DisplayEditor.ChangeKind(row, "stack");
        row.Children!.ShouldAllBe(p => p.Kind == "stack" && p.Label == null);
        DisplayEditor.Walk(row).ShouldContain(words);
    }
}
