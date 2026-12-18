namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// A file as the Storage module's file browser (Module.Storage/pick-files) answers it: <c>{ id, name, size, contentType,
/// version, folderId, publicUrl }</c>. <see cref="PublicUrl"/> is set when the file is in a public folder. Module.Media's
/// picker adds what it knows of the file (<see cref="Media"/>).
/// </summary>
public sealed record PickedFile(string Id, string Name, long? Size = null, string? ContentType = null, string? PublicUrl = null,
    PickedMedia? Media = null);

/// <summary>What Module.Media's picker knows of a file (<c>files[].media</c>): its texts per language and its keywords.</summary>
public sealed record PickedMedia(IReadOnlyList<PickedMediaText>? Texts = null, IReadOnlyList<PickedMediaKeyword>? Keywords = null);

/// <summary>Media's texts of a file in one language.</summary>
public sealed record PickedMediaText(string? Language, string? Description = null, string? AltText = null, string? Caption = null, string? Credit = null);

/// <summary>One of Media's keywords of a file: a concept of Module.Keywords and its names.</summary>
public sealed record PickedMediaKeyword(int Id, string? NameAr = null, string? NameEn = null);
