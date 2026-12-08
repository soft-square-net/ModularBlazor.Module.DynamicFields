using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Embeds;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>
/// The Embed kind (research #19): the provider catalog, its rules, both schemas, the shape check in both engines, the
/// provider check after them (the field's providers and the tenant's), the tenant settings, the oEmbed previews (fixed
/// endpoints, a timeout, plain text only, a cache) and the starter <c>block.embed</c>.
/// </summary>
public class EmbedFieldTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FieldDraft Draft(params FieldProperty[] properties) => new("Embed block", "WebPageElement", false, properties, [], []);

    private static FieldProperty Checked(FieldProperty p) => FieldRules.Check("block.embed-test", Draft(p)).Properties.Single();

    private static FieldProperty Embed(string key = "url", bool multiple = false, EmbedTarget? target = null, bool required = false) =>
        new(key, key == "url" ? "Address" : "Videos", PropertyKind.Embed, Required: required, Multiple: multiple, Embed: target);

    private static FieldSnapshot Snapshot(params FieldProperty[] properties) =>
        new("block.embed-test", 1, "Embed block", null, "WebPageElement", false, [.. properties.Select(Checked)], [], [], null);

    // ---- the provider catalog -----------------------------------------------------------------------------------

    [Theory]
    [InlineData("https://x.com/newsroom/status/1234567890123", "x", "1234567890123", "https://twitter.com/newsroom/status/1234567890123")]
    [InlineData("https://twitter.com/newsroom/status/1234567890123?s=20", "x", "1234567890123", "https://twitter.com/newsroom/status/1234567890123")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&t=42", "youtube", "dQw4w9WgXcQ", "https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", "youtube", "dQw4w9WgXcQ", "https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ", "youtube", "dQw4w9WgXcQ", "https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.instagram.com/p/CxYz123AbC/", "instagram", "CxYz123AbC", "https://www.instagram.com/p/CxYz123AbC/")]
    [InlineData("https://instagram.com/reel/CxYz123AbC", "instagram", "CxYz123AbC", "https://www.instagram.com/reel/CxYz123AbC/")]
    [InlineData("https://www.facebook.com/newsroom/videos/1234567890/", "facebook", "1234567890", "https://www.facebook.com/newsroom/videos/1234567890/")]
    [InlineData("https://www.facebook.com/watch/?v=1234567890", "facebook", "1234567890", "https://www.facebook.com/watch/?v=1234567890")]
    public void AnAddressNamesItsProviderAndItem(string url, string provider, string id, string canonical)
    {
        var match = EmbedProviders.Match(url).ShouldNotBeNull();
        (match.Provider.Key, match.Id, match.Url).ShouldBe((provider, id, canonical));
    }

    [Theory]
    [InlineData("http://www.youtube.com/watch?v=dQw4w9WgXcQ")] // not https
    [InlineData("https://www.youtube.com/watch?v=short")]
    [InlineData("https://www.youtube.com/channel/UC123")]
    [InlineData("https://x.com/newsroom")]
    [InlineData("https://evil.example/status/1234567890")]
    [InlineData("https://user:pass@x.com/a/status/1")]
    [InlineData("https://www.youtube.com:8443/watch?v=dQw4w9WgXcQ")]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a url")]
    public void OtherAddressesAreNotEmbeds(string url) => EmbedProviders.Match(url).ShouldBeNull();

    [Fact]
    public void TheIframeEntryTakesOnlyListedHostsAndBuildsNoOtherAddress()
    {
        EmbedProviders.Match("https://maps.example.test/embed?q=1").ShouldBeNull();
        var match = EmbedProviders.Match("https://maps.example.test/embed?q=1", ["example.test"]).ShouldNotBeNull();
        match.Provider.Key.ShouldBe("iframe");
        match.FrameUrl.ShouldBe("https://maps.example.test/embed?q=1");
        EmbedProviders.Match("https://example.test.evil.example/", ["example.test"]).ShouldBeNull();
        EmbedProviders.Defaults.ShouldBe(["x", "youtube", "instagram", "facebook"]);
    }

    [Fact]
    public void ThePlayersArePrivacyFriendly()
    {
        EmbedProviders.Match("https://youtu.be/dQw4w9WgXcQ")!.FrameUrl.ShouldBe("https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ");
        EmbedProviders.Match("https://x.com/a/status/1234567890")!.FrameUrl.ShouldEndWith("&dnt=true");
    }

    // ---- rules --------------------------------------------------------------------------------------------------

    [Fact]
    public void ProvidersAreKnownKeysListedOnceAndEmptyMeansAny()
    {
        Checked(Embed()).Embed.ShouldNotBeNull().Providers.ShouldBeNull();
        Checked(Embed(target: new([" YouTube", "x"]))).Embed!.Providers.ShouldBe(["youtube", "x"]);
        Checked(Embed(target: new([]))).Embed!.Providers.ShouldBeNull();
        Should.Throw<DomainException>(() => Checked(Embed(target: new(["vimeo"]))));
        Should.Throw<DomainException>(() => Checked(Embed(target: new(["x", "X"]))));
    }

    [Fact]
    public void OnlyAnEmbedHasProvidersAndItHasNoSchemaOrgProperty()
    {
        Should.Throw<DomainException>(() => Checked(new FieldProperty("link", "Link", PropertyKind.Url, Embed: new())));
        Should.Throw<DomainException>(() => Checked(Embed() with { SchemaProperty = "embedUrl" }));
        Should.Throw<DomainException>(() => Checked(Embed() with { MaxLength = 10 }));
    }

    [Fact]
    public void ADisplayShowsAnEmbedOrALinkAndSearchIndexesItAsAKeyword()
    {
        DisplayNodeKinds.AsFor[PropertyKind.Embed].ShouldBe(["embed", "link"]);
        Checked(Embed() with { Index = new ValueIndex(IndexAs.Keyword) }).Index!.As.ShouldBe(IndexAs.Keyword);
        Should.Throw<DomainException>(() => Checked(Embed() with { Index = new ValueIndex(IndexAs.Text) }));
    }

    // ---- schemas ------------------------------------------------------------------------------------------------

    [Fact]
    public void TheJsonSchemaSaysItIsAnEmbedWithItsProviders()
    {
        var value = FieldJsonSchema.Content(Snapshot(Embed(target: new(["youtube"]))))["properties"]!["url"]!;
        value["type"]!.GetValue<string>().ShouldBe("string");
        value["format"]!.GetValue<string>().ShouldBe("uri");
        value["x-embed"]!.GetValue<bool>().ShouldBeTrue();
        value["x-embed-providers"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["youtube"]);
    }

    [Fact]
    public void TheDialectSchemaSaysItIsAnEmbedWithItsProviders()
    {
        var value = FieldSchemaCompiler.Compile(Snapshot(Embed(target: new(["x", "instagram"]))))["properties"]!["content"]!["properties"]!["url"]!;
        value["refKind"]!.GetValue<string>().ShouldBe("embed");
        value["maxLength"]!.GetValue<int>().ShouldBe(EmbedProviders.MaxUrlLength);
        value["providers"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["x", "instagram"]);
        var vocabulary = JsonNode.Parse(FieldDialect.Read("reference")!)!["properties"]!;
        vocabulary["refKind"]!["enum"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldContain("embed");
        vocabulary["providers"]!["items"]!["enum"]!.AsArray().Select(n => n!.GetValue<string>())
            .ShouldBe(EmbedProviders.All.Select(p => p.Key));
    }

    // ---- shape (both engines) -----------------------------------------------------------------------------------

    [Theory]
    [InlineData("""{ "url": "https://youtu.be/dQw4w9WgXcQ", "videos": ["https://x.com/a/status/1"] }""", 0)]
    [InlineData("""{ "url": "anything for the shape", "videos": [] }""", 0)]
    [InlineData("""{ "url": 5, "videos": ["https://x.com/a/status/1"] }""", 1)]
    [InlineData("""{ "url": "   ", "videos": "https://x.com/a/status/1" }""", 2)]
    public void AnEmbedIsAStringOfAnAddressesLength(string content, int problems)
    {
        var field = Snapshot(Embed(), Embed("videos", multiple: true));
        var issues = new ParityChecked().ValidateValues(field, Json(content), Json("{}"));
        issues.Count.ShouldBe(problems);
        if (problems > 0) issues.ShouldContain(i => i.Code == IssueCodes.NotEmbed.Code);
    }

    [Fact]
    public void ATooLongAddressAndAMissingRequiredOneAreIssuesInBothEngines()
    {
        var field = Snapshot(Embed(required: true));
        new ParityChecked().ValidateValues(field, Json("{}"), Json("{}")).ShouldHaveSingleItem().Code.ShouldBe(IssueCodes.Required.Code);
        var tooLong = $$"""{ "url": "https://youtu.be/{{new string('a', EmbedProviders.MaxUrlLength)}}" }""";
        new ParityChecked().ValidateValues(field, Json(tooLong), Json("{}")).ShouldHaveSingleItem().Code.ShouldBe(IssueCodes.NotEmbed.Code);
    }

    // ---- providers: the field's and the tenant's ----------------------------------------------------------------

    private static List<ContentIssue> Checked(FieldSnapshot field, string content, EmbedRules rules)
    {
        var issues = new List<ContentIssue>();
        EmbedReferences.Check([(new ContentNode(field.Key, field.Version, Json(content), Json("{}")), field, "")], rules, issues);
        return issues;
    }

    [Fact]
    public void AnAddressNoProviderHasIsAnIssueAtTheValue()
    {
        var issue = Checked(Snapshot(Embed()), """{ "url": "https://example.com/video" }""", EmbedRules.Defaults).ShouldHaveSingleItem();
        issue.Code.ShouldBe("embed-unknown");
        issue.Path.ShouldBe("/content/url");
        issue.Args!["url"].ShouldBe("https://example.com/video");
    }

    [Fact]
    public void AProviderTheFieldDoesNotTakeIsAnIssue()
    {
        var issue = Checked(Snapshot(Embed("videos", multiple: true, target: new(["youtube"]))),
            """{ "videos": ["https://youtu.be/dQw4w9WgXcQ", "https://x.com/a/status/1234567890"] }""", EmbedRules.Defaults).ShouldHaveSingleItem();
        issue.Code.ShouldBe("embed-not-in-field");
        issue.Path.ShouldBe("/content/videos/1");
        issue.Args!["providers"].ShouldBe("YouTube");
        issue.Args["provider"].ShouldBe("X");
    }

    [Fact]
    public void AProviderTheTenantDoesNotAllowIsAnIssueAndTheIframeIsOffByDefault()
    {
        var options = new EmbedOptions { IframeHosts = "example.test", Tenants = { ["acme"] = "youtube" } };
        var acme = EmbedPolicy.For(options, "acme");
        acme.Allowed.ShouldBe(["youtube"]);
        Checked(Snapshot(Embed()), """{ "url": "https://x.com/a/status/1234567890" }""", acme).ShouldHaveSingleItem().Code.ShouldBe("embed-not-allowed");

        var other = EmbedPolicy.For(options, "globex");
        other.Allowed.ShouldBe(["x", "youtube", "instagram", "facebook"], ignoreOrder: true);
        Checked(Snapshot(Embed()), """{ "url": "https://maps.example.test/embed" }""", other).ShouldHaveSingleItem().Code.ShouldBe("embed-not-allowed");

        var withIframe = EmbedPolicy.For(new EmbedOptions { Providers = "iframe, unknown", IframeHosts = "example.test" }, null);
        withIframe.Allowed.ShouldBe(["iframe"]);
        Checked(Snapshot(Embed()), """{ "url": "https://maps.example.test/embed" }""", withIframe).ShouldBeEmpty();
    }

    [Fact]
    public void TheProviderIssuesHaveArabicTexts()
    {
        var issue = In("ar", () => EmbedReferences.Problem(Checked(Embed()), "https://example.com/x", EmbedRules.Defaults, "/content/url"))!;
        issue.Message.ShouldContain("ليس عنوان منشور أو فيديو");
    }

    private static T In<T>(string culture, Func<T> run)
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new(culture);
        try { return run(); }
        finally { System.Globalization.CultureInfo.CurrentUICulture = before; }
    }

    // ---- oEmbed previews ----------------------------------------------------------------------------------------

    private sealed class Provider(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public List<Uri> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(request.RequestUri!);
            return answer(request, ct);
        }
    }

    private sealed class Clients(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static OEmbedPreviews Previews(Provider provider, EmbedOptions? embeds = null) =>
        new(new Clients(provider), new MemoryCache(new MemoryCacheOptions()), Options.Create(new DynamicFieldsOptions { Embeds = embeds ?? new() { OEmbedTimeoutSeconds = 1 } }));

    private static HttpResponseMessage JsonAnswer(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task APreviewKeepsOnlyPlainTextAndAsksOnce()
    {
        var provider = new Provider((_, _) => Task.FromResult(JsonAnswer("""
            { "title": "The <script>budget</script>\n explained", "author_name": "Newsroom TV", "html": "<iframe src=\"https://evil.example\"></iframe>",
              "thumbnail_url": "https://i.ytimg.com/vi/dQw4w9WgXcQ/hqdefault.jpg", "thumbnail_width": 480, "thumbnail_height": 360 }
            """)));
        var previews = Previews(provider);

        var preview = await previews.PreviewAsync("https://youtu.be/dQw4w9WgXcQ", EmbedRules.Defaults, Ct);
        preview.Allowed.ShouldBeTrue();
        preview.Provider.ShouldBe("youtube");
        preview.CanonicalUrl.ShouldBe("https://www.youtube.com/watch?v=dQw4w9WgXcQ");
        preview.FrameUrl.ShouldBe("https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ");
        preview.Title.ShouldBe("The scriptbudget/script explained");
        preview.AuthorName.ShouldBe("Newsroom TV");
        preview.ThumbnailUrl.ShouldBe("https://i.ytimg.com/vi/dQw4w9WgXcQ/hqdefault.jpg");
        (preview.ThumbnailWidth, preview.ThumbnailHeight).ShouldBe((480, 360));
        System.Text.Json.JsonSerializer.Serialize(preview).ShouldNotContain("evil.example");

        await previews.PreviewAsync("https://www.youtube.com/watch?v=dQw4w9WgXcQ", EmbedRules.Defaults, Ct);
        var asked = provider.Asked.ShouldHaveSingleItem();
        asked.Host.ShouldBe("www.youtube.com");
        asked.AbsolutePath.ShouldBe("/oembed");
    }

    [Fact]
    public async Task ASlowProviderGivesAPreviewWithoutMetadata()
    {
        var provider = new Provider(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return JsonAnswer("{}");
        });
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var preview = await Previews(provider).PreviewAsync("https://x.com/a/status/1234567890", EmbedRules.Defaults, Ct);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
        preview.Allowed.ShouldBeTrue();
        preview.Provider.ShouldBe("x");
        preview.Title.ShouldBeNull();
    }

    [Fact]
    public async Task NothingIsAskedForUnknownOrNotAllowedAddressesNorWithoutAToken()
    {
        var provider = new Provider((_, _) => Task.FromResult(JsonAnswer("""{ "title": "t" }""")));
        var previews = Previews(provider);
        (await previews.PreviewAsync("https://example.com/v", EmbedRules.Defaults, Ct)).Code.ShouldBe("embed-unknown");
        var onlyX = new EmbedRules(new HashSet<string>(["x"]), []);
        (await previews.PreviewAsync("https://youtu.be/dQw4w9WgXcQ", onlyX, Ct)).Code.ShouldBe("embed-not-allowed");
        (await previews.PreviewAsync("https://www.instagram.com/p/CxYz123AbC/", EmbedRules.Defaults, Ct)).Title.ShouldBeNull();
        provider.Asked.ShouldBeEmpty();

        OEmbedPreviews.EndpointFor(EmbedProviders.Match("https://www.instagram.com/p/CxYz123AbC/")!, "app|token")
            .ShouldStartWith("https://graph.facebook.com/");
        OEmbedPreviews.EndpointFor(EmbedProviders.Match("https://a.example.test/", ["example.test"])!, "app|token").ShouldBeNull();
    }

    // ---- the starter block ---------------------------------------------------------------------------------------

    [Fact]
    public void TheStarterEmbedBlockIsInEveryBody()
    {
        var embed = StarterFields.Find(StarterFields.Embed).ShouldNotBeNull().Draft;
        var url = embed.Properties.First();
        (url.Key, url.Kind, url.Required).ShouldBe(("url", PropertyKind.Embed, true));
        FieldRules.Check(StarterFields.Embed, embed).Properties.Count.ShouldBe(2);
        StarterFields.BodyContentKeys.ShouldContain(StarterFields.Embed);
        StarterFields.Find(StarterFields.Body)!.Draft.Children.Select(c => c.FieldKey).ShouldContain(StarterFields.Embed);
    }
}
