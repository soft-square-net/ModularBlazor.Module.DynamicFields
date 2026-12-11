using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Lookups;

/// <summary>
/// The module's lookups, served by the host under <c>/api/dynamicfields/lookups/{name}</c> from the tenant's database, so
/// other modules pick field keys instead of typing them (a posts filter by kind, NewsRoom proposals, Elsa bindings,
/// Readers formats, ContentDesigner templates, the builder's child rules) and displays. All need
/// <c>dynamicfields.read</c>, like the module's own field list. All list published items only: a draft that was never
/// published is no kind of content yet.
/// <list type="bullet">
/// <item><c>dynamicfields.post-kinds</c>: the kinds of post, i.e. the published fields whose newest version can be a
/// post's root. Key = the field key (<c>post.news</c>), text = its title. Columns: the URL prefix and the schema.org type.
/// Filter <c>SchemaType</c>. Content's posts lookup filters on it (<c>valueLookup: "dynamicfields.post-kinds"</c>), so
/// the name must not change.</item>
/// <item><c>dynamicfields.fields</c>: every published field, roots and blocks. Key = the field key, text = its title.
/// Filters <c>Root</c> (true: post kinds, false: blocks) and <c>SchemaType</c>. Columns: the newest version and the
/// schema.org type.</item>
/// <item><c>dynamicfields.displays</c>: the published displays (<c>card</c>, <c>teaser</c>, <c>full</c>) of the published
/// fields. Key = <c>{field}/{display}</c> (<c>post.news/card</c>: a display key is unique only within its field), text =
/// its title in Arabic, else English, else the display key; <c>Text("ar")</c> and <c>Text("en")</c> prefer their own
/// language. <c>ParentField</c> = the field key, picked from <c>dynamicfields.post-kinds</c> or
/// <c>dynamicfields.fields</c>, so <c>?parent=post.news</c> lists one field's displays. Columns: the display key and
/// the field key. For the ContentDesigner placement display picker and the Readers allowed formats. The template library
/// (template-library-plan, L1) adds filters <c>Field</c>, <c>Tags</c>, <c>Views</c>, <c>AmpReady</c>, <c>Origin</c>
/// and <c>Published</c> and the matching columns plus <c>PreviewUrl</c>. <c>Tags</c> and <c>Views</c> are written
/// <c>|a|b|</c>, so an exact tag is <c>Tags contains "|long-read|"</c>. It also lists the caller's own drafts that were
/// never published (<c>Published</c> false), so a template saved from the designer shows at once; nobody else sees them.
/// <c>Origin</c> (<see cref="DisplayOrigins"/>) is derived per caller.</item>
/// <item><c>dynamicfields.display-tags</c>: the tags of the displays <c>dynamicfields.displays</c> lists. Key = text =
/// the tag. The value lookup of the <c>Tags</c> filter.</item>
/// </list>
/// All read plain columns (<see cref="FieldLookupRow.Query"/>, <see cref="DisplayLookupRow.Query"/>), so no JSON is
/// read and nothing is loaded into memory. A published field is never deleted and its versions never go away, so every
/// key the field lookups ever listed still resolves through <c>/keys</c> (in <c>dynamicfields.fields</c> always; in
/// <c>post-kinds</c> while its newest version is a root). Field titles have one language (no Arabic title is stored), so
/// the field lookups have no <c>Text("ar", ...)</c>. A display can be deleted; its key then no longer resolves.
/// </summary>
public sealed class DynamicFieldsLookups : ILookupModule
{
    public const string PostKinds = "post-kinds";
    public const string Fields = "fields";
    public const string Displays = "displays";
    public const string DisplayTags = "display-tags";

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

