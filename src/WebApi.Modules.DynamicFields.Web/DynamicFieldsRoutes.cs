using Carter;
using Catalog = soft.square.net.WebApi.Modules.DynamicFields.Web.Catalog;
using Content = soft.square.net.WebApi.Modules.DynamicFields.Web.Content;
using Displays = soft.square.net.WebApi.Modules.DynamicFields.Web.Displays;
using Embeds = soft.square.net.WebApi.Modules.DynamicFields.Web.Embeds;
using Engine = soft.square.net.WebApi.Modules.DynamicFields.Web.Engine;
using Fields = soft.square.net.WebApi.Modules.DynamicFields.Web.Fields;
using Schemas = soft.square.net.WebApi.Modules.DynamicFields.Web.Schemas;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web;

/// <summary>
/// The module's route table, and its only Carter module (the runtime maps the Carter modules of the entry assembly,
/// under <c>/api/dynamicfields</c>). Every endpoint is listed here once, in the order of the OpenAPI document. A new
/// endpoint: add its class under the resource folder, then one line here.
/// </summary>
public sealed class DynamicFieldsRoutes : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        // Problem details for domain rules and lost races, on the module's own groups (module code, unloads with it).
        var fields = app.MapGroup("/fields").WithTags("Fields").AddEndpointFilter<DynamicFieldsProblemsFilter>();

        Fields.List.Map(fields);
        Fields.Get.Map(fields);
        Fields.GetVersion.Map(fields);
        Fields.Compare.Map(fields);
        Fields.Create.Map(fields);
        Fields.EditDraft.Map(fields);
        Fields.Publish.Map(fields);
        Fields.Delete.Map(fields);
        Fields.CheckMigration.Map(fields);
        Fields.DryRunMigration.Map(fields);

        // A field's displays, under /fields/{key}/displays, and many at once for renderers.
        var fieldDisplays = app.MapGroup("/fields").WithTags("Displays").AddEndpointFilter<DynamicFieldsProblemsFilter>();

        Displays.List.Map(fieldDisplays);
        Displays.Get.Map(fieldDisplays);
        Displays.Compare.Map(fieldDisplays);
        Displays.SaveDraft.Map(fieldDisplays);
        Displays.CreateDraft.Map(fieldDisplays);
        Displays.CheckDraft.Map(fieldDisplays);
        Displays.Publish.Map(fieldDisplays);
        Displays.Delete.Map(fieldDisplays);

        var displays = app.MapGroup("/displays").WithTags("Displays").AddEndpointFilter<DynamicFieldsProblemsFilter>();

        Displays.Resolve.Map(displays);
        Displays.Export.Map(displays);
        Displays.Import.Map(displays);

        var content = app.MapGroup("/content").WithTags("Content").AddEndpointFilter<DynamicFieldsProblemsFilter>();

        Content.Validate.Map(content);
        Content.ValidateNode.Map(content);
        Content.ValidatePartial.Map(content);
        Content.CheckTranslation.Map(content);
        Content.ApplyTranslations.Map(content);
        Content.BuildJsonLd.Map(content);
        Content.CheckRichResult.Map(content);
        Content.ResolveSeoDefaults.Map(content);

        var catalog = app.MapGroup("/catalog").WithTags("Catalog").AddEndpointFilter<DynamicFieldsProblemsFilter>();

        Catalog.SchemaOrg.Map(catalog);
        Catalog.RichResultTable.Map(catalog);
        Catalog.RootPostFields.Map(catalog);
        Catalog.IndexNames.Map(catalog);
        Catalog.StarterFields.Map(catalog);
        Catalog.InstallStarterFields.Map(catalog);
        Catalog.UpgradeStarterPostsToBody.Map(catalog);
        Catalog.ListStarterUpdates.Map(catalog);
        Catalog.ApplyStarterUpdates.Map(catalog);

        var embeds = app.MapGroup("/embeds").WithTags("Embeds").AddEndpointFilter<DynamicFieldsProblemsFilter>();

        Embeds.GetEmbedSettings.Map(embeds);
        Embeds.PreviewEmbed.Map(embeds);

        // The validation engine, for the Host Modules hint (platform operators).
        var engine = app.MapGroup("/engine").WithTags("Engine");

        Engine.GetEngineStatus.Map(engine);
        Engine.GetEngineBadge.Map(engine);

        // The dialect and its meta-schemas: public files, no problems filter (nothing to translate).
        var schemas = app.MapGroup("/schemas").WithTags("Schemas");

        Schemas.GetDialectSchema.Map(schemas);
    }
}
