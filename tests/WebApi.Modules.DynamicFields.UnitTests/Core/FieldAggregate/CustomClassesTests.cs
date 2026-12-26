using soft.square.net.WebApi.Modules.DynamicFields.Core.Comparison;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>A field's and a value's custom CSS classes: tidied, checked and compared; the default ones come from the keys.</summary>
public class CustomClassesTests
{
    private static FieldDraft Checked(string? field, string? value) => FieldRules.Check("block.media",
        new("Media block", "MediaObject", false, [new FieldProperty("caption", "Caption", PropertyKind.Text, CustomClasses: value)], [], [],
            CustomClasses: field));

    [Fact]
    public void TheDefaultClassIsTheKeyWithDashes()
    {
        CssClasses.Of("post.news").ShouldBe("post-news");
        CssClasses.Of("post.photo-story").ShouldBe("post-photo-story");
        CssClasses.Of("post.news", "datePublished").ShouldBe("post-news-datePublished");
    }

    [Fact]
    public void ClassesAreKeptOnceWithOneSpace()
    {
        var draft = Checked("  news-lead .news-lead\n md:w-1/2 ", " bg-[#fff]  ");
        draft.CustomClasses.ShouldBe("news-lead md:w-1/2");
        draft.Properties.Single().CustomClasses.ShouldBe("bg-[#fff]");
        Checked(" ", "").CustomClasses.ShouldBeNull();
    }

    [Theory]
    [InlineData("a\"b")]
    [InlineData("<b>")]
    [InlineData("i-amphtml-layout")]
    [InlineData("-amp-x")]
    public void ANameThatIsNotAClassIsRefused(string name)
    {
        Should.Throw<Exception>(() => Checked(name, null)).Message.ShouldContain("The field");
        Should.Throw<Exception>(() => Checked(null, name)).Message.ShouldContain("caption");
    }

    [Fact]
    public void TooManyAreRefused() =>
        Should.Throw<Exception>(() => Checked(string.Join(' ', Enumerable.Range(0, CssClasses.MaxCount + 1).Select(i => $"c{i}")), null));

    [Fact]
    public void ComparingVersionsShowsThem()
    {
        FieldSnapshot Version(int n, FieldDraft d) => new("block.media", n, d.Title, null, d.SchemaType, false, d.Properties, [], [], null, CustomClasses: d.CustomClasses);
        var changes = FieldComparison.Compare(Version(1, Checked(null, null)), Version(2, Checked("lead", "wide")));
        changes.Select(c => c.Path).ShouldBe(["/customClasses", "/properties/caption/customClasses"]);
        StarterUpgrades.DraftOf(Version(2, Checked("lead", null))).CustomClasses.ShouldBe("lead");
    }
}
