using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class AddDisplayLibraryMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AmpReady",
                table: "dynamicfields_displays",
                type: "BOOLEAN",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PreviewAssetId",
                table: "dynamicfields_displays",
                type: "NVARCHAR2(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Tags",
                table: "dynamicfields_displays",
                type: "NVARCHAR2(493)",
                maxLength: 493,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Views",
                table: "dynamicfields_displays",
                type: "NVARCHAR2(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "|default|");

            // Existing displays get the library columns of their listed version: the newest revision, else the draft (whose
            // titles are listed too, for its author's library). Tags and the preview image are new, so they stay empty;
            // AmpReady is "has an AMP tree" here, and exact from the next save or publish on.
            migrationBuilder.Sql("UPDATE \"dynamicfields_displays\" d SET \"Views\" = (SELECT '|default|' || CASE WHEN JSON_EXISTS(TO_CLOB(r.\"SnapshotJson\"), '$.trees.mobile') THEN 'mobile|' ELSE '' END || CASE WHEN JSON_EXISTS(TO_CLOB(r.\"SnapshotJson\"), '$.trees.tablet') THEN 'tablet|' ELSE '' END || CASE WHEN JSON_EXISTS(TO_CLOB(r.\"SnapshotJson\"), '$.trees.desktop') THEN 'desktop|' ELSE '' END || CASE WHEN JSON_EXISTS(TO_CLOB(r.\"SnapshotJson\"), '$.trees.amp') THEN 'amp|' ELSE '' END FROM \"dynamicfields_display_revisions\" r WHERE r.\"DisplayId\" = d.\"Id\" AND r.\"Number\" = d.\"LatestRevision\"), \"AmpReady\" = (SELECT CASE WHEN JSON_EXISTS(TO_CLOB(r.\"SnapshotJson\"), '$.trees.amp') THEN TRUE ELSE FALSE END FROM \"dynamicfields_display_revisions\" r WHERE r.\"DisplayId\" = d.\"Id\" AND r.\"Number\" = d.\"LatestRevision\") WHERE d.\"LatestRevision\" > 0");
            migrationBuilder.Sql("UPDATE \"dynamicfields_displays\" d SET \"Views\" = '|default|' || CASE WHEN JSON_EXISTS(TO_CLOB(d.\"DraftJson\"), '$.trees.mobile') THEN 'mobile|' ELSE '' END || CASE WHEN JSON_EXISTS(TO_CLOB(d.\"DraftJson\"), '$.trees.tablet') THEN 'tablet|' ELSE '' END || CASE WHEN JSON_EXISTS(TO_CLOB(d.\"DraftJson\"), '$.trees.desktop') THEN 'desktop|' ELSE '' END || CASE WHEN JSON_EXISTS(TO_CLOB(d.\"DraftJson\"), '$.trees.amp') THEN 'amp|' ELSE '' END, \"AmpReady\" = CASE WHEN JSON_EXISTS(TO_CLOB(d.\"DraftJson\"), '$.trees.amp') THEN TRUE ELSE FALSE END, \"PublishedTitleAr\" = TO_NCHAR(SUBSTR(JSON_VALUE(TO_CLOB(d.\"DraftJson\"), '$.title.ar' RETURNING VARCHAR2(4000)), 1, 120)), \"PublishedTitleEn\" = TO_NCHAR(SUBSTR(JSON_VALUE(TO_CLOB(d.\"DraftJson\"), '$.title.en' RETURNING VARCHAR2(4000)), 1, 120)) WHERE d.\"LatestRevision\" = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AmpReady",
                table: "dynamicfields_displays");

            migrationBuilder.DropColumn(
                name: "PreviewAssetId",
                table: "dynamicfields_displays");

            migrationBuilder.DropColumn(
                name: "Tags",
                table: "dynamicfields_displays");

            migrationBuilder.DropColumn(
                name: "Views",
                table: "dynamicfields_displays");
        }
    }
}
