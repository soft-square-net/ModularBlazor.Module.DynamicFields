using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data.Migrations.MySql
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
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PreviewAssetId",
                table: "dynamicfields_displays",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Tags",
                table: "dynamicfields_displays",
                type: "varchar(493)",
                maxLength: 493,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Views",
                table: "dynamicfields_displays",
                type: "varchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "|default|");

            // Existing displays get the library columns of their listed version: the newest revision, else the draft (whose
            // titles are listed too, for its author's library). Tags and the preview image are new, so they stay empty;
            // AmpReady is "has an AMP tree" here, and exact from the next save or publish on.
            migrationBuilder.Sql("UPDATE `dynamicfields_displays` d JOIN `dynamicfields_display_revisions` r ON r.`DisplayId` = d.`Id` AND r.`Number` = d.`LatestRevision` SET d.`Views` = CONCAT('|default|', CASE WHEN JSON_EXTRACT(r.`SnapshotJson`, '$.trees.mobile') IS NOT NULL THEN 'mobile|' ELSE '' END, CASE WHEN JSON_EXTRACT(r.`SnapshotJson`, '$.trees.tablet') IS NOT NULL THEN 'tablet|' ELSE '' END, CASE WHEN JSON_EXTRACT(r.`SnapshotJson`, '$.trees.desktop') IS NOT NULL THEN 'desktop|' ELSE '' END, CASE WHEN JSON_EXTRACT(r.`SnapshotJson`, '$.trees.amp') IS NOT NULL THEN 'amp|' ELSE '' END), d.`AmpReady` = CASE WHEN JSON_EXTRACT(r.`SnapshotJson`, '$.trees.amp') IS NOT NULL THEN 1 ELSE 0 END WHERE d.`LatestRevision` > 0 AND JSON_VALID(r.`SnapshotJson`)");
            migrationBuilder.Sql("UPDATE `dynamicfields_displays` d SET `Views` = CONCAT('|default|', CASE WHEN JSON_EXTRACT(d.`DraftJson`, '$.trees.mobile') IS NOT NULL THEN 'mobile|' ELSE '' END, CASE WHEN JSON_EXTRACT(d.`DraftJson`, '$.trees.tablet') IS NOT NULL THEN 'tablet|' ELSE '' END, CASE WHEN JSON_EXTRACT(d.`DraftJson`, '$.trees.desktop') IS NOT NULL THEN 'desktop|' ELSE '' END, CASE WHEN JSON_EXTRACT(d.`DraftJson`, '$.trees.amp') IS NOT NULL THEN 'amp|' ELSE '' END), `AmpReady` = CASE WHEN JSON_EXTRACT(d.`DraftJson`, '$.trees.amp') IS NOT NULL THEN 1 ELSE 0 END, `PublishedTitleAr` = LEFT(JSON_UNQUOTE(JSON_EXTRACT(d.`DraftJson`, '$.title.ar')), 120), `PublishedTitleEn` = LEFT(JSON_UNQUOTE(JSON_EXTRACT(d.`DraftJson`, '$.title.en')), 120) WHERE d.`LatestRevision` = 0 AND JSON_VALID(d.`DraftJson`)");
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
