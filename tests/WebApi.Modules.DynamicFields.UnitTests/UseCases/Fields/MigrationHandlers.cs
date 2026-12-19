using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Migration;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Fields;

/// <summary>The check and dry run of a field-version migration spec (proposal #22): which versions, and what a sample becomes.</summary>
public sealed class MigrationHandlers
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly IReadRepository<FieldDefinition> _fields = Substitute.For<IReadRepository<FieldDefinition>>();
    private readonly TestTenant _tenant = new($"tenant-{Guid.NewGuid():N}");
    private readonly FieldDefinition _quote;

    private static FieldDraft Quote() => StarterFields.Find("block.quote")!.Draft;

    private static FieldDraft Renamed() => Quote() with
    {
        Properties = [Quote().Properties[0], new FieldProperty("author", "Author", PropertyKind.Text), Quote().Properties[2]]
    };

    private static readonly FieldMigrationSpec RenameSaidBy = new(1, [new MigrationOp(MigrationOps.Rename, From: "saidBy", To: "author")]);

    public MigrationHandlers()
    {
        _quote = FieldDefinition.Create("block.quote", Quote(), "author-1", Now);
        _quote.Publish(new Dictionary<string, int>(), "author-1", Now);
        _quote.EditDraft(Renamed(), Now);
        _fields.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Ct).Returns(_quote);
    }

    private CheckFieldMigrationHandler Check() => new(_fields);

    private DryRunFieldMigrationHandler DryRun() => new(_fields, new SchemaContentValidator(), _tenant);

    [Fact]
    public async Task TheDraftIsTheDefaultTarget()
    {
        var result = await Check().Handle(new CheckFieldMigrationQuery("block.quote", RenameSaidBy), Ct);
        result.IsSuccess.ShouldBeTrue();
        result.Value.Valid.ShouldBeTrue(string.Join("; ", result.Value.Issues.Select(i => i.Code)));

        var stale = await Check().Handle(new CheckFieldMigrationQuery("block.quote", RenameSaidBy with { FromVersion = 2 }, "draft"), Ct);
        stale.Value.Issues.Single().Code.ShouldBe("migration-from-version");
    }

    [Fact]
    public async Task APublishedVersionIsCheckedAgainstTheOneBefore()
    {
        _quote.Publish(new Dictionary<string, int>(), "author-1", Now);

        var result = await Check().Handle(new CheckFieldMigrationQuery("block.quote", RenameSaidBy, "2"), Ct);
        result.Value.Valid.ShouldBeTrue();
        (await Check().Handle(new CheckFieldMigrationQuery("block.quote", RenameSaidBy, "1"), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        (await Check().Handle(new CheckFieldMigrationQuery("block.quote", RenameSaidBy, "9"), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task AnUnknownFieldOrANeverPublishedOneIsRefused()
    {
        _fields.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Ct).Returns((FieldDefinition?)null);
        (await Check().Handle(new CheckFieldMigrationQuery("nope", RenameSaidBy), Ct)).Status.ShouldBe(ResultStatus.NotFound);

        _fields.FirstOrDefaultAsync(Arg.Any<FieldDetailSpec>(), Ct).Returns(FieldDefinition.Create("block.quote", Quote(), "a", Now));
        (await Check().Handle(new CheckFieldMigrationQuery("block.quote", RenameSaidBy), Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task ADryRunWithoutSamplesTriesOneMadeFromTheOldVersion()
    {
        var result = await DryRun().Handle(new DryRunFieldMigrationQuery("block.quote", new MigrationDryRun(RenameSaidBy)), Ct);

        result.Value.Check.Valid.ShouldBeTrue();
        var sample = result.Value.Samples.ShouldHaveSingleItem();
        sample.Node.Field.ShouldBe("block.quote");
        sample.Node.FieldVersion.ShouldBe(2);
        sample.Node.Content.TryGetProperty("author", out _).ShouldBeTrue();
        sample.Node.Content.TryGetProperty("saidBy", out _).ShouldBeFalse();
        sample.Report.Changes.Single().ShouldBe(new MigrationChange(0, "rename", "/content/saidBy", "/content/author"));
        sample.Issues.ShouldBeEmpty();
    }

    [Fact]
    public async Task ADryRunReportsWhatTheTargetVersionRefuses()
    {
        var stored = new ContentNode("block.quote", 1, JsonDocument.Parse("""{"text":"Hi","saidBy":"Ada","x":1}""").RootElement.Clone(), default);
        var result = await DryRun().Handle(new DryRunFieldMigrationQuery("block.quote",
            new MigrationDryRun(new FieldMigrationSpec(1, []), [stored])), Ct);

        result.Value.Check.Issues.Single().Code.ShouldBe("migration-left-over");
        var sample = result.Value.Samples.Single();
        sample.Report.Changed.ShouldBeFalse();
        sample.Issues.Select(i => i.Path).ShouldBe(["/content/saidBy", "/content/x"], ignoreOrder: true);
    }

    [Fact]
    public async Task TheApplyWarningsComeInTheRequestsLanguage()
    {
        var stored = new ContentNode("block.quote", 1, JsonDocument.Parse("""{"text":"Hi","saidBy":"Ada","author":"B"}""").RootElement.Clone(), default);
        var ui = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("ar");
        try
        {
            var result = await DryRun().Handle(new DryRunFieldMigrationQuery("block.quote", new MigrationDryRun(RenameSaidBy, [stored])), Ct);
            var warning = result.Value.Samples.Single().Report.Warnings.Single();
            warning.Code.ShouldBe("migration-target-taken");
            warning.Message.ShouldBe("«/content/author» تحمل قيمة بالفعل، لذا تُركت «saidBy» في مكانها.");
        }
        finally { System.Globalization.CultureInfo.CurrentUICulture = ui; }
    }

    [Fact]
    public async Task TooManySamplesAreRefused()
    {
        var samples = Enumerable.Repeat(new ContentNode("block.quote", 1, default, default), DryRunFieldMigrationHandler.MaxSamples + 1).ToList();
        (await DryRun().Handle(new DryRunFieldMigrationQuery("block.quote", new MigrationDryRun(RenameSaidBy, samples)), Ct))
            .Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void TheSampleOfEveryStarterFieldIsValidForItsVersion()
    {
        var validator = new SchemaContentValidator();
        foreach (var starter in StarterFields.All.Where(s => s.Draft.Children.Count == 0))
        {
            var field = FieldDefinition.Create(starter.Key, starter.Draft, "a", Now);
            var version = field.Publish(new Dictionary<string, int>(), "a", Now).Snapshot;
            var sample = MigrationSamples.Of(version);
            validator.ValidateValues(version, sample.Content, sample.Style).Where(i => i.Code is not ("embed-provider" or "embed-address"))
                .ShouldBeEmpty(starter.Key);
        }
    }
}
