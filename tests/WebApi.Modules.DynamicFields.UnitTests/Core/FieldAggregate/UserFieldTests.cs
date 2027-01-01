using System.Text.Json.Nodes;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>
/// The User kind: its rules (the starting unit), its schemas, its shape check, the member check against the identity
/// service, JSON-LD leaving it out, and the starter posts' staff authors.
/// </summary>
public class UserFieldTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FieldDraft Draft(params FieldProperty[] properties) =>
        new("Byline block", "WebPageElement", false, properties, [], []);

    private static FieldProperty Checked(FieldProperty p) => FieldRules.Check("block.byline", Draft(p)).Properties.Single();

    private static FieldProperty User(string key = "editor", bool multiple = false, string? unit = null, bool required = false) =>
        new(key, key == "editor" ? "Editor" : "Staff", PropertyKind.User, Required: required, Multiple: multiple, UnitId: unit);

    private static FieldSnapshot Snapshot(params FieldProperty[] properties) =>
        new("block.byline", 1, "Byline block", null, "WebPageElement", false, [.. properties.Select(Checked)], [], [], null);

    // ---- rules --------------------------------------------------------------------------------------------------

    [Fact]
    public void AStartingUnitIsTrimmedAndBlankMeansNone()
    {
        Checked(User(unit: " unit-7 ")).UnitId.ShouldBe("unit-7");
        Checked(User(unit: "  ")).UnitId.ShouldBeNull();
    }

    [Fact]
    public void OnlyAUserHasAStartingUnit() =>
        Should.Throw<DomainException>(() => Checked(new FieldProperty("title", "Title", PropertyKind.Text, UnitId: "unit-7")));

    [Fact]
    public void AStartingUnitIdHasALimit() =>
        Should.Throw<DomainException>(() => Checked(User(unit: new string('u', FieldRules.UnitIdMaxLength + 1))));

    [Theory]
    [InlineData(IndexAs.Keyword, true)]
    [InlineData(IndexAs.Exists, true)]
    [InlineData(IndexAs.Text, false)]
    [InlineData(IndexAs.Date, false)]
    public void AUserIsIndexedAsAKeywordOrWhetherItIsThere(IndexAs @as, bool allowed)
    {
        var p = User() with { Index = new ValueIndex(@as) };
        if (allowed) Checked(p).Index!.As.ShouldBe(@as);
        else Should.Throw<DomainException>(() => Checked(p));
    }

    // ---- schemas ------------------------------------------------------------------------------------------------

    [Fact]
    public void TheJsonSchemaSaysItIsAUserAndWhereThePickerStarts()
    {
        var schema = FieldJsonSchema.Content(Snapshot(User(multiple: true, unit: "unit-7")))["properties"]!["editor"]!;
        var item = schema["items"] ?? schema;
        item["x-reference"]!.GetValue<string>().ShouldBe("user");
        item["type"]!.GetValue<string>().ShouldBe("string");
        item["x-unit"]!.GetValue<string>().ShouldBe("unit-7");
    }

    [Fact]
    public void TheDialectSchemaSaysItIsAUserAndWhereThePickerStarts()
    {
        var value = FieldSchemaCompiler.Compile(Snapshot(User(unit: "unit-7")))["properties"]!["content"]!["properties"]!["editor"]!;
        value["refKind"]!.GetValue<string>().ShouldBe("user");
        value["unitId"]!.GetValue<string>().ShouldBe("unit-7");
    }

    [Fact]
    public void TheReferenceVocabularyKnowsUsers()
    {
        var vocabulary = JsonNode.Parse(FieldDialect.Read("reference")!)!;
        vocabulary["properties"]!["refKind"]!["enum"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldContain("user");
        JsonNode.Parse(FieldDialect.Read("ui")!)!["properties"]!["unitId"].ShouldNotBeNull();
    }

    // ---- shape (both engines) -----------------------------------------------------------------------------------

    [Theory]
    [InlineData("""{ "editor": "u-1", "staff": ["u-1", "u-2"] }""", 0)]
    [InlineData("""{ "editor": null, "staff": [] }""", 0)]
    [InlineData("""{ "editor": "", "staff": ["u-1"] }""", 1)]
    [InlineData("""{ "editor": 7, "staff": [" ", "u-2"] }""", 2)]
    [InlineData("""{ "editor": { "id": "u-1" }, "staff": "u-1" }""", 2)]
    public void AUserValueIsAnIdText(string content, int problems)
    {
        var field = Snapshot(User(), User("staff", multiple: true));
        new ParityChecked().ValidateValues(field, Json(content), Json("{}")).Count.ShouldBe(problems);
    }

    // ---- members (the identity service) -------------------------------------------------------------------------

    private static async Task<List<ContentIssue>> Members(FieldSnapshot field, string content, IUserNames users)
    {
        var issues = new List<ContentIssue>();
        await UserReferences.CheckAsync([(new ContentNode(field.Key, field.Version, Json(content), Json("{}")), field, "")], users, issues, Ct);
        return issues;
    }

    private static IUserNames Tenant(params string[] members)
    {
        var users = Substitute.For<IUserNames>();
        users.ResolveAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<UserDisplayName>>(
                [.. call.Arg<IReadOnlyCollection<string>>().Where(members.Contains).Select(id => new UserDisplayName(id, $"Name of {id}"))]));
        return users;
    }

    [Fact]
    public async Task AnIdThatIsNotAMemberIsAnIssueAtItsValue()
    {
        var users = Tenant("u-1", "u-2");
        var field = Snapshot(User(), User("staff", multiple: true));

        var issues = await Members(field, """{ "editor": "u-1", "staff": ["u-2", "gone", "u-1"] }""", users);

        issues.ShouldHaveSingleItem().Path.ShouldBe("/content/staff/1");
        // one request for every id of the content, each id once
        await users.Received(1).ResolveAsync(Arg.Is<IReadOnlyCollection<string>>(ids => ids.Count == 3), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ContentWithoutUsersAsksNothing()
    {
        var users = Tenant();
        await Members(Snapshot(User()), """{ "editor": null }""", users);
        await Members(Snapshot(User()), """{ "editor": "" }""", users); // the shape check's to report
        await users.DidNotReceiveWithAnyArgs().ResolveAsync(default!, default);
    }

    [Fact]
    public async Task WhenNoOneCanSayEveryUserValueIsAnIssue()
    {
        var users = Substitute.For<IUserNames>();
        users.ResolveAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<UserDisplayName>>>(_ => throw new UserNamesUnavailableException("the identity service did not answer"));

        var issues = await Members(Snapshot(User(), User("staff", multiple: true)), """{ "editor": "u-1", "staff": ["u-2"] }""", users);

        issues.Select(i => i.Path).ShouldBe(["/content/editor", "/content/staff/0"]);
        issues.ShouldAllBe(i => i.Message.Contains("could not be checked"));
    }

    [Fact]
    public async Task ManyIdsGoInRequestsOfTheContractsSize()
    {
        var ids = Enumerable.Range(0, IUserNames.MaxIds + 5).Select(i => $"u-{i}").ToArray();
        var users = Tenant(ids);
        var content = new JsonObject { ["staff"] = new JsonArray([.. ids.Select(id => (JsonNode)id)]) }.ToJsonString();

        (await Members(Snapshot(User("staff", multiple: true)), content, users)).ShouldBeEmpty();
        await users.Received(2).ResolveAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>());
    }

    // ---- JSON-LD and the starters -------------------------------------------------------------------------------

    [Fact]
    public void JsonLdNeverCarriesAUserId()
    {
        // Even mapped to a schema.org property, a User value stays out (with placeholders too).
        var post = Publish("post.byline", new FieldDraft("Byline post", "Article", true,
            [
                new FieldProperty("headline", "Headline", PropertyKind.Text, Required: true, SchemaProperty: "headline"),
                new FieldProperty("editor", "Editor", PropertyKind.User, SchemaProperty: "editor")
            ], [], []), new Dictionary<string, int>());
        var root = new ContentNode(post.Key, post.Version, Json("""{ "headline": "Hi", "editor": "u-secret" }"""), Json("{}"));

        foreach (var placeholders in new[] { false, true })
        {
            var jsonLd = JsonLdBuilder.Build(root, (k, v) => k == post.Key && v == post.Version ? post : null,
                new JsonLdOptions(Placeholders: placeholders)).JsonLd;
            jsonLd["editor"].ShouldBeNull();
            jsonLd.ToJsonString().ShouldNotContain("u-secret");
        }
    }

    [Fact]
    public void EveryStarterPostHasOptionalStaffAuthorsBesideTheByline()
    {
        foreach (var post in StarterFields.All.Where(f => f.Draft.CanBeRoot))
        {
            var values = FieldRules.Check(post.Key, post.Draft).Properties;
            var staff = values.Single(p => p.Key == "staffAuthors");
            staff.Kind.ShouldBe(PropertyKind.User, post.Key);
            staff.Multiple.ShouldBeTrue();
            staff.Required.ShouldBeFalse();
            staff.SchemaProperty.ShouldBeNull();
            staff.Label.ShouldBe("Staff authors");
            values.Single(p => p.Key == "author").Kind.ShouldBe(PropertyKind.Text, post.Key); // the byline stays text
        }
    }
}
