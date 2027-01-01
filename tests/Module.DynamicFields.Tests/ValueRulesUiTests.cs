using System.Globalization;
using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using Engine = soft.square.net.DynamicFields.Rendering.Logic;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The values' rules in the browser: the editor form hides, locks and calculates values as the author types and says when
/// a value doesn't fit another one; the checks before saving follow the same rules; and the field builder's Rules step
/// writes them without JSON and gets them back from a saved draft.
/// </summary>
public sealed class ValueRulesUiTests : BunitContext
{
    public ValueRulesUiTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        Services.AddSingleton(Substitute.For<IHttpClientFactory>());
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static soft.square.net.WebApi.Modules.DynamicFields.Client.ValueRules Rules(Engine.ValueRules rules) => ValueRulesOf.Write(rules)!;

    private static Engine.ValueCondition When(string key, Engine.TestOperator op, params string[] to) =>
        new([new Engine.ValueTest(key, op, to)]);

    private static FieldSnapshot Event() => new()
    {
        Key = "block.event",
        Version = 1,
        Title = "Event",
        SchemaType = "CreativeWork",
        Properties =
        [
            new FieldProperty { Key = "format", Label = "Format", Kind = PropertyKind.Choice, Options = ["online", "in person"] },
            new FieldProperty
            {
                Key = "venue", Label = "Venue", Kind = PropertyKind.Text,
                Rules = Rules(new(VisibleWhen: When("format", Engine.TestOperator.Is, "in person"),
                    RequiredWhen: When("format", Engine.TestOperator.Is, "in person")))
            },
            new FieldProperty
            {
                Key = "link", Label = "Link", Kind = PropertyKind.Url,
                Rules = Rules(new(EnabledWhen: When("format", Engine.TestOperator.Is, "online")))
            },
            new FieldProperty { Key = "price", Label = "Price", Kind = PropertyKind.Decimal },
            new FieldProperty { Key = "seats", Label = "Seats", Kind = PropertyKind.Integer },
            new FieldProperty { Key = "total", Label = "Total", Kind = PropertyKind.Decimal, Rules = Rules(new(Formula: "price * seats")) },
            new FieldProperty { Key = "starts", Label = "Starts", Kind = PropertyKind.Date },
            new FieldProperty
            {
                Key = "ends", Label = "Ends", Kind = PropertyKind.Date,
                Rules = Rules(new(Compare: [new Engine.ValueComparison(Engine.ComparisonOperator.GreaterThan, "starts")]))
            },
            new FieldProperty
            {
                Key = "code", Label = "Code", Kind = PropertyKind.Text,
                Rules = Rules(new(Pattern: "[0-9]+", Messages: new Dictionary<string, IReadOnlyDictionary<string, string>>
                {
                    ["pattern"] = new Dictionary<string, string> { ["en"] = "{label} is digits only.", ["ar"] = "«{label}» أرقام فقط." }
                }))
            }
        ],
        Style = [],
        Children = []
    };

    private static ContentEditorState State(object content) => new(Event(), JsonSerializer.SerializeToElement(content), null);

    private static string[] Messages(ContentEditorState state) =>
        [.. state.Checks().Select(c => $"{c.Path}: {string.Format(CultureInfo.InvariantCulture, c.Text, c.Args)}")];

    private IRenderedComponent<ContentEditorForm> Form(ContentEditorState state) =>
        Render<ContentEditorForm>(p => p.Add(x => x.State, state));

    private static bool Shows(IRenderedComponent<ContentEditorForm> cut, string key) =>
        cut.FindAll("[id]").Any(e => e.Id!.EndsWith($"-{key}-row", StringComparison.Ordinal));

    // ───────────── The editor form ─────────────

    [Fact]
    public void AValueShowsOnlyWhileItsConditionHolds()
    {
        var state = State(new { format = "online" });
        var cut = Form(state);
        Shows(cut, "venue").ShouldBeFalse();

        state.Values.Single(v => v.Property.Key == "format").Text = "in person";
        cut.Render();
        Shows(cut, "venue").ShouldBeTrue();

        state.Values.Single(v => v.Property.Key == "format").Text = "online";
        cut.Render();
        Shows(cut, "venue").ShouldBeFalse();
    }

