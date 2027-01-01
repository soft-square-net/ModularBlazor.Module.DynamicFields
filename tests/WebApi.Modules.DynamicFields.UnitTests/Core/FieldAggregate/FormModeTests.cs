extern alias JsonSchemaNet;

using System.Text.Json;
using System.Text.Json.Nodes;
using JsonSchemaNet::Json.Schema;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>
/// DynamicFields v2 P3: each value's widget and picker, and the field's form modes (named editor layouts): their rules,
/// how publishing keeps them, how the compiled schema carries them (the ui vocabulary), and how an editor picks its mode.
/// </summary>
public class FormModeTests
{
    private const string Key = "post.news";

    private static FieldDraft Post(IReadOnlyList<FormMode>? modes = null, string? defaultMode = null, IReadOnlyList<PropertyGroup>? groups = null,
        params FieldProperty[] extra) =>
        NewsPost() with
        {
            Properties = [.. NewsPost().Properties, .. extra],
            FormModes = modes,
            DefaultFormMode = defaultMode,
            Groups = groups
        };

    private static FieldDraft Checked(FieldDraft draft) => FieldRules.Check(Key, draft);

    private static FormMode Quick(params FormModeValue[] values) =>
        new("quick", "Quick edit", values.Length > 0 ? values : [new FormModeValue("headline"), new FormModeValue("section", FormModes.Radios)]);

    // ---- widgets and pickers ------------------------------------------------------------------------------------

    [Theory]
    [InlineData(PropertyKind.Text, false, "input,textarea")]
    [InlineData(PropertyKind.Text, true, "")]
    [InlineData(PropertyKind.Integer, false, "input,slider")]
    [InlineData(PropertyKind.Boolean, false, "checkbox,switch,radios")]
    [InlineData(PropertyKind.Choice, false, "select,radios,buttons")]
    [InlineData(PropertyKind.Choice, true, "checkboxes,buttons")]
    [InlineData(PropertyKind.Asset, true, "picker,id")]
    [InlineData(PropertyKind.Lookup, false, "")]
    [InlineData(PropertyKind.User, false, "")]
    [InlineData(PropertyKind.RichText, false, "")]
    public void EachKindHasItsWidgetsTheDefaultFirst(PropertyKind kind, bool multiple, string widgets) =>
        string.Join(",", FormModes.WidgetsFor(kind, multiple)).ShouldBe(widgets);

    [Fact]
    public void AValueKeepsAWidgetItsKindHas()
    {
        var draft = Checked(Post(extra: new FieldProperty("note", "Note", PropertyKind.Text, Widget: " textarea ")));
        draft.Properties.Single(p => p.Key == "note").Widget.ShouldBe("textarea");
    }

    [Theory]
    [InlineData(PropertyKind.Text, "slider")]
    [InlineData(PropertyKind.Lookup, "select")]
    [InlineData(PropertyKind.Boolean, "textarea")]
    public void AWidgetItsKindDoesNotHaveIsRefused(PropertyKind kind, string widget)
    {
        var property = kind == PropertyKind.Lookup
            ? new FieldProperty("list", "List", kind, Lookup: new LookupBinding("geo.cities"), Widget: widget)
            : new FieldProperty("odd", "Odd", kind, Widget: widget);
        Should.Throw<DomainException>(() => Checked(Post(extra: property)));
    }

    [Fact]
    public void ASliderNeedsAMinimumAndAMaximum()
    {
        Should.Throw<DomainException>(() => Checked(Post(extra: new FieldProperty("rating", "Rating", PropertyKind.Integer, Minimum: 1, Widget: FormModes.Slider))))
            .Message.ShouldContain("minimum and maximum");
        Checked(Post(extra: new FieldProperty("rating", "Rating", PropertyKind.Integer, Minimum: 1, Maximum: 5, Widget: FormModes.Slider)))
            .Properties.Single(p => p.Key == "rating").Widget.ShouldBe(FormModes.Slider);
    }

    [Fact]
    public void APickerIsADialogIdOnAPickedKindOnly()
    {
        Checked(Post(extra: new FieldProperty("image", "Image", PropertyKind.Asset, Picker: " Module.Media/pick-asset ")))
            .Properties.Single(p => p.Key == "image").Picker.ShouldBe("Module.Media/pick-asset");
        Should.Throw<DomainException>(() => Checked(Post(extra: new FieldProperty("note", "Note", PropertyKind.Text, Picker: "Module.Media/pick-asset"))));
        Should.Throw<DomainException>(() => Checked(Post(extra: new FieldProperty("image", "Image", PropertyKind.Asset, Picker: "not a dialog"))));
    }

