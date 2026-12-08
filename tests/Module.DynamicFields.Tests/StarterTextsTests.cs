using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The starter library in Arabic (the default UI language): the Fields page shows each starter's title and description
/// through the module's texts, and the edit dialog its choice options (as "option: {key}"), so each needs a translation
/// in <c>i18n/ar.json</c>.
/// </summary>
public sealed class StarterTextsTests
{
    private static Dictionary<string, string> Arabic()
    {
        using var stream = typeof(DynamicFieldsPageBase).Assembly.GetManifestResourceStream("i18n/ar.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    [Fact]
    public void Every_starter_title_and_description_has_its_arabic()
    {
        var arabic = Arabic();
        var missing = StarterFields.All
            .SelectMany(s => new[] { s.Draft.Title, s.Draft.Description })
            .Where(text => !string.IsNullOrWhiteSpace(text) && !arabic.ContainsKey(text!))
            .Distinct()
            .ToList();

        missing.ShouldBeEmpty();
    }

    [Fact]
    public void Every_starter_choice_option_has_its_arabic()
    {
        var arabic = Arabic();
        var missing = StarterFields.All
            .SelectMany(s => s.Draft.Properties ?? [])
            .Where(p => p.Kind == PropertyKind.Choice)
            .SelectMany(p => p.Options ?? [])
            .Select(option => $"option: {option}")
            .Where(key => !arabic.ContainsKey(key))
            .Distinct()
            .ToList();

        missing.ShouldBeEmpty();
    }
}
