using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data.Migrations.PostgreSql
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
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PreviewAssetId",
                schema: "dynamicfields",
                table: "displays",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Tags",
                schema: "dynamicfields",
                table: "displays",
                type: "character varying(493)",
                maxLength: 493,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Views",
                schema: "dynamicfields",
                table: "displays",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "|default|");

            // Existing displays get the library columns of their listed version: the newest revision, else the draft (whose
            // titles are listed too, for its author's library). Tags and the preview image are new, so they stay empty;
            // AmpReady is "has an AMP tree" here, and exact from the next save or publish on.
            migrationBuilder.Sql("UPDATE \"dynamicfields\".\"displays\" d SET \"Views\" = '|default|' || CASE WHEN (r.\"SnapshotJson\"::jsonb #> '{trees,mobile}') IS NOT NULL THEN 'mobile|' ELSE '' END || CASE WHEN (r.\"SnapshotJson\"::jsonb #> '{trees,tablet}') IS NOT NULL THEN 'tablet|' ELSE '' END || CASE WHEN (r.\"SnapshotJson\"::jsonb #> '{trees,desktop}') IS NOT NULL THEN 'desktop|' ELSE '' END || CASE WHEN (r.\"SnapshotJson\"::jsonb #> '{trees,amp}') IS NOT NULL THEN 'amp|' ELSE '' END, \"AmpReady\" = CASE WHEN (r.\"SnapshotJson\"::jsonb #> '{trees,amp}') IS NOT NULL THEN TRUE ELSE FALSE END FROM \"dynamicfields\".\"display_revisions\" r WHERE r.\"DisplayId\" = d.\"Id\" AND r.\"Number\" = d.\"LatestRevision\" AND d.\"LatestRevision\" > 0");
            migrationBuilder.Sql("UPDATE \"dynamicfields\".\"displays\" d SET \"Views\" = '|default|' || CASE WHEN (d.\"DraftJson\"::jsonb #> '{trees,mobile}') IS NOT NULL THEN 'mobile|' ELSE '' END || CASE WHEN (d.\"DraftJson\"::jsonb #> '{trees,tablet}') IS NOT NULL THEN 'tablet|' ELSE '' END || CASE WHEN (d.\"DraftJson\"::jsonb #> '{trees,desktop}') IS NOT NULL THEN 'desktop|' ELSE '' END || CASE WHEN (d.\"DraftJson\"::jsonb #> '{trees,amp}') IS NOT NULL THEN 'amp|' ELSE '' END, \"AmpReady\" = CASE WHEN (d.\"DraftJson\"::jsonb #> '{trees,amp}') IS NOT NULL THEN TRUE ELSE FALSE END, \"PublishedTitleAr\" = LEFT(d.\"DraftJson\"::jsonb #>> '{title,ar}', 120), \"PublishedTitleEn\" = LEFT(d.\"DraftJson\"::jsonb #>> '{title,en}', 120) WHERE d.\"LatestRevision\" = 0");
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
