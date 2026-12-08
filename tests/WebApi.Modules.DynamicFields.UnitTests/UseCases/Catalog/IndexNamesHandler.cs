using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Catalog;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Catalog;

/// <summary>GET /catalog/index-names: the tenant's Search names for the builder's shared-name hints.</summary>
public class IndexNamesHandler
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly IReadRepository<FieldDefinition> _fields = Substitute.For<IReadRepository<FieldDefinition>>();

    private static FieldDraft Draft(string title, params FieldProperty[] properties) => new(title, "CreativeWork", CanBeRoot: false, properties, [], []);

    private static FieldDefinition Published(string key, params FieldDraft[] versions)
    {
        var field = FieldDefinition.Create(key, versions[0], "author-1", Now);
        field.Publish(new Dictionary<string, int>(), "author-1", Now);
        foreach (var next in versions.Skip(1))
        {
            field.EditDraft(next, Now);
            field.Publish(new Dictionary<string, int>(), "author-1", Now);
        }
        return field;
    }

    [Fact]
    public async Task ListsTheNewestVersionsNamesWithTheirValuesAndCountsEveryNameEver()
    {
        var news = Published("block.news",
            Draft("News v1", new FieldProperty("tag", "Tag", PropertyKind.Keyword, Index: new ValueIndex(IndexAs.Keyword, "old-tag"))),
            Draft("News", new FieldProperty("tag", "Tag", PropertyKind.Keyword, Index: new ValueIndex(IndexAs.Keyword, "topic", Facet: true)),
                new FieldProperty("score", "Score", PropertyKind.Integer, Index: new ValueIndex(IndexAs.Number, Sort: true)),
                new FieldProperty("note", "Note", PropertyKind.Text)));
        var story = Published("block.story", Draft("Story", new FieldProperty("topic", "Topic", PropertyKind.Choice, Options: ["a", "b"], Index: new ValueIndex(IndexAs.Keyword, "topic"))));
        _fields.ListAsync(Arg.Any<PublishedFieldsSpec>(), Ct).Returns([story, news]);

        var result = await new ListIndexNamesHandler(_fields, Options.Create(new DynamicFieldsOptions { MaxIndexedNames = 50 })).Handle(new ListIndexNamesQuery(), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Uses.Select(u => (u.Name, u.FieldKey, u.ValueKey)).ShouldBe(
            [("block.news.score", "block.news", "score"), ("topic", "block.news", "tag"), ("topic", "block.story", "topic")]);
        var score = result.Value.Uses[0];
        (score.As, score.Sort, score.Facet, score.Kind, score.FieldTitle, score.ValueLabel).ShouldBe((IndexAs.Number, true, false, PropertyKind.Integer, "News", "Score"));
        result.Value.Uses[2].Kind.ShouldBe(PropertyKind.Choice);
        result.Value.NamesInUse.ShouldBe(3); // old-tag, topic, block.news.score: Search keeps a name once mapped
        result.Value.MaxNames.ShouldBe(50);
    }
}
