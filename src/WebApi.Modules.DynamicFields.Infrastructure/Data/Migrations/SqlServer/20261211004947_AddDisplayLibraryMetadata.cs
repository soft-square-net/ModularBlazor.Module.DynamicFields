using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class AddDisplayLibraryMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AmpReady",
                schema: "dynamicfields",
                table: "displays",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PreviewAssetId",
                schema: "dynamicfields",
                table: "displays",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Tags",
                schema: "dynamicfields",
                table: "displays",
                type: "nvarchar(493)",
                maxLength: 493,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Views",
                schema: "dynamicfields",
                table: "displays",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "|default|");

            // Existing displays get the library columns of their listed version: the newest revision, else the draft (whose
            // titles are listed too, for its author's library). Tags and the preview image are new, so they stay empty;
            // AmpReady is "has an AMP tree" here, and exact from the next save or publish on.
            migrationBuilder.Sql("UPDATE d SET [Views] = CONCAT('|default|', CASE WHEN JSON_QUERY(r.[SnapshotJson], '$.trees.mobile') IS NOT NULL THEN 'mobile|' ELSE '' END, CASE WHEN JSON_QUERY(r.[SnapshotJson], '$.trees.tablet') IS NOT NULL THEN 'tablet|' ELSE '' END, CASE WHEN JSON_QUERY(r.[SnapshotJson], '$.trees.desktop') IS NOT NULL THEN 'desktop|' ELSE '' END, CASE WHEN JSON_QUERY(r.[SnapshotJson], '$.trees.amp') IS NOT NULL THEN 'amp|' ELSE '' END), [AmpReady] = CASE WHEN JSON_QUERY(r.[SnapshotJson], '$.trees.amp') IS NOT NULL THEN 1 ELSE 0 END FROM [dynamicfields].[displays] d JOIN [dynamicfields].[display_revisions] r ON r.[DisplayId] = d.[Id] AND r.[Number] = d.[LatestRevision] WHERE d.[LatestRevision] > 0");
            migrationBuilder.Sql("UPDATE d SET [Views] = CONCAT('|default|', CASE WHEN JSON_QUERY(d.[DraftJson], '$.trees.mobile') IS NOT NULL THEN 'mobile|' ELSE '' END, CASE WHEN JSON_QUERY(d.[DraftJson], '$.trees.tablet') IS NOT NULL THEN 'tablet|' ELSE '' END, CASE WHEN JSON_QUERY(d.[DraftJson], '$.trees.desktop') IS NOT NULL THEN 'desktop|' ELSE '' END, CASE WHEN JSON_QUERY(d.[DraftJson], '$.trees.amp') IS NOT NULL THEN 'amp|' ELSE '' END), [AmpReady] = CASE WHEN JSON_QUERY(d.[DraftJson], '$.trees.amp') IS NOT NULL THEN 1 ELSE 0 END, [PublishedTitleAr] = LEFT(JSON_VALUE(d.[DraftJson], '$.title.ar'), 120), [PublishedTitleEn] = LEFT(JSON_VALUE(d.[DraftJson], '$.title.en'), 120) FROM [dynamicfields].[displays] d WHERE d.[LatestRevision] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AmpReady",
                schema: "dynamicfields",
                table: "displays");

            migrationBuilder.DropColumn(
                name: "PreviewAssetId",
                schema: "dynamicfields",
                table: "displays");

            migrationBuilder.DropColumn(
                name: "Tags",
                schema: "dynamicfields",
                table: "displays");

            migrationBuilder.DropColumn(
                name: "Views",
                schema: "dynamicfields",
                table: "displays");
        }
    }
}
