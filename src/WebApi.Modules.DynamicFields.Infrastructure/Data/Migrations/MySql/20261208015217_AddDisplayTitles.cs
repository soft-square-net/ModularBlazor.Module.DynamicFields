using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class AddDisplayTitles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PublishedTitleAr",
                table: "dynamicfields_displays",
                type: "varchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublishedTitleEn",
                table: "dynamicfields_displays",
                type: "varchar(120)",
                maxLength: 120,
                nullable: true);

            // Existing published displays get the titles of their newest revision (its "ar" and "en" texts; a regional one
            // such as "ar-EG" is picked up the next time the display is published). FieldDisplay.Publish keeps them after.
            migrationBuilder.Sql("UPDATE `dynamicfields_displays` d JOIN `dynamicfields_display_revisions` r ON r.`DisplayId` = d.`Id` AND r.`Number` = d.`LatestRevision` SET d.`PublishedTitleAr` = LEFT(JSON_UNQUOTE(JSON_EXTRACT(r.`SnapshotJson`, '$.title.ar')), 120), d.`PublishedTitleEn` = LEFT(JSON_UNQUOTE(JSON_EXTRACT(r.`SnapshotJson`, '$.title.en')), 120) WHERE d.`LatestRevision` > 0 AND JSON_VALID(r.`SnapshotJson`)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PublishedTitleAr",
                table: "dynamicfields_displays");

            migrationBuilder.DropColumn(
                name: "PublishedTitleEn",
                table: "dynamicfields_displays");
        }
    }
}
