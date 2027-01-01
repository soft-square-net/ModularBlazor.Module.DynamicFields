using System.Globalization;
using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>A value's rules: formulas, conditions, patterns and comparisons, and the checks of the rules themselves.</summary>
public class ValueRulesTests
{
    // ---- formulas ------------------------------------------------------------------------------------------------------

    private static object? Calculate(string text, Dictionary<string, object?>? values = null)
    {
        ValueFormula.TryParse(text, out var formula, out var error).ShouldBeTrue(error?.ToString());
        return formula!.Evaluate(key => values?.GetValueOrDefault(key));
    }

    [Theory]
    [InlineData("1 + 2 * 3", 7)]
    [InlineData("(1 + 2) * 3", 9)]
    [InlineData("10 / 4", 2.5)]
    [InlineData("10 % 4", 2)]
    [InlineData("-3 + 5", 2)]
    [InlineData("2 × 3 − 1", 5)]
    [InlineData("٢ * ٣٫٥", 7)]
    [InlineData("round(2.345, 2)", 2.35)]
    [InlineData("floor(2.9) + ceil(2.1)", 5)]
    [InlineData("abs(-4)", 4)]
    [InlineData("sum(1, 2, 3)", 6)]
    [InlineData("avg(2, 4)", 3)]
    [InlineData("min(5, 2, 9)", 2)]
    [InlineData("max(5, 2, 9)", 9)]
    [InlineData("number(\"12.5\")", 12.5)]
    [InlineData("len(\"أهلا\")", 4)]
    [InlineData("words(\"one  two, three\")", 3)]
    public void NumbersAreCalculated(string formula, double expected) =>
        Calculate(formula).ShouldBeOfType<decimal>().ShouldBe((decimal)expected);

    [Theory]
    [InlineData("concat(\"a\", \"-\", 2)", "a-2")]
    [InlineData("\"a\" + 2", "a2")]
    [InlineData("join(\", \", \"a\", \"\", \"b\")", "a, b")]
    [InlineData("join('، ', 'القاهرة', 'مصر')", "القاهرة، مصر")]
    [InlineData("upper('abc') + lower('DEF')", "ABCdef")]
    [InlineData("trim('  x  ')", "x")]
    [InlineData("left('abcdef', 2) + right('abcdef', 2)", "abef")]
    [InlineData("replace('a-b-c', '-', '/')", "a/b/c")]
    [InlineData("if(2 > 1, «نعم», «لا»)", "نعم")]
    [InlineData("coalesce('', null, 'x')", "x")]
    public void TextIsCalculated(string formula, string expected) => Calculate(formula).ShouldBe(expected);

    [Theory]
    [InlineData("1 = 1 and 2 != 3", true)]
    [InlineData("1 == 1 && 2 <> 2", false)]
    [InlineData("1 > 2 or 3 >= 3", true)]
    [InlineData("not (1 < 2)", false)]
    [InlineData("not(false)", true)]
    [InlineData("!false || false", true)]
    [InlineData("empty('')", true)]
    [InlineData("empty('x')", false)]
    [InlineData("'Cairo' = 'cairo'", true)]
    public void ConditionsAreCalculated(string formula, bool expected) => Calculate(formula).ShouldBe(expected);

    [Fact]
    public void DatesAreCalculated()
    {
        var values = new Dictionary<string, object?> { ["start"] = new DateOnly(2026, 12, 1), ["end"] = new DateOnly(2026, 12, 17) };
        Calculate("days(start, end)", values).ShouldBe(16m);
        Calculate("end - start", values).ShouldBe(16m);
        Calculate("addDays(start, 30)", values).ShouldBe(new DateOnly(2026, 12, 31));
        Calculate("start + 1", values).ShouldBe(new DateOnly(2026, 12, 2));
        Calculate("year(end) * 100 + month(end)", values).ShouldBe(202612m);
        Calculate("day(end)", values).ShouldBe(17m);
        Calculate("max(start, end)", values).ShouldBe(new DateOnly(2026, 12, 17));
    }

    [Theory]
    [InlineData("price * 2")]
    [InlineData("price - 1")]
    [InlineData("10 / zero")]
    [InlineData("10 % zero")]
    [InlineData("days(price, price)")]
    [InlineData("99999999999999999999999999 * 99999999999999999999999999")]
    public void WhatCannotBeCalculatedIsEmpty(string formula) =>
        Calculate(formula, new() { ["zero"] = 0m }).ShouldBeNull();

