using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.Comparison;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Compare;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate.DisplaySamples;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Fields;

/// <summary>R4: GET /fields/{key}/compare and GET /fields/{key}/displays/{display}/compare.</summary>
public class CompareHandlers
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly IReadRepository<FieldDefinition> _fields = Substitute.For<IReadRepository<FieldDefinition>>();
    private readonly IReadRepository<FieldDisplay> _displays = Substitute.For<IReadRepository<FieldDisplay>>();
    private readonly FieldDefinition _image;

    public CompareHandlers()
    {
        _image = FieldDefinition.Create("block.image", Image(), "author-1", Now);
        _image.Publish(new Dictionary<string, int>(), "author-1", Now);
        _image.EditDraft(Image() with { Title = "Picture" }, Now);
        _image.Publish(new Dictionary<string, int>(), "author-2", Now.AddDays(1)); // version 2
        _image.EditDraft(Image() with { Title = "Photo", Properties = [.. Image().Properties.Where(p => p.Key != "credit")] }, Now);
        _fields.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Ct).Returns(_image);
    }

    private CompareFieldVersionsHandler Fields => new(_fields);

    [Fact]
    public async Task TwoVersionsComeWithTheirDefinitionsAndSchemas()
    {
        var result = await Fields.Handle(new CompareFieldVersionsQuery("block.image", "1", "latest"), Ct);

        result.IsSuccess.ShouldBeTrue();
        var c = result.Value;
        c.From.ShouldSatisfyAllConditions(s => s.Number.ShouldBe(1), s => s.IsDraft.ShouldBeFalse(), s => s.PublishedBy.ShouldBe("author-1"));
        c.To.ShouldSatisfyAllConditions(s => s.Number.ShouldBe(2), s => s.Side.ShouldBe("latest"), s => s.PublishedBy.ShouldBe("author-2"));
        c.To.Definition.GetProperty("title").GetString().ShouldBe("Picture");
        c.To.Schema.GetProperty("$id").GetString()!.ShouldContain("block.image");
        c.Changes.ShouldHaveSingleItem().Aspect.ShouldBe("title");
    }

    [Fact]
    public async Task TheDraftIsASideAndCompilesAsTheNextVersion()
    {
        var result = await Fields.Handle(new CompareFieldVersionsQuery("block.image", null, "draft"), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.To.ShouldSatisfyAllConditions(s => s.IsDraft.ShouldBeTrue(), s => s.Number.ShouldBe(3), s => s.PublishedAt.ShouldBeNull());
        result.Value.To.Schema.ValueKind.ShouldBe(JsonValueKind.Object);
        result.Value.Changes.Select(c => (c.Area, c.Op)).ShouldBe(
            [(ChangeArea.Basics, ChangeOp.Changed), (ChangeArea.Value, ChangeOp.Removed)], ignoreOrder: true);
    }

    [Theory]
    [InlineData("9", "latest", ResultStatus.NotFound)]
    [InlineData("one", "latest", ResultStatus.Invalid)]
    [InlineData("1", "-2", ResultStatus.Invalid)]
    public async Task ABadSideIsRefused(string from, string to, ResultStatus status)
    {
        (await Fields.Handle(new CompareFieldVersionsQuery("block.image", from, to), Ct)).Status.ShouldBe(status);
    }

    [Fact]
    public async Task AnUnknownFieldIsNotFound()
    {
        _fields.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Ct).Returns((FieldDefinition?)null);

        (await Fields.Handle(new CompareFieldVersionsQuery("block.none", "1", "2"), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task ANeverPublishedFieldComparesItsDraftOnly()
    {
        var fresh = FieldDefinition.Create("block.new", Image(), "author-1", Now);
        _fields.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Ct).Returns(fresh);

        (await Fields.Handle(new CompareFieldVersionsQuery("block.new", "draft", "draft"), Ct)).IsSuccess.ShouldBeTrue();
        (await Fields.Handle(new CompareFieldVersionsQuery("block.new", "latest", "draft"), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task DisplayRevisionsAndTheDraftAreCompared()
    {
        var snapshot = _image.GetVersion(1)!.Snapshot;
        var display = FieldDisplay.Create(DisplayRules.Check("block.image", "card", ImageCard(), [snapshot]), "designer-1", Now);
        display.Publish(DisplayRules.Check("block.image", "card", display.Draft, [snapshot], publishing: true), "designer-1", Now);
        // The editor sends the draft back with the ids the first save gave its nodes.
        display.SaveDraft(DisplayRules.Check("block.image", "card", display.Draft with { Title = new Dictionary<string, string> { ["en"] = "Tile" } }, [snapshot]), Now);
        _displays.FirstOrDefaultAsync(Arg.Any<DisplayDetailSpec>(), Ct).Returns(display);

        var result = await new CompareDisplayRevisionsHandler(_displays).Handle(new CompareDisplayRevisionsQuery("block.image", "card", "latest", "draft"), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.From.Revision.ShouldBe(1);
        result.Value.To.IsDraft.ShouldBeTrue();
        result.Value.To.Definition.GetProperty("trees").GetProperty("default").GetProperty("kind").GetString().ShouldBe("stack");
        result.Value.Changes.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            c => c.Aspect.ShouldBe("title"),
            c => c.From.ShouldBe("""{"en":"Card","ar":"بطاقة"}"""));
        (await new CompareDisplayRevisionsHandler(_displays).Handle(new CompareDisplayRevisionsQuery("block.image", "card", "4", "draft"), Ct))
            .Status.ShouldBe(ResultStatus.NotFound);
        (await new CompareDisplayRevisionsHandler(_displays).Handle(new CompareDisplayRevisionsQuery("block.image", "card", "x", "draft"), Ct))
            .Status.ShouldBe(ResultStatus.Invalid);
    }
}
