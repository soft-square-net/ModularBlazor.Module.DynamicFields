using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>
/// The check of a field-version migration spec against the two versions (proposal #22), and how publishing keeps it:
/// keys must exist, targets must not collide, nothing is left that the new version refuses, and what it requires is filled.
/// </summary>
public sealed class FieldMigrationRulesTests
{
    // Version 1: text (required), saidBy, source. The new draft renames saidBy to author and adds a required lang.
    private static FieldDraft Quote() => StarterFields.Find("block.quote")!.Draft;

    private static FieldDraft NewQuote(bool langRequired = true) => Quote() with
    {
        Properties =
        [
            Quote().Properties[0],
            new FieldProperty("author", "Author", PropertyKind.Text, SchemaProperty: "spokenByCharacter"),
            Quote().Properties[2],
            new FieldProperty("lang", "Language", PropertyKind.Choice, Required: langRequired, Options: ["ar", "en"])
        ]
    };

    private static FieldDefinition PublishedQuote()
    {
        var field = FieldDefinition.Create("block.quote", Quote(), "author-1", Now);
        field.Publish(new Dictionary<string, int>(), "author-1", Now);
        return field;
    }

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static ContentReport Check(params MigrationOp[] ops) =>
        FieldMigrationRules.Check(new FieldMigrationSpec(1, ops), FieldShape.Of(PublishedQuote().GetVersion(1)!.Snapshot), FieldShape.Of(NewQuote(), 2));

    private static readonly MigrationOp Rename = new(MigrationOps.Rename, From: "saidBy", To: "author");
    private static readonly MigrationOp Default = new(MigrationOps.SetDefault, To: "lang", Value: JsonDocument.Parse("\"ar\"").RootElement.Clone());