    [Fact]
    public void ListsAreRead()
    {
        var values = new Dictionary<string, object?> { ["scores"] = new List<object?> { 3m, 5m, null, 10m } };
        Calculate("sum(scores)", values).ShouldBe(18m);
        Calculate("count(scores)", values).ShouldBe(3m);
        Calculate("avg(scores)", values).ShouldBe(6m);
    }

    [Fact]
    public void AFormulaNamesWhatItReads()
    {
        ValueFormula.TryParse("if(vip, price * 0.9, price) + fee", out var formula, out _).ShouldBeTrue();
        formula!.References.ShouldBe(["vip", "price", "fee"]);
    }

    [Theory]
    [InlineData("", "The formula is empty.")]
    [InlineData("1 +", "The formula ends too soon.")]
    [InlineData("(1 + 2", "The formula ends too soon.")]
    [InlineData("1 2", "'2' is not expected here (position 3).")]
    [InlineData("'open", "A text in quotes is not closed.")]
    [InlineData("price # 2", "'#' can't be used in a formula (position 7).")]
    [InlineData("today()", "There is no function called 'today'.")]
    [InlineData("round()", "Write it as round(number, decimals).")]
    [InlineData("if(1, 2)", "Write it as if(condition, then, otherwise).")]
    public void AMistakeIsNamed(string formula, string message)
    {
        ValueFormula.TryParse(formula, out _, out var error).ShouldBeFalse();
        error!.ToString().ShouldBe(message);
    }

    [Fact]
    public void DeepBracketsAreRefused()
    {
        var text = new string('(', 200) + "1" + new string(')', 200);
        ValueFormula.TryParse(text, out _, out var error).ShouldBeFalse();
        error!.Text.ShouldBe("The formula has too many brackets inside each other.");
    }

    // ---- applying the rules --------------------------------------------------------------------------------------------

    private static ValueCondition When(string key, TestOperator op, params string[] to) => new([new ValueTest(key, op, to)]);

    private static LogicState Evaluate(IReadOnlyList<FieldProperty> properties, string content) =>
        ValueLogic.Evaluate(FieldLogic.ValuesOf(properties), Json(content));

    private static readonly IReadOnlyList<FieldProperty> Event =
    [
        new("format", "Format", PropertyKind.Choice, Options: ["venue", "online"]),
        new("venue", "Venue", PropertyKind.Text, Required: true, Rules: new(VisibleWhen: When("format", TestOperator.Is, "venue"))),
        new("link", "Link", PropertyKind.Url, Rules: new(VisibleWhen: When("format", TestOperator.Is, "online"))),
        new("room", "Room", PropertyKind.Text, Rules: new(VisibleWhen: When("venue", TestOperator.IsSet))),
        new("paid", "Paid", PropertyKind.Boolean),
        new("price", "Price", PropertyKind.Decimal, Rules: new(EnabledWhen: When("paid", TestOperator.Is, "true"), RequiredWhen: When("paid", TestOperator.Is, "true"))),
        new("seats", "Seats", PropertyKind.Integer),
        new("total", "Total", PropertyKind.Decimal, Rules: new(Formula: "price * seats")),
        new("summary", "Summary", PropertyKind.Text, Rules: new(Formula: "join(' · ', venue, room)"))
    ];

    [Fact]
    public void AValueShowsWhileItsConditionHolds()
    {
        var venue = Evaluate(Event, """{ "format": "venue" }""");
        venue.IsVisible("venue").ShouldBeTrue();
        venue.IsVisible("link").ShouldBeFalse();

        var online = Evaluate(Event, """{ "format": "online" }""");
        online.IsVisible("venue").ShouldBeFalse();
        online.IsVisible("link").ShouldBeTrue();

        Evaluate(Event, "{}").IsVisible("venue").ShouldBeFalse();
    }

    [Fact]
    public void AHiddenValueReadsAsEmptyToOtherRules()
    {
        // The venue is still in the content, but hidden: so is the room, which shows only with a venue.
        var state = Evaluate(Event, """{ "format": "online", "venue": "Opera house", "room": "Hall 2" }""");
        state.IsVisible("room").ShouldBeFalse();
        state.Get("venue").ShouldBeNull();
        state.Get("summary").ShouldBeNull();
    }

    [Fact]
    public void AValueCanBeEditedAndIsRequiredWhileItsConditionsHold()
    {
        var free = Evaluate(Event, "{}");
        free.IsDisabled("price").ShouldBeTrue();
        free.IsRequired("price").ShouldBeFalse();

        var paid = Evaluate(Event, """{ "paid": true }""");
        paid.IsDisabled("price").ShouldBeFalse();
        paid.IsRequired("price").ShouldBeTrue();
    }