        // TODO(L1p): turn on Arabic folding on the title search (أ/إ/آ→ا, ة→ه, ى→ي, ؤ/ئ, tashkeel, tatweel) once the
        // Platform package with LookupFold.Arabic / FoldArabic() is released and this module is bumped to it.
        lookups.For<DisplayLookupRow>(Displays)
            .Label("Displays", "The published displays of each field (card, teaser, full), and your own drafts; pick the field first.")
            .Permission(DynamicFieldsPermissions.Read)
            .Source(DisplayLookupRow.Query)
            .Key(d => d.Id)
            .Text(d => d.TitleAr ?? d.TitleEn ?? d.Key)
            .Text("ar", d => d.TitleAr ?? d.TitleEn ?? d.Key)
            .Text("en", d => d.TitleEn ?? d.TitleAr ?? d.Key)
            .SearchOn(nameof(DisplayLookupRow.TitleAr), nameof(DisplayLookupRow.TitleEn), nameof(DisplayLookupRow.Key), nameof(DisplayLookupRow.Tags))
            .ParentField(nameof(DisplayLookupRow.Field))
            .FilterOn(nameof(DisplayLookupRow.Field), "Field", valueLookup: "dynamicfields.fields")
            .FieldLabel(nameof(DisplayLookupRow.Field), "ar", "الحقل")
            .FilterOn(nameof(DisplayLookupRow.Tags), "Tags", valueLookup: "dynamicfields." + DisplayTags)
            .FieldLabel(nameof(DisplayLookupRow.Tags), "ar", "الوسوم")
            .FilterOn(nameof(DisplayLookupRow.Views), "Views")
            .FieldLabel(nameof(DisplayLookupRow.Views), "ar", "العروض")
            .FilterOn(nameof(DisplayLookupRow.AmpReady), "Ready for AMP")
            .FieldLabel(nameof(DisplayLookupRow.AmpReady), "ar", "جاهز لـ AMP")
            .FilterOn(nameof(DisplayLookupRow.Origin), "Origin")
            .FieldLabel(nameof(DisplayLookupRow.Origin), "ar", "المصدر")
            .FilterOn(nameof(DisplayLookupRow.Published), "Published")
            .FieldLabel(nameof(DisplayLookupRow.Published), "ar", "منشور")
            .FieldLabel(nameof(DisplayLookupRow.Key), "ar", "المفتاح")
            .FieldLabel(nameof(DisplayLookupRow.PreviewUrl), "ar", "صورة المعاينة")
            .OrderBy(d => d.Key)
            .Columns(nameof(DisplayLookupRow.Key), nameof(DisplayLookupRow.Field), nameof(DisplayLookupRow.Tags), nameof(DisplayLookupRow.Views),
                nameof(DisplayLookupRow.AmpReady), nameof(DisplayLookupRow.Origin), nameof(DisplayLookupRow.PreviewUrl), nameof(DisplayLookupRow.Published))
            .ColumnDisplay(nameof(DisplayLookupRow.PreviewUrl), LookupColumnDisplay.Hidden);

        lookups.For<DisplayTagRow>(DisplayTags)
            .Label("Display tags", "The tags used on the displays you can list (the template library's tag chips).")
            .Permission(DynamicFieldsPermissions.Read)
            .Source(DisplayTagRow.Query)
            .Key(t => t.Tag)
            .Text(t => t.Tag)
            .SearchOn(nameof(DisplayTagRow.Tag))
            .OrderBy(t => t.Tag);
    }
}

/// <summary>
/// One row of <c>dynamicfields.displays</c>: a published display of a published field, or the caller's own draft that
/// was never published, with the listed version's titles and library metadata (the columns <c>displays</c> keeps:
/// <c>PublishedTitleAr</c>, <c>PublishedTitleEn</c>, <c>Tags</c>, <c>Views</c>, <c>AmpReady</c>, <c>PreviewAssetId</c>).
/// </summary>
public sealed class DisplayLookupRow
{
    /// <summary>The lookup key, <c>{field}/{display}</c> (<c>post.news/card</c>).</summary>
    public string Id { get; set; } = "";

