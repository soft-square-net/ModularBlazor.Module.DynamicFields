using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.Web.Lookups;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Lookups;

/// <summary>
/// The module's lookup declarations activate (the checks the host makes when it installs and loads the module) and
/// keep the names other modules depend on.
/// </summary>
public sealed class DynamicFieldsLookupsTests
{
    private static RecordingLookupBuilder Declared()
    {
        var builder = new RecordingLookupBuilder();
        new DynamicFieldsLookups().Register(builder);
        return builder;
    }

    [Fact]
    public void ActivatesWithTheNamesOtherModulesUse()
    {
        var builder = Declared();

        builder.Lookups.Select(l => l.Name).ShouldBe(["post-kinds", "fields", "displays"]);
        foreach (var lookup in builder.Lookups) lookup.Check();
    }

    [Fact]
    public void BothNeedTheModulesReadPermission()
    {
        Declared().Lookups.ShouldAllBe(l => l.RequiredPermission == DynamicFieldsPermissions.Read);
        DynamicFieldsPermissions.Read.ShouldBe("dynamicfields.read");
    }

    [Fact]
    public void PostKindsListRootsWithTheirPrefixAndType()
    {
        var kinds = Declared().Get<FieldLookupRow>(DynamicFieldsLookups.PostKinds);

        kinds.Wheres.ShouldHaveSingleItem();
        kinds.ColumnNames.ShouldBe([nameof(FieldLookupRow.UrlPrefix), nameof(FieldLookupRow.SchemaType)]);
        kinds.SearchFields.ShouldBe([nameof(FieldLookupRow.Title), nameof(FieldLookupRow.Key)]);
        kinds.SourceFunc.ShouldNotBeNull();
    }

    [Fact]
    public void FieldsFilterOnRootAndSchemaType()
    {
        var fields = Declared().Get<FieldLookupRow>(DynamicFieldsLookups.Fields);

        fields.Wheres.ShouldBeEmpty();
        fields.Filters.Select(f => f.Property).ShouldBe([nameof(FieldLookupRow.Root), nameof(FieldLookupRow.SchemaType)]);
        // Neither filter is over another lookup's keys, so neither names a value lookup.
        fields.Filters.ShouldAllBe(f => f.ValueLookup == null);
        fields.ColumnNames.ShouldBe([nameof(FieldLookupRow.LatestVersion), nameof(FieldLookupRow.SchemaType)]);
    }

    [Fact]
    public void TheRecorderRefusesAnUnknownProperty()
    {
        var builder = new RecordingLookupBuilder();
        builder.For<FieldLookupRow>("broken").Key(r => r.Key).Columns("NoSuchColumn");

        Should.Throw<InvalidOperationException>(() => builder.Lookups.Single().Check()).Message.ShouldContain("NoSuchColumn");
    }

    [Fact]
    public void DisplaysHangUnderTheirFieldWithArabicAndEnglishText()
    {
        var displays = Declared().Get<DisplayLookupRow>(DynamicFieldsLookups.Displays);

        displays.ParentProperty.ShouldBe(nameof(DisplayLookupRow.Field));
        displays.CultureTexts.Keys.ShouldBe(["ar", "en"], ignoreOrder: true);
        displays.ColumnNames.ShouldBe([nameof(DisplayLookupRow.Key), nameof(DisplayLookupRow.Field)]);
        displays.SearchFields.ShouldBe([nameof(DisplayLookupRow.TitleAr), nameof(DisplayLookupRow.TitleEn), nameof(DisplayLookupRow.Key)]);
    }
}