    [Fact]
    public void AValueThatIsAlwaysRequiredIsRequiredOnlyWhileItShows()
    {
        Evaluate(Event, """{ "format": "venue" }""").IsRequired("venue").ShouldBeTrue();
        Evaluate(Event, """{ "format": "online" }""").IsRequired("venue").ShouldBeFalse();
    }

    [Fact]
    public void CalculatedValuesAreComputedWhateverWasSent()
    {
        var content = Json("""{ "format": "venue", "venue": "Opera house", "room": "Hall 2", "paid": true, "price": 12.5, "seats": 4, "total": 999999 }""");
        var applied = ValueLogic.Evaluate(FieldLogic.ValuesOf(Event), content).Apply(content);
        applied.GetProperty("total").GetDecimal().ShouldBe(50m);
        applied.GetProperty("summary").GetString().ShouldBe("Opera house · Hall 2");
    }

    [Fact]
    public void ACalculatedValueWithNothingToCalculateFromIsLeftOut()
    {
        var content = Json("""{ "seats": 4, "total": 999999 }""");
        var applied = ValueLogic.Evaluate(FieldLogic.ValuesOf(Event), content).Apply(content);
        applied.TryGetProperty("total", out _).ShouldBeFalse();
    }

    [Fact]
    public void HiddenValuesAreTakenOutAndTheRestIsAsSent()
    {
        var content = Json("""{ "format": "online", "venue": "Opera house", "link": "https://example.org/live", "other": 1 }""");
        var applied = ValueLogic.Evaluate(FieldLogic.ValuesOf(Event), content).Apply(content);
        applied.TryGetProperty("venue", out _).ShouldBeFalse();
        applied.GetProperty("link").GetString().ShouldBe("https://example.org/live");
        // What the field does not know is left for the content check to refuse.
        applied.GetProperty("other").GetInt32().ShouldBe(1);
    }

