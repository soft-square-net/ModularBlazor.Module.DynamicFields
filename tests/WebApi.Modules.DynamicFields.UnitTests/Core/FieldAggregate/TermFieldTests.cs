using System.Text.Json.Nodes;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.JsonLd;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Publish;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>
/// The Term kind's vocabulary (a Taxonomies scheme): its rules and schemas, the check of saved values against that
/// vocabulary, the check at publishing and the terms by name in JSON-LD.
/// </summary>
public class TermFieldTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FieldProperty Term(string key = "section", string? scheme = "sections", bool multiple = false) =>
        new(key, key == "section" ? "Section" : "Topics", PropertyKind.Term, Multiple: multiple, TermScheme: scheme);

    private static FieldDraft Draft(params FieldProperty[] properties) =>
        new("Story block", "CreativeWork", false, properties, [], []);

    private static FieldProperty Checked(FieldProperty p) => FieldRules.Check("block.story", Draft(p)).Properties.Single();

    private static FieldSnapshot Snapshot(params FieldProperty[] properties) =>
        Publish("block.story", Draft(properties), new Dictionary<string, int>());

    // ---- rules --------------------------------------------------------------------------------------------------

    [Fact]
    public void AVocabularyIsTrimmedAndBlankMeansAny()
    {
        Checked(Term(scheme: " news-sections ")).TermScheme.ShouldBe("news-sections");
        Checked(Term(scheme: "  ")).TermScheme.ShouldBeNull();
        Checked(Term(scheme: null)).TermScheme.ShouldBeNull();
    }

    [Fact]
    public void OnlyATermHasAVocabulary() =>
        Should.Throw<DomainException>(() => Checked(new FieldProperty("title", "Title", PropertyKind.Text, TermScheme: "sections")));

    [Theory]
    [InlineData("News Sections")]
    [InlineData("-sections")]
    [InlineData("sections!")]
    public void AVocabularyIsAKey(string scheme) =>
        Should.Throw<DomainException>(() => Checked(Term(scheme: scheme)));

    [Fact]
    public void AVocabularyKeyHasALimit() =>
        Should.Throw<DomainException>(() => Checked(Term(scheme: new string('s', FieldRules.TermSchemeMaxLength + 1))));

    // ---- schemas ------------------------------------------------------------------------------------------------

    [Fact]
    public void TheSchemasNameTheVocabulary()
    {
        var snapshot = Snapshot(Term(), Term("topics", "topics", multiple: true), Term("free", null));

        var json = FieldJsonSchema.Content(snapshot)["properties"]!;
        json["section"]!["x-term-scheme"]!.GetValue<string>().ShouldBe("sections");
        json["topics"]!["items"]!["x-term-scheme"]!.GetValue<string>().ShouldBe("topics");
        json["free"]!["x-term-scheme"].ShouldBeNull();

        var dialect = FieldSchemaCompiler.Compile(snapshot)["properties"]!["content"]!["properties"]!;
        dialect["section"]!["termScheme"]!.GetValue<string>().ShouldBe("sections");
        dialect["free"]!["termScheme"].ShouldBeNull();
        JsonNode.Parse(FieldDialect.Read("reference")!)!["properties"]!["termScheme"].ShouldNotBeNull();
    }

    // ---- field rules --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("{}", 2)] // the editor leaves an unchosen value out
    [InlineData("""{ "section": "1", "topics": ["2"] }""", 0)]
    public void ARequiredTermHasToBeChosen(string content, int missing)
    {
        var field = Snapshot(Term() with { Required = true }, Term("topics", "topics", multiple: true) with { Required = true });

        var issues = new ParityChecked().ValidateValues(field, Json(content), Json("{}"));

        issues.Count.ShouldBe(missing);
        issues.ShouldAllBe(i => i.Code == IssueCodes.Required.Code);
    }

    [Fact]
    public void AValueCanShowForOneTerm() =>
        ShowsForTerm2(Term(), TestOperator.Is, chosen: """{ "section": "2" }""", other: """{ "section": "1" }""");

    [Fact]
    public void AValueCanShowWhileAListHasATerm() =>
        ShowsForTerm2(Term(multiple: true), TestOperator.Contains, chosen: """{ "section": ["1", "2"] }""", other: """{ "section": ["1"] }""");

    /// <summary>A required note that shows for term 2: missed only while that term is chosen.</summary>
    private static void ShowsForTerm2(FieldProperty term, TestOperator op, string chosen, string other)
    {
        var note = new FieldProperty("note", "Local note", PropertyKind.Text, Required: true,
            Rules: new(VisibleWhen: new([new ValueTest("section", op, ["2"])])));
        var field = Snapshot(term, note);

        IReadOnlyList<ContentIssue> Check(string content) =>
            ContentRules.ValidateValues(new ParityChecked(), field, Json(content), Json("{}"), tenant: null);
        Check(chosen).ShouldHaveSingleItem().Path.ShouldBe("/content/note");
        Check(other).ShouldBeEmpty();
    }

    // ---- against Taxonomies -------------------------------------------------------------------------------------

    /// <summary>Taxonomies as its lookups answer: two schemes, three terms.</summary>
    private sealed class Taxonomies : ILookupClient
    {
        public List<(string Key, IReadOnlyList<LookupFilter>? Filters)> Calls { get; } = [];
        public bool Down { get; init; }
        public bool Installed { get; init; } = true;

        private static readonly (string Id, string Name, string Scheme)[] Terms =
            [("1", "Politics", "sections"), ("2", "Egypt", "sections"), ("7", "Football", "sports")];

        public Task<IReadOnlyList<LookupItem>> ResolveAsync(string key, IReadOnlyCollection<string> keys, IReadOnlyList<LookupFilter>? filters = null, CancellationToken ct = default)
        {
            if (Down || !Installed) throw new LookupUnavailableException(key, "no module serves it");
            Calls.Add((key, filters));
            IEnumerable<LookupItem> found = key switch
            {
                LookupReferences.TermsLookup => Terms
                    .Where(t => keys.Contains(t.Id) && (filters is null || filters.All(f => f.Field == "Scheme" && f.Value == t.Scheme)))
                    .Select(t => new LookupItem(t.Id, t.Name)),
                "taxonomies.schemes" => new[] { "sections", "sports" }.Where(keys.Contains).Select(k => new LookupItem(k, k)),
                _ => []
            };
            return Task.FromResult<IReadOnlyList<LookupItem>>([.. found]);
        }

        public Task<IReadOnlyList<LookupDescriptor>> CatalogAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LookupDescriptor>>(!Installed ? [] : [
                new(LookupReferences.TermsLookup, "Module.Taxonomies", "terms", "Terms", null, null, ["Name"],
                    [new LookupFilterField("Scheme", "Scheme", "text", ["eq", "in"])], [], null, null)
            ]);

        public Task<LookupPage> SearchAsync(string key, LookupQuery query, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private static async Task<List<ContentIssue>> Against(FieldSnapshot field, string content, ILookupClient taxonomies)
    {
        var issues = new List<ContentIssue>();
        await LookupReferences.CheckAsync([(new ContentNode(field.Key, field.Version, Json(content), Json("{}")), field, "")], taxonomies, issues, Ct);
        return issues;
    }

    [Fact]
    public async Task ATermOfTheVocabularyPasses()
    {
        var taxonomies = new Taxonomies();
        var field = Snapshot(Term(multiple: true));

        (await Against(field, """{ "section": ["1", "2"] }""", taxonomies)).ShouldBeEmpty();

        var call = taxonomies.Calls.ShouldHaveSingleItem(); // one request for all the values
        call.Key.ShouldBe(LookupReferences.TermsLookup);
        var filter = call.Filters.ShouldHaveSingleItem();
        (filter.Field, filter.Op, filter.Value).ShouldBe(("Scheme", "eq", "sections"));
    }

    [Fact]
    public async Task ATermOfAnotherVocabularyIsNamedAtItsValue()
    {
        var field = Snapshot(Term(multiple: true));

        var issues = await Against(field, """{ "section": ["1", "7", "404"] }""", new Taxonomies());

        issues.Select(i => $"{i.Path}:{i.Code}").ShouldBe(["/content/section/1:term-not-in-vocabulary", "/content/section/2:term-not-in-vocabulary"]);
        issues[0].Message.ShouldBe("Section: 'Football' is not a term of the vocabulary 'sections'.");
        issues[1].Message.ShouldContain("'404'"); // nowhere: its id
    }

    [Fact]
    public async Task EachVocabularyIsAskedForItsOwnTerms()
    {
        var taxonomies = new Taxonomies();
        var field = Snapshot(Term(), Term("topics", "sports"));

        (await Against(field, """{ "section": "1", "topics": "7" }""", taxonomies)).ShouldBeEmpty();
        taxonomies.Calls.Count.ShouldBe(2);
    }

    [Fact]
    public async Task WithoutAVocabularyNothingIsAsked()
    {
        var taxonomies = new Taxonomies { Down = true };

        (await Against(Snapshot(Term(scheme: null)), """{ "section": "404" }""", taxonomies)).ShouldBeEmpty();
        (await Against(Snapshot(Term()), """{ "section": "" }""", taxonomies)).ShouldBeEmpty(); // nothing chosen
        taxonomies.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task ATermIsNeverAcceptedUnchecked()
    {
        var issues = await Against(Snapshot(Term()), """{ "section": "1" }""", new Taxonomies { Installed = false });

        var issue = issues.ShouldHaveSingleItem();
        (issue.Path, issue.Code).ShouldBe(("/content/section", "terms-unavailable"));
        issue.Message.ShouldContain("could not be checked");
    }

    // ---- publishing ---------------------------------------------------------------------------------------------

    private static FieldDraft Draft(string? scheme) => FieldRules.Check("block.story", Draft(Term(scheme: scheme)));

    [Fact]
    public async Task PublishingChecksTheVocabulary()
    {
        (await LookupBindings.CheckAsync(Draft("sections"), new Taxonomies(), Ct)).ShouldBeEmpty();
        (await LookupBindings.CheckAsync(Draft((string?)null), new Taxonomies { Installed = false }, Ct)).ShouldBeEmpty();

        var missing = (await LookupBindings.CheckAsync(Draft("missing"), new Taxonomies(), Ct)).ShouldHaveSingleItem();
        (missing.Identifier, missing.ErrorMessage).ShouldBe(("properties.section.termScheme", "'Section': there is no vocabulary (taxonomy scheme) 'missing'."));

        (await LookupBindings.CheckAsync(Draft("sections"), new Taxonomies { Installed = false }, Ct)).ShouldHaveSingleItem()
            .ErrorMessage.ShouldContain("Taxonomies module is not installed");
        (await LookupBindings.CheckAsync(Draft("sections"), new Taxonomies { Down = true }, Ct)).ShouldHaveSingleItem()
            .ErrorMessage.ShouldContain("could not be checked");
    }

    // ---- JSON-LD ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task JsonLdNamesTheTerms()
    {
        var page = new FieldDraft("Story", "NewsArticle", true,
            [
                new FieldProperty("section", "Section", PropertyKind.Term, TermScheme: "sections", SchemaProperty: "articleSection"),
                new FieldProperty("topics", "Topics", PropertyKind.Term, Multiple: true, TermScheme: "topics", SchemaProperty: "about")
            ],
            [], [], UrlPrefix: "stories");
        var definition = FieldDefinition.Create("post.story", page, "author-1", Now);
        definition.Publish(new Dictionary<string, int>(), "author-1", Now);
        var read = Substitute.For<IReadRepository<FieldDefinition>>();
        read.ListAsync(Arg.Any<FieldsByKeysSpec>(), Arg.Any<CancellationToken>()).Returns(_ => [definition]);
        var root = Node("post.story", """{ "section": "1", "topics": ["2", "404"] }""");

        var result = await new BuildJsonLdHandler(read).Handle(
            new BuildJsonLdQuery(root, Names: new Dictionary<string, string> { ["1"] = "سياسة", ["2"] = "مصر" }, Language: "ar"), Ct);

        result.IsSuccess.ShouldBeTrue();
        var ld = result.Value.JsonLd;
        ld.GetProperty("articleSection").GetString().ShouldBe("سياسة");
        // A term is a Thing with its name; one nobody named is left out.
        ld.GetProperty("about").EnumerateArray().Select(t => (t.GetProperty("@type").GetString(), t.GetProperty("name").GetString()))
            .ShouldBe([("Thing", "مصر")]);
    }
}