    [Fact]
    public void AGoodSpecIsValid()
    {
        var report = Check(Rename, Default);
        report.Valid.ShouldBeTrue(string.Join("; ", report.Issues.Select(i => $"{i.Path} {i.Code}")));
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void AValueLeftOverIsAnErrorAndARequiredValueNeedsADefault()
    {
        var report = Check();
        report.Issues.Select(i => i.Code).ShouldBe(["migration-left-over", "migration-needs-default"]);
        report.Issues[0].Args!["key"].ShouldBe("saidBy");
        report.Issues[1].Args!["label"].ShouldBe("Language");
    }

    [Fact]
    public void ADroppedRequiredValueNeedsADefault()
    {
        var report = Check(Rename, Default, new MigrationOp(MigrationOps.Drop, From: "text"));
        report.Issues.Single().Code.ShouldBe("migration-needs-default");
        Check(Rename, Default, new MigrationOp(MigrationOps.Drop, From: "text"),
            new MigrationOp(MigrationOps.SetDefault, To: "text", Value: Json("\"…\""))).Valid.ShouldBeTrue();
    }

    [Fact]
    public void ARequiredValueFromAnOptionalOneIsAWarningUntilADefaultFollows()
    {
        var spec = new FieldMigrationSpec(1, [Rename, Default, new MigrationOp(MigrationOps.Drop, From: "text"), new MigrationOp(MigrationOps.Move, From: "source", To: "text")]);
        var from = FieldShape.Of(PublishedQuote().GetVersion(1)!.Snapshot);
        var report = FieldMigrationRules.Check(spec, from, FieldShape.Of(NewQuote(), 2) with
        {
            Properties = [.. NewQuote().Properties.Where(p => p.Key != "source")]
        });
        report.Valid.ShouldBeTrue(string.Join("; ", report.Issues.Select(i => i.Code)));
        report.Warnings.Single().Code.ShouldBe("migration-may-be-missing");
        report.Warnings.Single().Args!["key"].ShouldBe("source");

        var withDefault = spec with { Ops = [.. spec.Ops, new MigrationOp(MigrationOps.SetDefault, To: "text", Value: Json("\"…\""))] };
        FieldMigrationRules.Check(withDefault, from, FieldShape.Of(NewQuote(), 2) with { Properties = [.. NewQuote().Properties.Where(p => p.Key != "source")] })
            .Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void AKeyReadMustBeThereAtThatStep()
    {
        var report = Check(Rename, Default, new MigrationOp(MigrationOps.Drop, From: "nope"), new MigrationOp(MigrationOps.Drop, From: "saidBy"));
        report.Issues.Select(i => (i.Path, i.Code)).ShouldBe([("/ops/2/from", "migration-no-value"), ("/ops/3/from", "migration-no-value")]);
    }

    [Fact]
    public void AKeyWrittenMustBeTheNewVersionsWrittenOnceAndFree()
    {
        Check(new MigrationOp(MigrationOps.Rename, From: "saidBy", To: "speaker"), Default).Issues.Select(i => i.Code)
            .ShouldContain("migration-not-in-new");
        Check(Rename, new MigrationOp(MigrationOps.Move, From: "source", To: "author"), Default).Issues.Select(i => i.Code)
            .ShouldContain("migration-target-twice");
        // text still holds its own value.
        Check(Rename, Default, new MigrationOp(MigrationOps.Move, From: "source", To: "text")).Issues.Select(i => (i.Path, i.Code))
            .ShouldContain(("/ops/2/to", "migration-target-kept"));
    }

    [Fact]
    public void MalformedOpsAreReportedWhereTheyAre()
    {
        var report = Check(Rename, Default,
            new MigrationOp("explode"),
            new MigrationOp(MigrationOps.Rename, From: "source", To: "x/y"),
            new MigrationOp(MigrationOps.Move, From: "source"),
            new MigrationOp(MigrationOps.Convert, From: "source", Kind: "color"),
            new MigrationOp(MigrationOps.SetDefault, To: "lang"),
            new MigrationOp(MigrationOps.Drop, From: "a//b"),
            new MigrationOp(MigrationOps.Drop, From: "source", Scope: "meta"),
            new MigrationOp(MigrationOps.Split, From: "source"));
        report.Issues.Select(i => (i.Path, i.Code)).ShouldBe([
            ("/ops/2/op", "migration-op-unknown"),
            ("/ops/3/to", "migration-rename-parent"),
            ("/ops/4/to", "migration-needs"),
            ("/ops/5/kind", "migration-kind-unknown"),
            ("/ops/6/value", "migration-needs"),
            ("/ops/7/from", "migration-path-invalid"),
            ("/ops/8/scope", "migration-scope-invalid"),
            ("/ops/9/into", "migration-needs")]);
    }

    [Fact]
    public void ADefaultMustBeOfTheValuesKind()
    {
        var report = Check(Rename, new MigrationOp(MigrationOps.SetDefault, To: "lang", Value: Json("3")));
        report.Issues.Single().Code.ShouldBe("migration-default-kind");
        report.Issues.Single().Args!["kind"].ShouldBe("text");
    }

    [Fact]
    public void TheSpecStartsFromTheVersionBefore()
    {
        var report = FieldMigrationRules.Check(new FieldMigrationSpec(3, [Rename, Default]), FieldShape.Of(PublishedQuote().GetVersion(1)!.Snapshot),
            FieldShape.Of(NewQuote(), 2));
        report.Issues.Single().ShouldSatisfyAllConditions(
            i => i.Path.ShouldBe("/fromVersion"),
            i => i.Code.ShouldBe("migration-from-version"),
            i => i.Args!["expected"].ShouldBe("1"));
    }

    [Fact]
    public void WrapNamesChildrenOfBothVersions()
    {
        var from = new FieldShape(1, [], [], ["block.paragraph", "block.image"]);
        var to = new FieldShape(2, [], [], ["block.body"]);
        FieldMigrationRules.Check(WellKnownMigrations.Body(1, ["block.paragraph", "block.image"], 1), from, to).Valid.ShouldBeTrue();
        FieldMigrationRules.Check(new FieldMigrationSpec(1, [new MigrationOp(MigrationOps.Wrap, Fields: ["block.video"], Field: "block.section")]), from, to)
            .Issues.Select(i => (i.Path, i.Code)).ShouldBe([
                ("/ops/0/version", "migration-needs"), ("/ops/0/field", "migration-child-new"), ("/ops/0/fields/0", "migration-child-old")]);
    }

    [Fact]
    public void StyleKeysAreCheckedToo()
    {
        var newDraft = NewQuote() with { Style = [Quote().Style[0] with { Key = "alignment" }, Quote().Style[1]] };
        var from = FieldShape.Of(PublishedQuote().GetVersion(1)!.Snapshot);
        FieldMigrationRules.Check(new FieldMigrationSpec(1, [Rename, Default]), from, FieldShape.Of(newDraft, 2))
            .Issues.Single().Args!["key"].ShouldBe($"style/{Quote().Style[0].Key}");
        FieldMigrationRules.Check(new FieldMigrationSpec(1, [Rename, Default,
            new MigrationOp(MigrationOps.Rename, From: Quote().Style[0].Key, To: "alignment", Scope: MigrationScopes.Style)]), from, FieldShape.Of(newDraft, 2))
            .Valid.ShouldBeTrue();
    }

    [Fact]
    public void TheShapeIsCheckedWhenTheDraftIsSaved()
    {
        Should.Throw<DomainException>(() => FieldRules.Check("block.quote", Quote() with { Migration = new FieldMigrationSpec(0, []) }));
        Should.Throw<DomainException>(() => FieldRules.Check("block.quote", Quote() with { Migration = new FieldMigrationSpec(1, [new MigrationOp("explode")]) }))
            .Message.ShouldContain("explode");
        Should.Throw<DomainException>(() => FieldRules.Check("block.quote",
            Quote() with { Migration = new FieldMigrationSpec(1, [.. Enumerable.Repeat(Rename, FieldMigrationRules.MaxOps + 1)]) }));
        // An incomplete op is kept in the draft; publishing checks it against the versions.
        FieldRules.Check("block.quote", Quote() with { Migration = new FieldMigrationSpec(1, [new MigrationOp(MigrationOps.Rename)]) })
            .Migration!.Ops.Single().Op.ShouldBe(MigrationOps.Rename);
    }

    [Fact]
    public void PublishingKeepsTheSpecWithTheVersionAndClearsTheDraft()
    {
        var field = PublishedQuote();
        field.EditDraft(NewQuote() with { Migration = new FieldMigrationSpec(1, [Rename, Default]) }, Now);

        var version = field.Publish(new Dictionary<string, int>(), "editor-1", Now);

        version.Snapshot.Migration!.Ops.Select(o => o.Op).ShouldBe([MigrationOps.Rename, MigrationOps.SetDefault]);
        var stored = JsonSerializer.Deserialize<FieldSnapshot>(version.SnapshotJson, FieldJson.Options)!;
        stored.Migration!.FromVersion.ShouldBe(1);
        stored.Migration.Ops[1].Value!.Value.GetString().ShouldBe("ar");
        field.Draft.Migration.ShouldBeNull();
        field.DraftJson.ShouldNotContain("migration");
        field.HasDraftChanges.ShouldBeFalse();

        // The next version starts without one, and the old version keeps its own.
        field.EditDraft(field.Draft with { Title = "Quotation" }, Now);
        field.Publish(new Dictionary<string, int>(), "editor-1", Now).Snapshot.Migration.ShouldBeNull();
        field.GetVersion(2)!.Snapshot.Migration.ShouldNotBeNull();
    }

    [Fact]
    public void PublishingRefusesABadSpecAndAFirstVersionsSpec()
    {
        var field = PublishedQuote();
        field.EditDraft(NewQuote() with { Migration = new FieldMigrationSpec(1, [Default]) }, Now);
        Should.Throw<DomainException>(() => field.Publish(new Dictionary<string, int>(), "editor-1", Now)).Message.ShouldContain("saidBy");
        field.LatestVersion.ShouldBe(1);

        var fresh = FieldDefinition.Create("block.quote", Quote() with { Migration = new FieldMigrationSpec(1, []) }, "author-1", Now);
        Should.Throw<DomainException>(() => fresh.Publish(new Dictionary<string, int>(), "editor-1", Now)).Message.ShouldContain("first version");
    }

    [Fact]
    public void AVersionMayStillBePublishedWithoutASpec()
    {
        var field = PublishedQuote();
        field.EditDraft(NewQuote(), Now);
        field.Publish(new Dictionary<string, int>(), "editor-1", Now).Snapshot.Migration.ShouldBeNull();
    }
}
