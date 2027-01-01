using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

public class ValueDefaultTests
{
    private static FieldDraft Draft(params FieldProperty[] properties) =>
        new("Article", "CreativeWork", false, properties, [], []);

    private static FieldProperty Property(PropertyKind kind, string? fallback = null, string? format = null,
        IReadOnlyList<string>? options = null, decimal? minimum = null, decimal? maximum = null, bool multiple = false) =>
        new("value", "Value", kind, Default: fallback, Format: format, Options: options, Minimum: minimum, Maximum: maximum,
            Multiple: multiple);

    [Fact]
    public void NowIsAcceptedOnDateAndDateTime()
    {
        FieldRules.Check("block.dated", Draft(Property(PropertyKind.Date, "now")))
            .Properties.Single().Default.ShouldBe("now");
        FieldRules.Check("block.dated", Draft(Property(PropertyKind.DateTime, "now")))
            .Properties.Single().Default.ShouldBe("now");
    }

    [Fact]
    public void NowIsRejectedOnOtherKinds() =>
        Should.Throw<DomainException>(() => FieldRules.Check("block.text", Draft(Property(PropertyKind.Text, "now"))));

    [Theory]
    [InlineData(PropertyKind.Asset)]
    [InlineData(PropertyKind.Keyword)]
    [InlineData(PropertyKind.Term)]
    public void PickedKindsCannotHaveADefault(PropertyKind kind) =>
        Should.Throw<DomainException>(() => FieldRules.Check("block.picked", Draft(Property(kind, "abc"))));

    [Fact]
    public void AMultipleValueCannotHaveADefault() =>
        Should.Throw<DomainException>(() =>
            FieldRules.Check("block.list", Draft(Property(PropertyKind.Text, "a", multiple: true))));

    [Fact]
    public void ADateDefaultMustBeNowOrIso()
    {
        FieldRules.Check("block.dated", Draft(Property(PropertyKind.Date, "2026-12-31")));
        Should.Throw<DomainException>(() => FieldRules.Check("block.dated", Draft(Property(PropertyKind.Date, "31/12/2026"))));
    }

    [Fact]
    public void NumbersAreParsedAndKeptWithinTheirLimits()
    {
        FieldRules.Check("block.n", Draft(Property(PropertyKind.Integer, "5", minimum: 1, maximum: 10)));
        Should.Throw<DomainException>(() => FieldRules.Check("block.n", Draft(Property(PropertyKind.Integer, "11", maximum: 10))));
        Should.Throw<DomainException>(() => FieldRules.Check("block.n", Draft(Property(PropertyKind.Decimal, "x"))));
    }

    [Fact]
    public void ABooleanDefaultIsTrueOrFalse()
    {
        FieldRules.Check("block.b", Draft(Property(PropertyKind.Boolean, "true")));
        Should.Throw<DomainException>(() => FieldRules.Check("block.b", Draft(Property(PropertyKind.Boolean, "yes"))));
    }

    [Fact]
    public void AChoiceDefaultMustBeOneOfItsOptions()
    {
        FieldRules.Check("block.c", Draft(Property(PropertyKind.Choice, "red", options: ["red", "blue"])));
        Should.Throw<DomainException>(() => FieldRules.Check("block.c", Draft(Property(PropertyKind.Choice, "green", options: ["red", "blue"]))));
    }

    [Fact]
    public void AFormatIsOnlyForDatesAndFromItsList()
    {
        FieldRules.Check("block.d", Draft(Property(PropertyKind.Date, format: "dd/MM/yyyy"))).Properties.Single().Format.ShouldBe("dd/MM/yyyy");
        Should.Throw<DomainException>(() => FieldRules.Check("block.d", Draft(Property(PropertyKind.Date, format: "ddd"))));
        Should.Throw<DomainException>(() => FieldRules.Check("block.t", Draft(Property(PropertyKind.Text, format: "dd/MM/yyyy"))));
    }
}