    [Fact]
    public void AValueIsLockedUntilItsConditionHoldsAndSaysWhenItOpens()
    {
        var state = State(new { format = "in person" });
        var cut = Form(state);
        cut.FindAll(".df-value-set[disabled]").ShouldHaveSingleItem().InnerHtml.ShouldContain("-link");
        cut.Find(".df-value-note").TextContent.ShouldContain("You can change this when Format is online.");

        state.Values.Single(v => v.Property.Key == "format").Text = "online";
        cut.Render();
        cut.FindAll(".df-value-set[disabled]").ShouldBeEmpty();
        cut.FindAll(".df-value-note").ShouldBeEmpty();
    }

    [Fact]
    public void ACalculatedValueFollowsTheValuesItReadsAndIsNotAnInput()
    {
        var cut = Form(State(new { }));
        var total = cut.FindAll("output").ShouldHaveSingleItem();
        total.Id!.ShouldEndWith("-total");
        total.TextContent.ShouldBe("—");
        cut.FindAll("input").ShouldNotContain(i => i.Id!.EndsWith("-total", StringComparison.Ordinal));

        cut.FindAll("input").Single(i => i.Id!.EndsWith("-price", StringComparison.Ordinal)).Input("12.5");
        cut.FindAll("input").Single(i => i.Id!.EndsWith("-seats", StringComparison.Ordinal)).Input("3");

        cut.Find("output").TextContent.ShouldBe("37.5");
        cut.Markup.ShouldContain("Calculated from the other values.");
    }

    [Fact]
    public void AValueThatDoesNotFitTheOtherSaysSoBeforeSaving()
    {
        var state = State(new { starts = "2026-12-20", ends = "2026-12-10" });
        var cut = Form(state);
        cut.Find(".df-rule-problem").TextContent.ShouldContain("Ends must be after Starts.");

        state.Values.Single(v => v.Property.Key == "ends").Text = "2026-12-24";
        cut.Render();
        cut.FindAll(".df-rule-problem").ShouldBeEmpty();
    }

    [Fact]
    public void AHalfTypedTextIsNotJudgedByItsPatternWhileTyping()
    {
        var cut = Form(State(new { code = "12a" }));
        cut.FindAll(".df-rule-problem").ShouldBeEmpty();
    }

    // ───────────── What is saved, and the checks before saving ─────────────

    [Fact]
    public void SavingKeepsHiddenValuesAndPutsCalculatedOnesIn()
    {
        var content = State(new { format = "online", venue = "City hall", price = 10, seats = 4, total = 1 }).Content();

        content["venue"]!.ToString().ShouldBe("City hall");
        decimal.Parse(content["total"]!.ToJsonString(), CultureInfo.InvariantCulture).ShouldBe(40);
        content["format"]!.ToString().ShouldBe("online");
    }

    [Fact]
    public void AHiddenValueTheContentDidNotHaveIsNotMadeUp()
    {
        var state = State(new { format = "in person" });
        state.Values.Single(v => v.Property.Key == "venue").Text = "City hall";
        state.Content()["venue"]!.ToString().ShouldBe("City hall");

        state.Values.Single(v => v.Property.Key == "format").Text = "online";
        state.Content().ContainsKey("venue").ShouldBeFalse();
    }

    [Fact]
    public void WhatWasTypedIntoAHiddenValueIsStillThereWhenItShowsAgain()
    {
        var state = State(new { format = "in person", venue = "City hall" });
        var format = state.Values.Single(v => v.Property.Key == "format");
        state.Values.Single(v => v.Property.Key == "venue").Text = "Town hall";
        format.Text = "online";

        // Saved as the content had it; the form holds what was typed.
        state.Content()["venue"]!.ToString().ShouldBe("City hall");
        format.Text = "in person";
        state.Content()["venue"]!.ToString().ShouldBe("Town hall");
    }

    [Fact]
    public void WhatTheContentHeldOutlivesTheElementItWasReadFrom()
    {
        ContentEditorState state;
        using (var document = JsonDocument.Parse("""{ "format": "online", "venue": "City hall", "tags": null }"""))
            state = new ContentEditorState(Event(), document.RootElement, null);

        state.Content()["venue"]!.ToString().ShouldBe("City hall");
    }