    // ---- form modes ---------------------------------------------------------------------------------------------

    [Fact]
    public void AFormModeIsTrimmedAndKept()
    {
        var draft = Checked(Post([new FormMode(" quick ", " Quick edit ", [new FormModeValue(" headline "), new FormModeValue("section", "radios")],
            Style: false, Description: " The headline only ")], defaultMode: "quick"));

        var mode = draft.FormModes.ShouldHaveSingleItem();
        mode.Key.ShouldBe("quick");
        mode.Label.ShouldBe("Quick edit");
        mode.Description.ShouldBe("The headline only");
        mode.Values.Select(v => v.Key).ShouldBe(["headline", "section"]);
        mode.Values[1].Widget.ShouldBe("radios");
        mode.Style.ShouldBeFalse();
        draft.DefaultFormMode.ShouldBe("quick");
    }

    [Fact]
    public void NoModesMeansTheWholeFormOnly()
    {
        var draft = Checked(Post([], defaultMode: " full "));
        draft.FormModes.ShouldBeNull();
        draft.DefaultFormMode.ShouldBeNull(); // "full" is the whole form: no need to say it
    }

    [Theory]
    [InlineData("full")]
    [InlineData("Quick")]
    [InlineData("quick edit")]
    [InlineData("")]
    [InlineData("-quick")]
    public void AModeKeyIsLowercaseWordsAndNeverFull(string key) =>
        Should.Throw<DomainException>(() => Checked(Post([new FormMode(key, "Mode", [new FormModeValue("headline")])])));

    [Fact]
    public void AModeShowsValuesTheFieldHasEachOnce()
    {
        Should.Throw<DomainException>(() => Checked(Post([Quick(new FormModeValue("nope"))]))).Message.ShouldContain("no value 'nope'");
        Should.Throw<DomainException>(() => Checked(Post([Quick(new FormModeValue("headline"), new FormModeValue("headline"))])));
        Should.Throw<DomainException>(() => Checked(Post([new FormMode("empty", "Empty", [])]))).Message.ShouldContain("no value");
    }

    [Fact]
    public void AModeWidgetMustFitTheValue() =>
        Should.Throw<DomainException>(() => Checked(Post([Quick(new FormModeValue("section", FormModes.Textarea))])))
            .Message.ShouldContain("form mode 'quick'");

    [Fact]
    public void ModesHaveUniqueKeysAndALimit()
    {
        Should.Throw<DomainException>(() => Checked(Post([Quick(), Quick()])));
        var many = Enumerable.Range(1, FormModes.MaxFormModes + 1).Select(i => new FormMode($"m{i}", $"Mode {i}", [new FormModeValue("headline")])).ToList();
        Should.Throw<DomainException>(() => Checked(Post(many)));
    }

    [Fact]
    public void TheDefaultModeIsOneOfTheModes() =>
        Should.Throw<DomainException>(() => Checked(Post([Quick()], defaultMode: "seo"))).Message.ShouldContain("'seo'");

    [Fact]
    public void AModesGroupsExistAndHoldItsValues()
    {
        PropertyGroup[] groups = [new("main", "Story"), new("seo", "Search")];
        var summaryInSeo = NewsPost().Properties.Select(p => p.Key == "summary" ? p with { Group = "seo" } : p).ToList();
        FieldDraft Grouped(FormMode mode) => NewsPost() with { Properties = summaryInSeo, Groups = groups, FormModes = [mode] };

        Checked(Grouped(new FormMode("seo-only", "SEO", [new FormModeValue("summary")], Groups: ["seo"])))
            .FormModes!.Single().Groups.ShouldBe(["seo"]);
        Should.Throw<DomainException>(() => Checked(Grouped(new FormMode("seo-only", "SEO", [new FormModeValue("headline")], Groups: ["seo"]))))
            .Message.ShouldContain("not its group 'main'");
        Should.Throw<DomainException>(() => Checked(Grouped(new FormMode("x", "X", [new FormModeValue("summary")], Groups: ["nope"]))));
        Should.Throw<DomainException>(() => Checked(Post([new FormMode("x", "X", [new FormModeValue("headline")], Groups: ["main"])])))
            .Message.ShouldContain("no value groups");
    }

