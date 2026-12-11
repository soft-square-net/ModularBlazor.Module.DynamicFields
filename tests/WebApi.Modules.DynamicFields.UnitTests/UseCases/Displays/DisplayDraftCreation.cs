using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate.DisplaySamples;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Displays;

/// <summary>
/// <c>POST /fields/{key}/displays</c>, the template library's "save the current look as a template" (the dialog
/// save-display-draft): dynamicfields.displays.draft is enough to create a draft, never to overwrite or publish, and
/// the library metadata is kept and listed.
/// </summary>
public sealed class DisplayDraftCreation
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly IReadRepository<FieldDefinition> _fields = Substitute.For<IReadRepository<FieldDefinition>>();
    private readonly IRepository<FieldDisplay> _displays = Substitute.For<IRepository<FieldDisplay>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly TestClock _clock = new();
    private readonly ISeoAmpSource _seo = Substitute.For<ISeoAmpSource>();
    private readonly FieldDefinition _image;

    public DisplayDraftCreation()
    {
        _access.UserId.Returns("designer-1");
        _seo.ReadAsync(Arg.Any<CancellationToken>()).Returns(SeoAmp.Absent);
        _image = FieldDefinition.Create("block.image", Image(), "author-1", Now);
        _image.Publish(new Dictionary<string, int>(), "author-1", Now);
        _fields.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Ct).Returns(_image);
        _displays.ListAsync(Arg.Any<DisplaysOfFieldSpec>(), Ct).Returns([]);
    }

    private void Holds(params string[] permissions) =>
        _access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(c => permissions.Contains(c.Arg<string>()));

    private CreateDisplayDraftHandler Handler =>
        new(_fields, _displays, _access, _clock,
            new TenantAmp(_seo, new TenantAmpCache(), _clock, Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance), new TestTenant("acme"));

    private static DisplayDraft Template() => ImageCard() with
    {
        Title = new Dictionary<string, string> { ["ar"] = "جنبًا إلى جنب", ["en"] = "Side by side" },
        Description = new Dictionary<string, string> { ["ar"] = "الصورة بجانب النص", ["en"] = "The image beside the text" },
        Tags = ["Long read", "photo", "photo", "مقال-طويل"]
    };

    [Fact]
    public async Task AUserWithoutEitherPermissionIsRefused()
    {
        Holds(DynamicFieldsPermissions.Read);

        var result = await Handler.Handle(new CreateDisplayDraftCommand("block.image", null, Template()), Ct);

        result.Status.ShouldBe(ResultStatus.Forbidden);
        await _displays.DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task TheDraftPermissionCreatesADraftWithAKeyFromTheEnglishTitle()
    {
        Holds(DynamicFieldsPermissions.Read, DynamicFieldsPermissions.DisplaysDraft);

        var result = await Handler.Handle(new CreateDisplayDraftCommand("block.image", null, Template()), Ct);

        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.ValidationErrors.Select(e => e.ErrorMessage)));
        result.Value.Key.ShouldBe("side-by-side");
        result.Value.IsDraft.ShouldBeTrue();
        result.Value.LatestRevision.ShouldBe(0);
        result.Value.Tags.ShouldBe(["long-read", "photo", "مقال-طويل"]);
        result.Value.Description!["ar"].ShouldBe("الصورة بجانب النص");
        await _displays.Received(1).AddAsync(Arg.Is<FieldDisplay>(d => d.Key == "side-by-side" && d.CreatedBy == "designer-1"
            && d.Tags == "|long-read|photo|مقال-طويل|" && d.Views == "|default|amp|" && d.PublishedTitleAr == "جنبًا إلى جنب"), Ct);
    }

    [Fact]
    public async Task ATakenKeyGetsANumberAndAGivenTakenKeyIsAConflict()
    {
        Holds(DynamicFieldsPermissions.DisplaysDraft);
        var taken = FieldDisplay.Create(DisplayRules.Check("block.image", "side-by-side", ImageCard(), [_image.GetVersion(1)!.Snapshot]), "x", Now);
        _displays.ListAsync(Arg.Any<DisplaysOfFieldSpec>(), Ct).Returns([taken]);

        (await Handler.Handle(new CreateDisplayDraftCommand("block.image", null, Template()), Ct)).Value.Key.ShouldBe("side-by-side-2");
        (await Handler.Handle(new CreateDisplayDraftCommand("block.image", "side-by-side", Template()), Ct)).Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task OnlyTheFullPermissionMayCreateAPageDisplay()
    {
        Holds(DynamicFieldsPermissions.DisplaysDraft);
        (await Handler.Handle(new CreateDisplayDraftCommand("block.image", "full-visual", Template()), Ct)).Status.ShouldBe(ResultStatus.Forbidden);

        Holds(DynamicFieldsPermissions.Displays);
        (await Handler.Handle(new CreateDisplayDraftCommand("block.image", "card", Template()), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Side by side", "side-by-side")]
    [InlineData("  2 columns!  ", "columns")]
    [InlineData("Full", "full")] // "full" alone is a page key: falls back below
    [InlineData(null, "template")]
    public void KeysComeFromTheEnglishTitle(string? english, string expected)
    {
        var title = new Dictionary<string, string> { ["ar"] = "قالب" };
        if (english is not null) title["en"] = english;
        var key = DisplayKeys.From(title);
        if (expected == "full") key.ShouldBe("template");
        else key.ShouldBe(expected);
    }

    [Fact]
    public void BadTagsAndABadPreviewImageAreErrors()
    {
        var check = DisplayRules.Check("block.image", "card", ImageCard() with { Tags = ["ok", "no!pe"], PreviewAssetId = "not-a-guid" },
            [_image.GetVersion(1)!.Snapshot]);

        check.Errors.Select(e => e.Path).ShouldBe(["/tags/1", "/previewAssetId"], ignoreOrder: true);
    }

    [Fact]
    public void MetadataIsVersionedWithTheRevision()
    {
        var versions = new[] { _image.GetVersion(1)!.Snapshot };
        var display = FieldDisplay.Create(DisplayRules.Check("block.image", "card", Template(), versions), "designer-1", Now);
        var revision = display.Publish(DisplayRules.Check("block.image", "card", display.Draft, versions, publishing: true), "designer-1", Now);

        revision.Snapshot.Tags.ShouldBe(["long-read", "photo", "مقال-طويل"]);
        revision.Snapshot.Description!["en"].ShouldBe("The image beside the text");
        display.AmpReady.ShouldBeTrue();

        // A later draft changes nothing listed until it is published.
        display.SaveDraft(DisplayRules.Check("block.image", "card", display.Draft with { Tags = ["other"] }, versions), Now);
        display.Tags.ShouldBe("|long-read|photo|مقال-طويل|");
    }
}