    private static FieldSnapshot FreeEvent() => new()
    {
        Key = "post.event",
        Version = 1,
        Title = "Event",
        SchemaType = "Event",
        Properties =
        [
            new FieldProperty { Key = "free", Label = "Free", Kind = PropertyKind.Boolean },
            new FieldProperty
            {
                Key = "price", Label = "Price", Kind = PropertyKind.Decimal,
                Rules = Rules(new(VisibleWhen: When("free", Engine.TestOperator.Is, "false")))
            },
            new FieldProperty { Key = "seats", Label = "Seats", Kind = PropertyKind.Integer },
            new FieldProperty
            {
                Key = "total", Label = "Total", Kind = PropertyKind.Decimal,
                Rules = Rules(new(Formula: "price * seats", VisibleWhen: When("free", Engine.TestOperator.Is, "false")))
            }
        ],
        Style = [],
        Children = []
    };

    [Fact]
    public void MakingAnEventFreeKeepsItsPriceAndWorksTheTotalOutAgainWhenItIsPaidAgain()
    {
        var state = new ContentEditorState(FreeEvent(),
            JsonSerializer.SerializeToElement(new { free = false, price = 150, seats = 40, total = 6000 }), null);
        var free = state.Values.Single(v => v.Property.Key == "free");
        decimal.Parse(state.Content()["total"]!.ToJsonString(), CultureInfo.InvariantCulture).ShouldBe(6000);

        free.Flag = true;
        var saved = state.Content();
        saved["free"]!.GetValue<bool>().ShouldBeTrue();
        saved["price"]!.ToJsonString().ShouldBe("150");
        saved["seats"]!.ToJsonString().ShouldBe("40");
        // Calculated from a price nobody is shown: not kept, as it would only go out of date.
        saved.ContainsKey("total").ShouldBeFalse();

        free.Flag = false;
        decimal.Parse(state.Content()["total"]!.ToJsonString(), CultureInfo.InvariantCulture).ShouldBe(6000);
        state.Content()["price"]!.ToJsonString().ShouldBe("150");
    }

    [Fact]
    public void AHiddenValueIsStillNotRequiredOrChecked()
    {
        // A free event with no price held, and one with a price that is not a number: nothing to ask.
        Messages(new ContentEditorState(FreeEvent(), JsonSerializer.SerializeToElement(new { free = true }), null)).ShouldBeEmpty();
        Messages(new ContentEditorState(FreeEvent(), JsonSerializer.SerializeToElement(new { free = true, price = "abc" }), null)).ShouldBeEmpty();
    }

    [Fact]
    public void AValueIsRequiredOnlyWhileItsConditionHolds()
    {
        Messages(State(new { format = "online" })).ShouldBeEmpty();
        Messages(State(new { format = "in person" })).ShouldBe(["/content/venue: Venue is required."]);
        Messages(State(new { format = "in person", venue = "City hall" })).ShouldBeEmpty();
    }

    [Fact]
    public void ALockedValueIsNotChecked()
    {
        Messages(State(new { format = "online", link = "not an address" })).ShouldHaveSingleItem().ShouldStartWith("/content/link:");
        Messages(State(new { link = "not an address" })).ShouldBeEmpty();
    }

    [Fact]
    public void ComparisonsAreChecked() =>
        Messages(State(new { starts = "2026-12-20", ends = "2026-12-20" })).ShouldBe(["/content/ends: Ends must be after Starts."]);

