using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Lookups;

/// <summary>
/// The module's lookups, served by the host under <c>/api/dynamicfields/lookups/{name}</c> from the tenant's database, so
/// other modules pick field keys instead of typing them (a posts filter by kind, NewsRoom proposals, Elsa bindings,
/// Readers formats, ContentDesigner templates, the builder's child rules). Both need <c>dynamicfields.read</c>, like the
/// module's own field list. Both list published fields only: a draft that was never published is no kind of content yet.
/// <list type="bullet">
/// <item><c>dynamicfields.post-kinds</c>: the kinds of post, i.e. the published fields whose newest version can be a
/// post's root. Key = the field key (<c>post.news</c>), text = its title. Columns: the URL prefix and the schema.org type.
/// Filter <c>SchemaType</c>. Content's posts lookup filters on it (<c>valueLookup: "dynamicfields.post-kinds"</c>), so
/// the name must not change.</item>
/// <item><c>dynamicfields.fields</c>: every published field, roots and blocks. Key = the field key, text = its title.
/// Filters <c>Root</c> (true: post kinds, false: blocks) and <c>SchemaType</c>. Columns: the newest version and the
/// schema.org type.</item>
/// </list>
/// Both read columns the field already keeps (<see cref="FieldLookupRow.Query"/>), so no JSON is read and nothing is
/// loaded into memory. A published field is never deleted and its versions never go away, so every key these lookups
/// ever listed still resolves through <c>/keys</c> (in <c>dynamicfields.fields</c> always; in <c>post-kinds</c> while
/// its newest version is a root). Field titles have one language (no Arabic title is stored), so there is no
/// <c>Text("ar", ...)</c>.
/// </summary>
public sealed class DynamicFieldsLookups : ILookupModule
{
    public const string PostKinds = "post-kinds";
    public const string Fields = "fields";

    public void Register(ILookupBuilder lookups)
    {
        lookups.For<FieldLookupRow>(PostKinds)
            .Label("Post kinds", "The published fields a post can be made of (news, opinion, video), with their URL prefix.")
            .Permission(DynamicFieldsPermissions.Read)
            .Source(FieldLookupRow.Query)
            .Where(f => f.Root)
            .Key(f => f.Key)
            .Text(f => f.Title)
            .SearchOn(nameof(FieldLookupRow.Title), nameof(FieldLookupRow.Key))
            .FilterOn(nameof(FieldLookupRow.SchemaType), "Schema.org type")
            .OrderBy(f => f.Title)
            .Columns(nameof(FieldLookupRow.UrlPrefix), nameof(FieldLookupRow.SchemaType));

        lookups.For<FieldLookupRow>(Fields)
            .Label("Fields", "Every published field: the kinds of post and the blocks they are made of.")
            .Permission(DynamicFieldsPermissions.Read)
            .Source(FieldLookupRow.Query)
            .Key(f => f.Key)
            .Text(f => f.Title)
            .SearchOn(nameof(FieldLookupRow.Title), nameof(FieldLookupRow.Key))
            .FilterOn(nameof(FieldLookupRow.Root), "Can be a post")
            .FilterOn(nameof(FieldLookupRow.SchemaType), "Schema.org type")
            .OrderBy(f => f.Title)
            .Columns(nameof(FieldLookupRow.LatestVersion), nameof(FieldLookupRow.SchemaType));
    }
}

/// <summary>
/// One row of <c>dynamicfields.post-kinds</c> and <c>dynamicfields.fields</c>: a published field, read from the columns
/// <c>fields</c> keeps for lists (<c>Title</c>, <c>SchemaType</c>, <c>PublishedUrlPrefix</c>, <c>LatestVersion</c>).
/// </summary>
/// <remarks>
/// <see cref="Root"/> is the newest published version's: publishing a root needs a URL prefix and publishing a non-root
/// clears it, so <c>PublishedUrlPrefix</c> is set exactly when the newest version is a root. <see cref="Title"/> and
/// <see cref="SchemaType"/> are the columns the draft keeps: they equal the newest version's unless a draft that changes
/// them is waiting to be published, in which case the lookup shows the new title a little early. Reading the
/// version's own title would mean reading its JSON snapshot, which SQL cannot search or order on every engine.
/// </remarks>
public sealed class FieldLookupRow
{
    /// <summary>The field key (<c>post.news</c>, <c>block.image</c>).</summary>
    public string Key { get; set; } = "";

    public string Title { get; set; } = "";

    /// <summary>The schema.org type (<c>NewsArticle</c>, <c>ImageObject</c>).</summary>
    public string SchemaType { get; set; } = "";

    /// <summary>Whether the newest published version can be a post's root (a kind of post).</summary>
    public bool Root { get; set; }

    /// <summary>A root's public URL prefix (<c>news</c>, <c>ar/news</c>); null for a block.</summary>
    public string? UrlPrefix { get; set; }

    /// <summary>The newest published version (1 or more).</summary>
    public int LatestVersion { get; set; }

    /// <summary>The tenant's published fields (the tenant filter comes from the module's DbContext).</summary>
    public static IQueryable<FieldLookupRow> Query(IServiceProvider services) =>
        services.GetRequiredService<DynamicFieldsDbContext>().Fields.AsNoTracking()
            .Where(f => f.LatestVersion > 0)
            .Select(f => new FieldLookupRow
            {
                Key = f.Key,
                Title = f.Title,
                SchemaType = f.SchemaType,
                Root = f.PublishedUrlPrefix != null,
                UrlPrefix = f.PublishedUrlPrefix,
                LatestVersion = f.LatestVersion
            });
}
