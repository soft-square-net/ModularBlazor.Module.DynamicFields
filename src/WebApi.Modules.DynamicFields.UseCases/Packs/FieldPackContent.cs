using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Packs;

/// <summary>
/// DynamicFields' part of a configuration pack (<c>dynamicfields.pack-part</c> v1): fields with their values, style
/// choices, children and form modes, and displays. Everything is named by key, never by a database id.
/// </summary>
public sealed record FieldPackContent(string? Format, int FormatVersion, IReadOnlyList<PackedField>? Fields = null, DisplayBundle? Displays = null)
{
    public const string FormatName = "dynamicfields.pack-part";
    public const int CurrentVersion = 1;

    /// <summary>The most fields in one pack.</summary>
    public const int MaxFields = 200;

    public const string FieldType = "dynamicfields.field";
    public const string DisplayType = "dynamicfields.display";
    public const string PartType = "dynamicfields.part";
}

/// <summary>
/// One field of a pack. <see cref="Version"/>: the published version the file came from; 0: it was only a draft, and
/// is installed as one. A field that was published is published here too, as this tenant's version 1.
/// </summary>
public sealed record PackedField(string Key, int Version, FieldDraft Draft);