    /// <summary>The field it shows (<c>post.news</c>): the parent, from <c>dynamicfields.post-kinds</c> or <c>dynamicfields.fields</c>.</summary>
    public string Field { get; set; } = "";

    /// <summary>The display key within its field (<c>card</c>).</summary>
    public string Key { get; set; } = "";

    public string? TitleAr { get; set; }
    public string? TitleEn { get; set; }

    /// <summary>The tags, written <c>|long-read|photo|</c>; null when none. Filter one with <c>contains "|long-read|"</c>.</summary>
    public string? Tags { get; set; }

    /// <summary>The devices with a tree of their own, written <c>|default|mobile|amp|</c>; <c>default</c> serves the others.</summary>
    public string Views { get; set; } = "";

    /// <summary>Whether it has an AMP tree with no problem in it.</summary>
    public bool AmpReady { get; set; }

    /// <summary><c>starter</c>, <c>tenant</c> or <c>mine</c> (<see cref="DisplayOrigins"/>), as the caller sees it.</summary>
    public string Origin { get; set; } = "";

    /// <summary>
    /// The curated preview image, a path under the API root (<c>/api/storage/public/{tenant}/{fileId}/preview</c>, which
    /// Storage redirects to the public file); null when there is none. A file that is not public does not load.
    /// </summary>
    public string? PreviewUrl { get; set; }

    /// <summary>Whether it has a published revision (false: the caller's own draft).</summary>
    public bool Published { get; set; }

    /// <summary>
    /// The tenant's published displays whose field is published, and the caller's own never-published drafts (the tenant
    /// filter comes from the module's DbContext; the caller from <see cref="IAccessScopes"/>, none outside a request).
    /// </summary>
    public static IQueryable<DisplayLookupRow> Query(IServiceProvider services)
    {
        var db = services.GetRequiredService<DynamicFieldsDbContext>();
        var me = services.GetService<IAccessScopes>()?.UserId;
        var published = db.Fields.AsNoTracking().Where(f => f.LatestVersion > 0).Select(f => f.Key);
        return db.Displays.AsNoTracking()
            .Where(d => (d.LatestRevision > 0 || (me != null && d.CreatedBy == me)) && published.Contains(d.FieldKey))
            .Select(d => new DisplayLookupRow
            {
                Id = d.FieldKey + "/" + d.Key,
                Field = d.FieldKey,
                Key = d.Key,
                TitleAr = d.PublishedTitleAr,
                TitleEn = d.PublishedTitleEn,
                Tags = d.Tags,
                Views = d.Views,
                AmpReady = d.AmpReady,
                Origin = d.CreatedBy == DisplayOrigins.StarterAuthor ? DisplayOrigins.Starter
                    : me != null && d.CreatedBy == me ? DisplayOrigins.Mine : DisplayOrigins.Tenant,
                PreviewUrl = d.PreviewAssetId == null ? null : "/api/storage/public/" + d.TenantId + "/" + d.PreviewAssetId + "/preview",
                Published = d.LatestRevision > 0
            });
    }
}

/// <summary>One row of <c>dynamicfields.display-tags</c>: a tag used by a display that <c>dynamicfields.displays</c> lists.</summary>
public sealed class DisplayTagRow
{
    public string Tag { get; set; } = "";

    /// <summary>
    /// The distinct tags of the listed displays. The tags are kept as one <c>|a|b|</c> column per display, which SQL
    /// cannot split on every engine, so the columns are read (one short string per display, at most 50 displays per
    /// field) and split here; search, order and paging then run in memory.
    /// </summary>
    public static IQueryable<DisplayTagRow> Query(IServiceProvider services) =>
        DisplayLookupRow.Query(services).Where(d => d.Tags != null).Select(d => d.Tags!).ToList()
            .SelectMany(FieldDisplay.SplitList).Distinct(StringComparer.Ordinal)
            .Select(t => new DisplayTagRow { Tag = t }).AsQueryable();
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