    [Theory]
    [InlineData("en", "Code is digits only.")]
    [InlineData("ar", "«Code» أرقام فقط.")]
    public void AValuesOwnMessageIsSaidInTheReadersLanguage(string language, string expected)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(language);
        try
        {
            Messages(State(new { code = "12a" })).ShouldBe([$"/content/code: {expected}"]);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    // ───────────── The builder ─────────────

    private static FieldBuilderState Draft(params FieldProperty[] properties) => FieldBuilderState.From("block.event", new FieldDraft
    {
        Title = "Event", SchemaType = "CreativeWork", Properties = [.. properties], Style = [], Children = []
    });

    private static FieldBuilderState Blank() => Draft(
        new FieldProperty { Key = "format", Label = "Format", Kind = PropertyKind.Choice, Options = ["online", "in person"] },
        new FieldProperty { Key = "venue", Label = "Venue", Kind = PropertyKind.Text },
        new FieldProperty { Key = "price", Label = "Price", Kind = PropertyKind.Decimal },
        new FieldProperty { Key = "total", Label = "Total", Kind = PropertyKind.Decimal },
        new FieldProperty { Key = "starts", Label = "Starts", Kind = PropertyKind.Date },
        new FieldProperty { Key = "ends", Label = "Ends", Kind = PropertyKind.Date });

    private static Engine.ValueRules? RulesOf(FieldBuilderState state, string key) =>
        ValueRulesOf.Read(state.ToDraft().Properties.Single(p => p.Key == key).Rules);

    private IRenderedComponent<RulesStep> Step(FieldBuilderState state, Action? onTry = null)
    {
        var cut = Render<RulesStep>(p => p.Add(x => x.State, state).Add(x => x.OnTry, () => onTry?.Invoke()));
        return cut;
    }

    private static void Open(IRenderedComponent<RulesStep> cut, string key) =>
        cut.Find($".df-rule-row[data-value={key}] .df-row-toggle").Click();

    [Fact]
    public void EveryValueIsListedAndHasNoRulesToStartWith()
    {
        var state = Blank();
        var cut = Step(state);

        cut.FindAll(".df-rule-row").Count.ShouldBe(6);
        cut.FindAll(".df-rule-chip").ShouldBeEmpty();
        state.ToDraft().Properties.ShouldAllBe(p => p.Rules == null);
    }

    [Fact]
    public void AFormulaIsWrittenInTheStep()
    {
        var state = Blank();
        var cut = Step(state);
        Open(cut, "total");

        cut.Find("fieldset[data-rule=calculated] input[type=checkbox]").Change(true);
        cut.Find("textarea#fb-r-3-formula").Input("price * 2");

        RulesOf(state, "total")!.Formula.ShouldBe("price * 2");
        cut.Find(".df-rule-row[data-value=total] .df-rule-chip").TextContent.ShouldBe("Calculated: price * 2");
        state.RuleProblems().ShouldBeEmpty();
    }

    [Fact]
    public void AFormulaWithAMistakeSaysWhatIsWrong()
    {
        var state = Blank();
        var cut = Step(state);
        Open(cut, "total");

        cut.Find("fieldset[data-rule=calculated] input[type=checkbox]").Change(true);
        cut.Find(".df-rule-row[data-value=total] .df-row-problem").TextContent.ShouldContain("The formula is empty.");

        cut.Find("textarea#fb-r-3-formula").Input("price * nothing");
        cut.Find(".df-rule-row[data-value=total] .df-row-problem").TextContent.ShouldContain("uses 'nothing'");

        var problem = state.ValueProblems().ShouldHaveSingleItem();
        problem.OfRules.ShouldBeTrue();
        problem.Row.Key.ShouldBe("total");
    }

    [Fact]
    public void ACalculatedValueIsNeverRequiredAndOffersNoTypingRules()
    {
        var state = Draft(new FieldProperty { Key = "price", Label = "Price", Kind = PropertyKind.Decimal },
            new FieldProperty { Key = "total", Label = "Total", Kind = PropertyKind.Decimal, Required = true });
        var cut = Step(state);
        Open(cut, "total");

        cut.Find("fieldset[data-rule=calculated] input[type=checkbox]").Change(true);
        cut.Find("textarea#fb-r-1-formula").Input("price");

        state.ToDraft().Properties.Single(p => p.Key == "total").Required.ShouldBe(false);
        cut.FindAll("fieldset[data-rule=required]").ShouldBeEmpty();
        cut.FindAll("fieldset[data-rule=enabled]").ShouldBeEmpty();
        cut.FindAll("fieldset[data-rule=validation]").ShouldBeEmpty();
    }

    [Fact]
    public void ListsAndKindsThatCannotBeCalculatedDoNotOfferIt()
    {
        var cut = Step(Draft(
            new FieldProperty { Key = "file", Label = "File", Kind = PropertyKind.Asset },
            new FieldProperty { Key = "tags", Label = "Tags", Kind = PropertyKind.Text, Multiple = true }));
        Open(cut, "file");
        Open(cut, "tags");

        cut.FindAll("fieldset[data-rule=calculated]").ShouldBeEmpty();
    }

    [Fact]
    public void ShowOnlyWhenIsBuiltFromAValueAQuestionAndAnOption()
    {
        var state = Blank();
        var cut = Step(state);
        Open(cut, "venue");

        cut.Find("fieldset[data-rule=visible] input[value=when]").Change(true);
        cut.Find(".df-rule-row[data-value=venue] .df-row-problem").TextContent.ShouldContain("choose the value each condition looks at");

        cut.Find("fieldset[data-rule=visible] select[data-part=subject]").Change("format");
        cut.Find("fieldset[data-rule=visible] select[data-part=question]").GetAttribute("value").ShouldBe("Is");
        cut.FindAll("fieldset[data-rule=visible] [data-part=operand] label")
            .Single(l => l.TextContent.Contains("in person", StringComparison.Ordinal)).QuerySelector("input")!.Change(true);

        var shows = RulesOf(state, "venue")!.VisibleWhen!;
        shows.Match.ShouldBe(Engine.ConditionMatch.All);
        var test = shows.Tests.ShouldHaveSingleItem();
        test.Key.ShouldBe("format");
        test.Op.ShouldBe(Engine.TestOperator.Is);
        test.To.ShouldBe(["in person"]);
        cut.Find(".df-rule-row[data-value=venue] .df-rule-chip").TextContent.ShouldBe("Shows when Format is in person");
        state.RuleProblems().ShouldBeEmpty();

        cut.Find("fieldset[data-rule=visible] input[value=always]").Change(true);
        RulesOf(state, "venue").ShouldBeNull();
    }

    [Fact]
    public void TwoConditionsAskWhetherAllOrAnyMustHold()
    {
        var state = Blank();
        var cut = Step(state);
        Open(cut, "venue");

        cut.Find("fieldset[data-rule=enabled] input[value=when]").Change(true);
        cut.FindAll("fieldset[data-rule=enabled] .df-condition-match").ShouldBeEmpty();
        cut.Find("fieldset[data-rule=enabled] select[data-part=subject]").Change("price");
        cut.Find("fieldset[data-rule=enabled] select[data-part=question]").Change("GreaterThan");
        cut.Find("fieldset[data-rule=enabled] input[data-part=operand]").Input("100");
        cut.Find("fieldset[data-rule=enabled] .df-condition-add").Click();
        cut.FindAll("fieldset[data-rule=enabled] select[data-part=subject]")[1].Change("starts");
        cut.Find("fieldset[data-rule=enabled] .df-condition-match select").Change("Any");

        var opens = RulesOf(state, "venue")!.EnabledWhen!;
        opens.Match.ShouldBe(Engine.ConditionMatch.Any);
        opens.Tests.Select(t => (t.Key, t.Op)).ShouldBe([("price", Engine.TestOperator.GreaterThan), ("starts", Engine.TestOperator.IsSet)]);
        opens.Tests[0].To.ShouldBe(["100"]);
        opens.Tests[1].To.ShouldBeNull();
    }

    [Fact]
    public void RequiredIsNeverAlwaysOrOnlyWhen()
    {
        var state = Blank();
        var cut = Step(state);
        Open(cut, "venue");

        cut.Find("fieldset[data-rule=required] input[value=always]").Change(true);
        state.ToDraft().Properties.Single(p => p.Key == "venue").Required.ShouldBe(true);

        cut.Find("fieldset[data-rule=required] input[value=when]").Change(true);
        state.ToDraft().Properties.Single(p => p.Key == "venue").Required.ShouldBe(false);
        cut.Find("fieldset[data-rule=required] select[data-part=subject]").Change("price");
        RulesOf(state, "venue")!.RequiredWhen!.Tests.Single().Key.ShouldBe("price");

        cut.Find("fieldset[data-rule=required] input[value=never]").Change(true);
        RulesOf(state, "venue").ShouldBeNull();
    }

    [Fact]
    public void AnEndDateIsComparedWithAStartDate()
    {
        var state = Blank();
        var cut = Step(state);
        Open(cut, "ends");

        cut.Find("fieldset[data-rule=compare] .df-comparison-add").Click();

        var comparison = RulesOf(state, "ends")!.Compare.ShouldHaveSingleItem();
        comparison.Op.ShouldBe(Engine.ComparisonOperator.GreaterThan);
        comparison.Other.ShouldBe("starts");
        cut.Find(".df-rule-row[data-value=ends] .df-rule-chip").TextContent.ShouldBe("must be after Starts");

        cut.Find("select[data-part=comparison]").Change("AtLeast");
        cut.Find("fieldset[data-rule=compare] input[lang=ar]").Input("النهاية بعد البداية");
        comparison = RulesOf(state, "ends")!.Compare.ShouldHaveSingleItem();
        comparison.Op.ShouldBe(Engine.ComparisonOperator.AtLeast);
        comparison.Message!["ar"].ShouldBe("النهاية بعد البداية");

        cut.Find("button[aria-label='Remove this comparison']").Click();
        RulesOf(state, "ends").ShouldBeNull();
    }

    [Fact]
    public void AValueWithNothingToCompareWithSaysWhatToAdd()
    {
        var cut = Step(Draft(new FieldProperty { Key = "starts", Label = "Starts", Kind = PropertyKind.Date }));
        Open(cut, "starts");

        cut.FindAll(".df-comparison-add").ShouldBeEmpty();
        cut.Find("fieldset[data-rule=compare]").TextContent.ShouldContain("To compare it, add another value of the same kind");
    }

    [Fact]
    public void AFormatIsChosenByNameOrWrittenAndHasItsOwnMessages()
    {
        var state = Blank();
        var cut = Step(state);
        Open(cut, "venue");

        cut.Find("select#fb-r-1-format").Change("email");
        RulesOf(state, "venue")!.Pattern.ShouldBe(@"[^@\s]+@[^@\s]+\.[^@\s]+");

        cut.Find("select#fb-r-1-format").Change("own");
        cut.Find("input#fb-r-1-pattern").Input("[A-Z]{2}");
        cut.Find("input#fb-r-1-msg-pattern-en").Input("Two capital letters");
        cut.Find("input#fb-r-1-msg-pattern-ar").Input("حرفان كبيران");

        var rules = RulesOf(state, "venue")!;
        rules.Pattern.ShouldBe("[A-Z]{2}");
        rules.Messages!["pattern"]["en"].ShouldBe("Two capital letters");
        rules.Messages!["pattern"]["ar"].ShouldBe("حرفان كبيران");

        cut.Find("select#fb-r-1-format").Change("");
        RulesOf(state, "venue")!.Pattern.ShouldBeNull();
    }

    [Theory]
    [InlineData("name@example.org", "email", true)]
    [InlineData("name@example", "email", false)]
    [InlineData("+20 100 123 4567", "phone", true)]
    [InlineData("٠١٠٠١٢٣٤٥٦٧", "phone", true)]
    [InlineData("call me", "phone", false)]
    [InlineData("12٣4", "digits", true)]
    [InlineData("12a4", "digits", false)]
    [InlineData("مساء الخير", "arabic", true)]
    [InlineData("مساء good", "arabic", false)]
    [InlineData("Good evening", "latin", true)]
    public void TheFormatsOfferedMatchWhatTheyName(string text, string format, bool matches)
    {
        var state = Blank();
        var cut = Step(state);
        Open(cut, "venue");
        cut.Find("select#fb-r-1-format").Change(format);

        var pattern = RulesOf(state, "venue")!.Pattern!;
        Engine.RuleChecks.PatternFor(pattern).ShouldNotBeNull().IsMatch(text).ShouldBe(matches);
    }

    [Fact]
    public void DaysAndTheNumberOfValuesAreLimited()
    {
        var state = Draft(
            new FieldProperty { Key = "day", Label = "Day", Kind = PropertyKind.Date },
            new FieldProperty { Key = "tags", Label = "Tags", Kind = PropertyKind.Text, Multiple = true });
        var cut = Step(state);
        Open(cut, "day");
        Open(cut, "tags");

        cut.Find("input#fb-r-0-earliest").Change("2026-01-01");
        cut.Find("input#fb-r-0-latest").Change("2026-12-31");
        cut.Find("input#fb-r-1-minitems").Change("2");
        cut.Find("input#fb-r-1-maxitems").Change("5");

        RulesOf(state, "day").ShouldBe(new Engine.ValueRules(Earliest: "2026-01-01", Latest: "2026-12-31"));
        RulesOf(state, "tags").ShouldBe(new Engine.ValueRules(MinItems: 2, MaxItems: 5));
        cut.Find(".df-rule-row[data-value=tags] .df-rule-chip").TextContent.ShouldBe("2 to 5 values");
    }

    [Fact]
    public void TheStepOpensThePreview()
    {
        var opened = 0;
        var cut = Step(Blank(), () => opened++);
        cut.Find(".df-rules-try button").Click();
        opened.ShouldBe(1);
    }

    [Fact]
    public void RulesComeBackFromASavedDraftUnchanged()
    {
        var draft = new FieldDraft { Title = "Event", SchemaType = "CreativeWork", Properties = [.. Event().Properties], Style = [], Children = [] };
        var again = FieldBuilderState.From("block.event", draft).ToDraft();

        foreach (var property in draft.Properties)
            JsonSerializer.Serialize(ValueRulesOf.Read(again.Properties.Single(p => p.Key == property.Key).Rules))
                .ShouldBe(JsonSerializer.Serialize(ValueRulesOf.Read(property.Rules)), property.Key);
    }

    [Fact]
    public void ThePreviewGetsTheRulesAsTheyAreWritten()
    {
        var state = Blank();
        var cut = Step(state);
        Open(cut, "total");
        cut.Find("fieldset[data-rule=calculated] input[type=checkbox]").Change(true);
        cut.Find("textarea#fb-r-3-formula").Input("price * 3");

        var preview = new ContentEditorState(state.ToSnapshot(), JsonSerializer.SerializeToElement(new { price = 5 }), null);
        decimal.Parse(preview.Content()["total"]!.ToJsonString(), CultureInfo.InvariantCulture).ShouldBe(15);
    }

    [Fact]
    public void ValuesThatDependOnEachOtherInACircleAreRefused()
    {
        var state = Blank();
        var price = state.Properties.Single(p => p.Key == "price");
        var total = state.Properties.Single(p => p.Key == "total");
        price.Rules.Calculated = true;
        price.Rules.Formula = "total / 2";
        total.Rules.Calculated = true;
        total.Rules.Formula = "price * 2";

        var problem = state.ValueProblems().ShouldHaveSingleItem();
        problem.OfRules.ShouldBeTrue();
        problem.Text.ShouldStartWith("These values depend on each other in a circle");
    }

    [Fact]
    public void RenamingAValueTakesTheRulesThatNameItAlong()
    {
        var state = Blank();
        var total = state.Properties.Single(p => p.Key == "total");
        total.Rules.Calculated = true;
        total.Rules.Formula = "round(price * 2) + len('price') + priceless";
        var venue = state.Properties.Single(p => p.Key == "venue");
        venue.Rules.Visible.Set(true);
        venue.Rules.Visible.Tests[0].LookAt("price", "Decimal", false);
        var ends = state.Properties.Single(p => p.Key == "ends");
        ends.Rules.Comparisons.Add(new ComparisonRow { Other = "starts" });

        state.Properties.Single(p => p.Key == "price").Key = "fee";
        state.RenameValue("price", "fee");
        state.Properties.Single(p => p.Key == "starts").Key = "from";
        state.RenameValue("starts", "from");

        total.Rules.Formula.ShouldBe("round(fee * 2) + len('price') + priceless");
        venue.Rules.Visible.Tests[0].Key.ShouldBe("fee");
        ends.Rules.Comparisons[0].Other.ShouldBe("from");
    }

    [Fact]
    public void RenamingOneOfTwoValuesWithTheSameKeyLeavesTheRulesAlone()
    {
        var state = Blank();
        var total = state.Properties.Single(p => p.Key == "total");
        total.Rules.Calculated = true;
        total.Rules.Formula = "price * 2";
        state.Properties.Add(new() { Key = "price", Label = "Another price", Kind = PropertyKind.Decimal });

        state.Properties[^1].Key = "price2";
        state.RenameValue("price", "price2");

        total.Rules.Formula.ShouldBe("price * 2");
    }
}