    [Fact]
    public void PublishingKeepsTheModes()
    {
        var snapshot = Publish(Key, Post([Quick()], defaultMode: "quick"), new Dictionary<string, int> { ["block.paragraph"] = 1, ["block.image"] = 1 });

        snapshot.FormModes.ShouldHaveSingleItem().Key.ShouldBe("quick");
        snapshot.DefaultFormMode.ShouldBe("quick");
    }

    [Theory]
    [InlineData(null, null, "full")]
    [InlineData(null, "quick", "quick")]
    [InlineData("full", "quick", "full")]
    [InlineData("gone", "quick", "quick")]
    [InlineData("quick", null, "quick")]
    [InlineData("gone", "gone-too", "full")]
    public void AnEditorOpensWithTheUsersChoiceElseTheDefaultElseTheWholeForm(string? asked, string? defaultMode, string expected) =>
        FormModes.Resolve([Quick()], defaultMode, asked).ShouldBe(expected);

    [Fact]
    public void TheWidgetAValueShowsWith()
    {
        var section = NewsPost().Properties.Single(p => p.Key == "section");
        FormModes.WidgetOf(section).ShouldBe(FormModes.Select);
        FormModes.WidgetOf(section with { Widget = FormModes.Buttons }).ShouldBe(FormModes.Buttons);
        FormModes.WidgetOf(section with { Widget = FormModes.Buttons }, FormModes.Radios).ShouldBe(FormModes.Radios);
        FormModes.WidgetOf(section, FormModes.Textarea).ShouldBe(FormModes.Select); // a widget that does not fit is ignored
        FormModes.WidgetOf(new FieldProperty("who", "Who", PropertyKind.User)).ShouldBeNull();
    }

    // ---- the compiled schema --------------------------------------------------------------------------------------

    [Fact]
    public void TheSchemaCarriesWidgetsPickersAndModes()
    {
        var snapshot = Publish(Key, Post([Quick()], defaultMode: "quick",
            extra: new FieldProperty("image", "Image", PropertyKind.Asset, Picker: "Module.Media/pick-asset", Widget: FormModes.Id)),
            new Dictionary<string, int> { ["block.paragraph"] = 1, ["block.image"] = 1 });

        var schema = FieldSchemaCompiler.Compile(snapshot);

        schema["defaultFormMode"]!.GetValue<string>().ShouldBe("quick");
        var mode = schema["formModes"]!.AsArray().Single()!;
        mode["key"]!.GetValue<string>().ShouldBe("quick");
        mode["title"]!.GetValue<string>().ShouldBe("Quick edit");
        mode["values"]![1]!["widget"]!.GetValue<string>().ShouldBe("radios");
        mode["style"]!.GetValue<bool>().ShouldBeTrue();
        var image = schema["properties"]!["content"]!["properties"]!["image"]!;
        image["widget"]!.GetValue<string>().ShouldBe("id");
        image["picker"]!.GetValue<string>().ShouldBe("Module.Media/pick-asset");

        // Valid in the dialect: the ui vocabulary declares the new keywords.
        var options = new BuildOptions { SchemaRegistry = new SchemaRegistry() };
        foreach (var name in FieldDialect.Names.Reverse())
            JsonSchema.FromText(FieldDialect.Read(name)!, options, new Uri(FieldDialect.IdOf(name)));
        var meta = (JsonSchema)options.SchemaRegistry.Get(new Uri(FieldDialect.Uri))!;
        meta.Evaluate(JsonSerializer.SerializeToElement(schema)).IsValid.ShouldBeTrue();

        var broken = schema.DeepClone().AsObject();
        broken["formModes"]![0]!["key"] = "Not A Key";
        meta.Evaluate(JsonSerializer.SerializeToElement(broken)).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void TheUiVocabularyDeclaresTheKeywords()
    {
        var ui = JsonNode.Parse(FieldDialect.Read("ui")!)!["properties"]!.AsObject();
        foreach (var keyword in new[] { "widget", "picker", "formModes", "defaultFormMode" }) ui[keyword].ShouldNotBeNull(keyword);
    }
}