    [Fact]
    public void AFormulaMayUseAnotherCalculatedValueWhateverTheirOrder()
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("withTax", "With tax", PropertyKind.Decimal, Rules: new(Formula: "net * 1.14")),
            new("net", "Net", PropertyKind.Decimal, Rules: new(Formula: "price * 2")),
            new("price", "Price", PropertyKind.Decimal)
        ];
        Evaluate(properties, """{ "price": 100 }""").Get("withTax")!.Value.GetDecimal().ShouldBe(228m);
    }

    [Theory]
    [InlineData(PropertyKind.Integer, "a / 4", """{ "a": 10 }""", "3")]
    [InlineData(PropertyKind.Boolean, "a > 5", """{ "a": 10 }""", "true")]
    [InlineData(PropertyKind.Text, "a", """{ "a": 10 }""", "\"10\"")]
    [InlineData(PropertyKind.Decimal, "a * 1.50", """{ "a": 10 }""", "15")]
    public void TheResultIsOfTheValuesKind(PropertyKind kind, string formula, string content, string expected)
    {
        IReadOnlyList<FieldProperty> properties = [new("a", "A", PropertyKind.Integer), new("out", "Out", kind, Rules: new(Formula: formula))];
        Evaluate(properties, content).Get("out")!.Value.GetRawText().ShouldBe(expected);
    }

    [Fact]
    public void ACalculatedDateIsADay()
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("start", "Start", PropertyKind.Date),
            new("due", "Due", PropertyKind.Date, Rules: new(Formula: "addDays(start, 14)"))
        ];
        Evaluate(properties, """{ "start": "2026-12-17" }""").Get("due")!.Value.GetString().ShouldBe("2026-12-31");
    }

    [Theory]
    [InlineData(TestOperator.Is, "venue", """{ "format": "venue" }""", true)]
    [InlineData(TestOperator.IsNot, "venue", """{ "format": "online" }""", true)]
    [InlineData(TestOperator.IsNot, "venue", "{}", true)]
    [InlineData(TestOperator.IsSet, null, """{ "format": "  " }""", false)]
    [InlineData(TestOperator.IsEmpty, null, """{ "format": null }""", true)]
    public void TestsOfAChoice(TestOperator op, string? to, string content, bool holds)
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("format", "Format", PropertyKind.Choice, Options: ["venue", "online"]),
            new("note", "Note", PropertyKind.Text, Rules: new(VisibleWhen: When("format", op, to is null ? [] : [to])))
        ];
        Evaluate(properties, content).IsVisible("note").ShouldBe(holds);
    }

    [Theory]
    [InlineData(PropertyKind.Integer, TestOperator.GreaterThan, "10", "11", true)]
    [InlineData(PropertyKind.Integer, TestOperator.GreaterThan, "10", "10", false)]
    [InlineData(PropertyKind.Integer, TestOperator.AtLeast, "10", "10", true)]
    [InlineData(PropertyKind.Decimal, TestOperator.LessThan, "2.5", "2.4", true)]
    [InlineData(PropertyKind.Decimal, TestOperator.AtMost, "2.5", "2.6", false)]
    [InlineData(PropertyKind.Date, TestOperator.GreaterThan, "2026-01-01", "\"2026-06-01\"", true)]
    [InlineData(PropertyKind.Date, TestOperator.LessThan, "2026-01-01", "\"2026-06-01\"", false)]
    [InlineData(PropertyKind.DateTime, TestOperator.AtLeast, "2026-06-01", "\"2026-06-01T09:30:00+02:00\"", true)]
    [InlineData(PropertyKind.Text, TestOperator.Contains, "breaking", "\"BREAKING news\"", true)]
    [InlineData(PropertyKind.RichText, TestOperator.Contains, "news today", "\"<p>news <b>today</b></p>\"", true)]
    [InlineData(PropertyKind.Boolean, TestOperator.Is, "false", "false", true)]
    public void TestsOfOtherKinds(PropertyKind kind, TestOperator op, string to, string value, bool holds)
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("subject", "Subject", kind),
            new("note", "Note", PropertyKind.Text, Rules: new(VisibleWhen: When("subject", op, to)))
        ];
        Evaluate(properties, $$"""{ "subject": {{value}} }""").IsVisible("note").ShouldBe(holds);
    }

    [Fact]
    public void AYesNoValueNobodyTickedIsNo()
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("urgent", "Urgent", PropertyKind.Boolean),
            new("calm", "Calm", PropertyKind.Text, Rules: new(VisibleWhen: When("urgent", TestOperator.Is, "false")))
        ];
        Evaluate(properties, "{}").IsVisible("calm").ShouldBeTrue();
    }

    [Fact]
    public void AListAndALookupAreTestedByTheirItems()
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("topics", "Topics", PropertyKind.Keyword, Multiple: true),
            new("country", "Country", PropertyKind.Lookup, Lookup: new("geo.countries")),
            new("sport", "Sport", PropertyKind.Text, Rules: new(VisibleWhen: When("topics", TestOperator.Contains, "kw_sport"))),
            new("governorate", "Governorate", PropertyKind.Text, Rules: new(VisibleWhen: When("country", TestOperator.Is, "EG")))
        ];
        var state = Evaluate(properties, """{ "topics": ["kw_news", "kw_sport"], "country": { "key": "EG", "text": "Egypt" } }""");
        state.IsVisible("sport").ShouldBeTrue();
        state.IsVisible("governorate").ShouldBeTrue();
    }

    [Fact]
    public void AnyOfTheTestsIsEnoughWhenTheConditionSaysSo()
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("a", "A", PropertyKind.Boolean),
            new("b", "B", PropertyKind.Boolean),
            new("any", "Any", PropertyKind.Text, Rules: new(VisibleWhen: new([new("a", TestOperator.Is, ["true"]), new("b", TestOperator.Is, ["true"])], ConditionMatch.Any))),
            new("all", "All", PropertyKind.Text, Rules: new(VisibleWhen: new([new("a", TestOperator.Is, ["true"]), new("b", TestOperator.Is, ["true"])])))
        ];
        var state = Evaluate(properties, """{ "b": true }""");
        state.IsVisible("any").ShouldBeTrue();
        state.IsVisible("all").ShouldBeFalse();
    }

    [Fact]
    public void RulesThatGoRoundInACircleStillAnswer()
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("a", "A", PropertyKind.Decimal, Rules: new(Formula: "b + 1")),
            new("b", "B", PropertyKind.Decimal, Rules: new(Formula: "a + 1"))
        ];
        Should.NotThrow(() => Evaluate(properties, """{ "a": 1, "b": 1 }""").Get("a"));
    }

    // ---- what the rules find -------------------------------------------------------------------------------------------

    private static string[] Codes(IReadOnlyList<FieldProperty> properties, string content) =>
        [.. RuleChecks.Check(Evaluate(properties, content)).Select(f => $"{f.Key}{(f.Item is { } i ? $"/{i}" : "")}:{f.Code}")];

    [Fact]
    public void APatternIsAskedOfTheWholeText()
    {
        IReadOnlyList<FieldProperty> properties = [new("phone", "Phone", PropertyKind.Text, Rules: new(Pattern: "01[0-9]{9}"))];
        Codes(properties, """{ "phone": "01012345678" }""").ShouldBeEmpty();
        Codes(properties, """{ "phone": "call 01012345678" }""").ShouldBe(["phone:pattern"]);
        Codes(properties, "{}").ShouldBeEmpty();
    }

    [Fact]
    public void APatternIsAskedOfEachItemOfAList()
    {
        IReadOnlyList<FieldProperty> properties = [new("codes", "Codes", PropertyKind.Text, Multiple: true, Rules: new(Pattern: "[A-Z]{3}"))];
        Codes(properties, """{ "codes": ["EGP", "usd", "SAR"] }""").ShouldBe(["codes/1:pattern"]);
    }

    [Fact]
    public void AListHasAFewestAndAMostNumberOfValues()
    {
        IReadOnlyList<FieldProperty> properties = [new("speakers", "Speakers", PropertyKind.Text, Multiple: true, Rules: new(MinItems: 2, MaxItems: 3))];
        Codes(properties, """{ "speakers": ["a"] }""").ShouldBe(["speakers:min-items"]);
        Codes(properties, """{ "speakers": ["a", "b"] }""").ShouldBeEmpty();
        Codes(properties, """{ "speakers": ["a", "b", "c", "d"] }""").ShouldBe(["speakers:max-items"]);
        Codes(properties, """{ "speakers": [] }""").ShouldBeEmpty(); // empty: that is what required is for
    }

    [Fact]
    public void ADateStaysBetweenItsDays()
    {
        IReadOnlyList<FieldProperty> properties = [new("day", "Day", PropertyKind.Date, Rules: new(Earliest: "2026-01-01", Latest: "2026-12-31"))];
        Codes(properties, """{ "day": "2025-12-31" }""").ShouldBe(["day:earliest"]);
        Codes(properties, """{ "day": "2026-06-15" }""").ShouldBeEmpty();
        Codes(properties, """{ "day": "2027-01-01" }""").ShouldBe(["day:latest"]);
    }

    [Theory]
    [InlineData(ComparisonOperator.GreaterThan, "2026-12-17", "2026-12-17", "after")]
    [InlineData(ComparisonOperator.GreaterThan, "2026-12-18", "2026-12-17", null)]
    [InlineData(ComparisonOperator.AtLeast, "2026-12-16", "2026-12-17", "on-or-after")]
    [InlineData(ComparisonOperator.AtLeast, "2026-12-17", "2026-12-17", null)]
    [InlineData(ComparisonOperator.LessThan, "2026-12-17", "2026-12-17", "before")]
    [InlineData(ComparisonOperator.AtMost, "2026-12-18", "2026-12-17", "on-or-before")]
    public void DatesAreComparedWithEachOther(ComparisonOperator op, string end, string start, string? code)
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("start", "Start", PropertyKind.Date),
            new("end", "End", PropertyKind.Date, Rules: new(Compare: [new(op, "start")]))
        ];
        Codes(properties, $$"""{ "start": "{{start}}", "end": "{{end}}" }""").ShouldBe(code is null ? [] : [$"end:{code}"]);
    }

    [Theory]
    [InlineData(ComparisonOperator.GreaterThan, "5", "5", "greater-than")]
    [InlineData(ComparisonOperator.AtLeast, "4.5", "5", "at-least")]
    [InlineData(ComparisonOperator.LessThan, "6", "5", "less-than")]
    [InlineData(ComparisonOperator.AtMost, "6", "5", "at-most")]
    [InlineData(ComparisonOperator.Same, "6", "5", "same-as")]
    [InlineData(ComparisonOperator.Different, "5.0", "5", "different-from")]
    [InlineData(ComparisonOperator.AtMost, "5", "5", null)]
    public void NumbersAreComparedWithEachOther(ComparisonOperator op, string mine, string theirs, string? code)
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("theirs", "Theirs", PropertyKind.Integer),
            new("mine", "Mine", PropertyKind.Decimal, Rules: new(Compare: [new(op, "theirs")]))
        ];
        Codes(properties, $$"""{ "theirs": {{theirs}}, "mine": {{mine}} }""").ShouldBe(code is null ? [] : [$"mine:{code}"]);
    }

    [Fact]
    public void AComparisonWaitsUntilBothValuesAreFilledIn()
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("start", "Start", PropertyKind.Date),
            new("end", "End", PropertyKind.Date, Rules: new(Compare: [new(ComparisonOperator.GreaterThan, "start")]))
        ];
        Codes(properties, """{ "end": "2026-12-17" }""").ShouldBeEmpty();
        Codes(properties, """{ "start": "2026-12-17" }""").ShouldBeEmpty();
    }

    [Fact]
    public void TextsAreTheSameWhateverTheirLetters()
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("email", "E-mail", PropertyKind.Text),
            new("again", "E-mail again", PropertyKind.Text, Rules: new(Compare: [new(ComparisonOperator.Same, "email")]))
        ];
        Codes(properties, """{ "email": "Desk@Example.org", "again": "desk@example.org" }""").ShouldBeEmpty();
        Codes(properties, """{ "email": "desk@example.org", "again": "news@example.org" }""").ShouldBe(["again:same-as"]);
    }

    [Fact]
    public void WhatIsHiddenOrLockedIsNotChecked()
    {
        IReadOnlyList<FieldProperty> properties =
        [
            new("show", "Show", PropertyKind.Boolean),
            new("phone", "Phone", PropertyKind.Text, Rules: new(VisibleWhen: When("show", TestOperator.Is, "true"), Pattern: "[0-9]+")),
            new("fax", "Fax", PropertyKind.Text, Rules: new(EnabledWhen: When("show", TestOperator.Is, "true"), Pattern: "[0-9]+"))
        ];
        Codes(properties, """{ "phone": "abc", "fax": "abc" }""").ShouldBeEmpty();
        Codes(properties, """{ "show": true, "phone": "abc", "fax": "abc" }""").ShouldBe(["phone:pattern", "fax:pattern"]);
    }

    // ---- the field's own words -----------------------------------------------------------------------------------------

    private static readonly LogicValue Phone = new("phone", "Phone", "Text", Rules: new(Messages: new Dictionary<string, IReadOnlyDictionary<string, string>>
    {
        ["pattern"] = new Dictionary<string, string> { ["en"] = "Write {label} as 11 digits.", ["ar"] = "اكتب «{label}» من 11 رقماً." },
        ["maxLength"] = new Dictionary<string, string> { ["ar"] = "حتى {max} حرفاً فقط." }
    }));

    [Theory]
    [InlineData("en", "pattern", "Write Phone as 11 digits.")]
    [InlineData("ar-EG", "pattern", "اكتب «Phone» من 11 رقماً.")]
    [InlineData("fr", "pattern", "Write Phone as 11 digits.")]
    [InlineData("en", "max-length", "حتى 11 حرفاً فقط.")]
    [InlineData("en", "minimum", null)]
    [InlineData("en", "not-text", null)]
    public void AFieldsOwnMessageIsGivenInTheReadersLanguage(string culture, string code, string? expected) =>
        RuleMessages.For(Phone, code, new Dictionary<string, string> { ["label"] = "Phone", ["max"] = "11" }, new CultureInfo(culture)).ShouldBe(expected);

    [Fact]
    public void EveryRuleCodeIsAnIssueCode()
    {
        foreach (var (code, text) in RuleCodes.Texts)
            IssueCodes.Find(code).ShouldNotBeNull(code).Text.ShouldBe(text);
    }

    // ---- the rules themselves ------------------------------------------------------------------------------------------

    private static string[] Problems(params FieldProperty[] properties) =>
        [.. RuleValidation.Check(FieldLogic.ValuesOf(properties)).Select(p => p.Problem.ToString())];

    [Fact]
    public void GoodRulesHaveNoProblems() => Problems([.. Event]).ShouldBeEmpty();

    [Fact]
    public void AFormulaMustReadValuesTheFieldHas()
    {
        Problems(new FieldProperty("total", "Total", PropertyKind.Decimal, Rules: new(Formula: "price * 2")))
            .ShouldBe(["The formula of 'Total' uses 'price', but the field has no value with that key."]);
        Problems(new FieldProperty("total", "Total", PropertyKind.Decimal, Rules: new(Formula: "total * 2")))
            .ShouldBe(["The formula of 'Total' can't use 'Total' itself."]);
        Problems(new FieldProperty("total", "Total", PropertyKind.Decimal, Rules: new(Formula: "1 +")))
            .ShouldBe(["The formula of 'Total' has a mistake: The formula ends too soon."]);
    }

    [Fact]
    public void OnlySomeValuesCanBeCalculated()
    {
        Problems(new FieldProperty("photo", "Photo", PropertyKind.Asset, Rules: new(Formula: "1")))
            .ShouldBe(["'Photo': only text, numbers, yes/no and dates can be calculated."]);
        Problems(new FieldProperty("names", "Names", PropertyKind.Text, Multiple: true, Rules: new(Formula: "1")))
            .ShouldBe(["'Names': a calculated value holds one value, not a list."]);
        Problems(new FieldProperty("name", "Name", PropertyKind.Text, Required: true, Rules: new(Formula: "1")))
            .ShouldBe(["'Name': a calculated value is filled in by its formula, so it can't be required."]);
    }

    [Fact]
    public void ACircleIsNamed()
    {
        Problems(
            new FieldProperty("a", "Net", PropertyKind.Decimal, Rules: new(Formula: "b + 1")),
            new FieldProperty("b", "Gross", PropertyKind.Decimal, Rules: new(Formula: "a + 1")))
            .ShouldBe(["These values depend on each other in a circle: Net → Gross → Net. Change one of their rules."]);
        Problems(
            new FieldProperty("a", "First", PropertyKind.Text, Rules: new(VisibleWhen: When("b", TestOperator.IsSet))),
            new FieldProperty("b", "Second", PropertyKind.Text, Rules: new(VisibleWhen: When("a", TestOperator.IsSet))))
            .ShouldBe(["These values depend on each other in a circle: First → Second → First. Change one of their rules."]);
    }

    [Fact]
    public void AValueCanBeLockedByAValueItLocks()
    {
        // Editing and requiring don't decide what a value is, so two values may refer to each other with them.
        Problems(
            new FieldProperty("phone", "Phone", PropertyKind.Text, Rules: new(RequiredWhen: When("email", TestOperator.IsEmpty))),
            new FieldProperty("email", "E-mail", PropertyKind.Text, Rules: new(RequiredWhen: When("phone", TestOperator.IsEmpty))))
            .ShouldBeEmpty();
    }

    [Fact]
    public void AConditionMustFitTheValueItTests()
    {
        FieldProperty Note(ValueCondition condition) => new("note", "Note", PropertyKind.Text, Rules: new(VisibleWhen: condition));
        var seats = new FieldProperty("seats", "Seats", PropertyKind.Integer);
        var day = new FieldProperty("day", "Day", PropertyKind.Date);
        var format = new FieldProperty("format", "Format", PropertyKind.Choice, Options: ["venue", "online"]);

        Problems(seats, Note(When("seats", TestOperator.GreaterThan, "many"))).ShouldBe(["'Note': 'many' is not a number."]);
        Problems(day, Note(When("day", TestOperator.GreaterThan, "tomorrow"))).ShouldBe(["'Note': 'tomorrow' is not a date, yyyy-MM-dd."]);
        Problems(format, Note(When("format", TestOperator.Is, "radio"))).ShouldBe(["'Note': 'radio' is not an option of 'Format'."]);
        Problems(format, Note(When("format", TestOperator.GreaterThan, "venue"))).ShouldBe(["'Note': 'Format' can't be tested that way."]);
        Problems(format, Note(When("format", TestOperator.Is))).ShouldBe(["'Note': the condition on 'Format' needs something to compare with."]);
        Problems(Note(When("gone", TestOperator.IsSet))).ShouldBe(["'Note': a condition looks at 'gone', but the field has no value with that key."]);
        Problems(Note(When("note", TestOperator.IsSet))).ShouldBe(["'Note' can't depend on itself."]);
        Problems(Note(new ValueCondition([]))).ShouldBe(["'Note': add a condition to the rule, or remove the rule."]);
    }

    [Fact]
    public void PatternsListLimitsAndDaysFitTheirKind()
    {
        Problems(new FieldProperty("n", "Count", PropertyKind.Integer, Rules: new(Pattern: "[0-9]+")))
            .ShouldBe(["'Count': only text and web addresses have a pattern."]);
        Problems(new FieldProperty("t", "Code", PropertyKind.Text, Rules: new(Pattern: "(?=a)b")))
            .ShouldBe(["'Code': the pattern can't be used. Check its brackets; look-arounds and back-references are not supported."]);
        Problems(new FieldProperty("t", "Code", PropertyKind.Text, Rules: new(Pattern: "a)(b")))
            .ShouldBe(["'Code': the pattern can't be used. Check its brackets; look-arounds and back-references are not supported."]);
        Problems(new FieldProperty("t", "Name", PropertyKind.Text, Rules: new(MinItems: 2)))
            .ShouldBe(["'Name': only a list has a fewest or most number of values."]);
        Problems(new FieldProperty("t", "Names", PropertyKind.Text, Multiple: true, Rules: new(MinItems: 3, MaxItems: 2)))
            .ShouldBe(["'Names': the number of values is 1 to 1000, and the fewest is not above the most."]);
        Problems(new FieldProperty("t", "Name", PropertyKind.Text, Rules: new(Earliest: "2026-01-01")))
            .ShouldBe(["'Name': only dates have an earliest or latest day."]);
        Problems(new FieldProperty("d", "Day", PropertyKind.Date, Rules: new(Earliest: "2027-01-01", Latest: "2026-01-01")))
            .ShouldBe(["'Day': the earliest day is after the latest one."]);
    }

    [Fact]
    public void AComparisonNeedsAValueOfTheSameKind()
    {
        FieldProperty End(ComparisonOperator op, string other, PropertyKind kind = PropertyKind.Date) =>
            new("end", "End", kind, Rules: new(Compare: [new(op, other)]));
        var seats = new FieldProperty("seats", "Seats", PropertyKind.Integer);
        var name = new FieldProperty("name", "Name", PropertyKind.Text);

        Problems(seats, End(ComparisonOperator.GreaterThan, "seats")).ShouldBe(["'End' can't be compared with 'Seats': they are not the same kind of value."]);
        Problems(name, End(ComparisonOperator.GreaterThan, "name", PropertyKind.Text)).ShouldBe(["'End' can't be compared with 'Name' that way."]);
        Problems(End(ComparisonOperator.GreaterThan, "end")).ShouldBe(["'End' can't be compared with itself."]);
        Problems(End(ComparisonOperator.GreaterThan, "gone")).ShouldBe(["'End': it is compared with 'gone', but the field has no value with that key."]);
    }

    [Fact]
    public void MessagesNameRulesAndLanguages()
    {
        FieldProperty With(string rule, string language) => new("t", "Name", PropertyKind.Text, Rules: new(Messages:
            new Dictionary<string, IReadOnlyDictionary<string, string>> { [rule] = new Dictionary<string, string> { [language] = "No." } }));
        Problems(With("colour", "en")).ShouldBe(["'Name': there is no rule 'colour' to write a message for."]);
        Problems(With("required", "English")).ShouldBe(["'Name': 'English' is not a language code, such as en or ar."]);
        Problems(With("required", "ar-EG")).ShouldBeEmpty();
    }

    // ---- publishing ----------------------------------------------------------------------------------------------------

    private static FieldDraft Draft(params FieldProperty[] properties) => new("Event", "WebPageElement", CanBeRoot: false, properties, [], []);

    [Fact]
    public void AFieldKeepsItsValuesRules()
    {
        var published = Publish("block.event", Draft([.. Event]), new Dictionary<string, int>());
        published.Properties.Single(p => p.Key == "venue").Rules!.VisibleWhen!.Tests.ShouldHaveSingleItem().Key.ShouldBe("format");
        published.Properties.Single(p => p.Key == "total").Rules!.Formula.ShouldBe("price * seats");
    }

    [Fact]
    public void RulesThatSayNothingAreNotKept()
    {
        var field = new FieldProperty("name", "Name", PropertyKind.Text, Rules: new(Formula: "   ", Compare: [],
            Messages: new Dictionary<string, IReadOnlyDictionary<string, string>> { ["required"] = new Dictionary<string, string> { ["en"] = "  " } }));
        Publish("block.event", Draft(field), new Dictionary<string, int>()).Properties.ShouldHaveSingleItem().Rules.ShouldBeNull();
    }

    [Fact]
    public void AFieldWithRulesThatCannotWorkIsRefused()
    {
        var field = new FieldProperty("total", "Total", PropertyKind.Decimal, Rules: new(Formula: "price * 2"));
        Should.Throw<DomainException>(() => FieldDefinition.Create("block.event", Draft(field), "author-1", Now))
            .Message.ShouldBe("The formula of 'Total' uses 'price', but the field has no value with that key.");
    }

    [Fact]
    public void RulesAreWrittenAsReadableJson()
    {
        var json = JsonSerializer.Serialize(Event.Single(p => p.Key == "price"), JsonSerializerOptions.Web);
        json.ShouldContain("\"requiredWhen\"");
        json.ShouldContain("\"op\":\"Is\"");
        JsonSerializer.Deserialize<FieldProperty>(json, JsonSerializerOptions.Web)!.Rules!.RequiredWhen!.Tests.ShouldHaveSingleItem().To.ShouldBe(["true"]);
    }

    [Fact]
    public void AConditionalValueIsNotRequiredByTheSchema()
    {
        var snapshot = Publish("block.event", Draft([.. Event]), new Dictionary<string, int>());
        var schema = FieldSchemaCompiler.Compile(snapshot)!;
        var content = schema["properties"]!["content"]!;
        content["required"].ShouldBeNull();
        content["properties"]!["venue"]!["type"]!.AsArray().Select(t => t!.GetValue<string>()).ShouldBe(["string", "null"]);
    }
}
