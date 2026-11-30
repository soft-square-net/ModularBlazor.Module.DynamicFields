using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Validate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Create;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Delete;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Publish;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Fields;

public class FieldHandlers
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly IRepository<FieldDefinition> _fields = Substitute.For<IRepository<FieldDefinition>>();
    private readonly IReadRepository<FieldDefinition> _read = Substitute.For<IReadRepository<FieldDefinition>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly TestClock _clock = new();
    private readonly ILookupClient _lookups = Substitute.For<ILookupClient>();
    private readonly IUserNames _users = Substitute.For<IUserNames>();
    private readonly IOptions<DynamicFieldsOptions> _options = Options.Create(new DynamicFieldsOptions());
    private readonly TestTenant _tenant = new($"tenant-{Guid.NewGuid():N}");

    public FieldHandlers()
    {
        _access.UserId.Returns("author-1");
        _fields.ListAsync(Arg.Any<TakenUrlPrefixesSpec>(), Ct).Returns(new List<string>());
    }

    private static FieldDefinition Published(string key, FieldDraft draft, Dictionary<string, int>? children = null)
    {
        var field = FieldDefinition.Create(key, draft, "author-1", Now);
        field.Publish(children ?? new Dictionary<string, int>(), "author-1", Now);
        return field;
    }

    [Fact]
    public async Task CreateRefusesAKeyThatExists()
    {
        _fields.AnyAsync(Arg.Any<FieldByKeySpec>(), Ct).Returns(true);

        var result = await new CreateFieldHandler(_fields, _access, _clock).Handle(new CreateFieldCommand("block.image", Image()), Ct);

        result.Status.ShouldBe(ResultStatus.Conflict);
        await _fields.DidNotReceive().AddAsync(Arg.Any<FieldDefinition>(), Ct);
    }

    [Fact]
    public async Task CreateNeedsASignedInUser()
    {
        _access.UserId.Returns((string?)null);

        var result = await new CreateFieldHandler(_fields, _access, _clock).Handle(new CreateFieldCommand("block.image", Image()), Ct);

        result.Status.ShouldBe(ResultStatus.Unauthorized);
    }

    [Fact]
    public async Task PublishPinsEachChildToItsNewestVersion()
    {
        var post = FieldDefinition.Create("post.news", NewsPost(), "author-1", Now);
        var paragraph = Published("block.paragraph", Paragraph());
        paragraph.EditDraft(Paragraph() with { Title = "Body text" }, Now);
        paragraph.Publish(new Dictionary<string, int>(), "author-1", Now); // version 2
        _fields.FirstOrDefaultAsync(Arg.Any<FieldByKeySpec>(), Ct).Returns(post);
        _fields.ListAsync(Arg.Any<FieldsByKeysSpec>(), Ct).Returns([paragraph, Published("block.image", Image())]);

        var result = await new PublishFieldHandler(_fields, _access, _clock, _lookups, _options).Handle(new PublishFieldCommand("post.news", 0), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Field.Children.Select(c => (c.FieldKey, c.Version)).ShouldBe([("block.paragraph", 2), ("block.image", 1)]);
        await _fields.Received(1).UpdateAsync(post, Ct);
    }

    [Fact]
    public async Task PublishRefusesAPrefixAnotherPostFieldHas()
    {
        var post = FieldDefinition.Create("post.story", NewsPost(), "author-1", Now);
        _fields.FirstOrDefaultAsync(Arg.Any<FieldByKeySpec>(), Ct).Returns(post);
        _fields.ListAsync(Arg.Any<FieldsByKeysSpec>(), Ct).Returns([Published("block.paragraph", Paragraph()), Published("block.image", Image())]);
        _fields.ListAsync(Arg.Any<TakenUrlPrefixesSpec>(), Ct).Returns(["news"]);

        var handler = new PublishFieldHandler(_fields, _access, _clock, _lookups, _options);

        (await Should.ThrowAsync<DomainException>(() => handler.Handle(new PublishFieldCommand("post.story", 0), Ct).AsTask()))
            .Message.ShouldContain("'news' belongs to another published post field");
        await _fields.DidNotReceive().UpdateAsync(post, Ct);
    }

    private static FieldDraft Indexed(string name, IndexAs @as) => Image() with
    {
        Properties = [new FieldProperty("caption", "Caption", PropertyKind.Text, Index: new ValueIndex(@as, name))]
    };

    [Fact]
    public async Task PublishKeepsSearchNamesConsistentAcrossTheTenant()
    {
        var gallery = FieldDefinition.Create("block.gallery", Indexed("caption", IndexAs.Text), "author-1", Now);
        _fields.FirstOrDefaultAsync(Arg.Any<FieldByKeySpec>(), Ct).Returns(gallery);
        _fields.ListAsync(Arg.Any<PublishedFieldsSpec>(), Ct).Returns([Published("block.image", Indexed("caption", IndexAs.Keyword))]);
        var handler = new PublishFieldHandler(_fields, _access, _clock, _lookups, _options);

        (await Should.ThrowAsync<DomainException>(() => handler.Handle(new PublishFieldCommand("block.gallery", 0), Ct).AsTask()))
            .Message.ShouldContain("'caption' is indexed as Keyword by 'block.image'");

        gallery.EditDraft(Indexed("caption", IndexAs.Keyword), Now);
        var result = await handler.Handle(new PublishFieldCommand("block.gallery", 1), Ct);
        result.IsSuccess.ShouldBeTrue();
        result.Value.Field.Dialect.ShouldBe(FieldDialect.Uri);
        result.Value.Schema.GetProperty("properties").GetProperty("content").GetProperty("properties").GetProperty("caption")
            .GetProperty("x-index").GetProperty("as").GetString().ShouldBe("keyword");
    }

    [Fact]
    public async Task PublishAppliesTheTenantCapFromTheSettings()
    {
        _fields.FirstOrDefaultAsync(Arg.Any<FieldByKeySpec>(), Ct).Returns(FieldDefinition.Create("block.gallery", Indexed("gallery", IndexAs.Text), "author-1", Now));
        _fields.ListAsync(Arg.Any<PublishedFieldsSpec>(), Ct).Returns([Published("block.image", Indexed("caption", IndexAs.Keyword))]);
        var options = Options.Create(new DynamicFieldsOptions { MaxIndexedNames = 1 });

        (await Should.ThrowAsync<DomainException>(() =>
                new PublishFieldHandler(_fields, _access, _clock, _lookups, options).Handle(new PublishFieldCommand("block.gallery", 0), Ct).AsTask()))
            .Message.ShouldContain("at most 1 Search names");
    }

    [Fact]
    public async Task PublishReadsTheTenantsFieldsOnlyWhenTheDraftIndexesAValue()
    {
        _fields.FirstOrDefaultAsync(Arg.Any<FieldByKeySpec>(), Ct).Returns(FieldDefinition.Create("block.image", Image(), "author-1", Now));

        (await new PublishFieldHandler(_fields, _access, _clock, _lookups, _options).Handle(new PublishFieldCommand("block.image", 0), Ct))
            .IsSuccess.ShouldBeTrue();
        await _fields.DidNotReceive().ListAsync(Arg.Any<PublishedFieldsSpec>(), Ct);
    }

    [Fact]
    public async Task PublishWithAStaleVersionIsAConflict()
    {
        _fields.FirstOrDefaultAsync(Arg.Any<FieldByKeySpec>(), Ct).Returns(FieldDefinition.Create("block.image", Image(), "author-1", Now));

        var result = await new PublishFieldHandler(_fields, _access, _clock, _lookups, _options).Handle(new PublishFieldCommand("block.image", 7), Ct);

        result.Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task APublishedFieldCannotBeDeleted()
    {
        _fields.FirstOrDefaultAsync(Arg.Any<FieldByKeySpec>(), Ct).Returns(Published("block.image", Image()));

        var result = await new DeleteFieldHandler(_fields).Handle(new DeleteFieldCommand("block.image", 1), Ct);

        result.Status.ShouldBe(ResultStatus.Conflict);
        await _fields.DidNotReceive().DeleteAsync(Arg.Any<FieldDefinition>(), Ct);
    }

    [Fact]
    public async Task ValidateResolvesTheFieldsTheTreeNames()
    {
        _read.ListAsync(Arg.Any<FieldsByKeysSpec>(), Ct).Returns([
            Published("block.paragraph", Paragraph()),
            Published("block.image", Image()),
            Published("post.news", NewsPost(), new() { ["block.paragraph"] = 1, ["block.image"] = 1 })
        ]);
        var handler = new ValidateContentHandler(_read, _lookups, _users, new ParityChecked(), _tenant);

        (await handler.Handle(new ValidateContentQuery(Post()), Ct)).Value.Valid.ShouldBeTrue();

        var report = (await handler.Handle(new ValidateContentQuery(Post() with { Content = Json("{}") }), Ct)).Value;
        report.Valid.ShouldBeFalse();
        report.Issues.ShouldHaveSingleItem().Path.ShouldBe("/content/headline");
    }
}
