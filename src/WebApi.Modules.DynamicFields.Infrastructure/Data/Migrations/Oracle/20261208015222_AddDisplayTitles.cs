using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data.Migrations.Oracle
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
                type: "NVARCHAR2(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublishedTitleEn",
                table: "dynamicfields_displays",
                type: "NVARCHAR2(120)",
                maxLength: 120,
                nullable: true);

            // Existing published displays get the titles of their newest revision (its "ar" and "en" texts; a regional one
            // such as "ar-EG" is picked up the next time the display is published). FieldDisplay.Publish keeps them after.
            migrationBuilder.Sql("UPDATE \"dynamicfields_displays\" d SET (\"PublishedTitleAr\", \"PublishedTitleEn\") = (SELECT TO_NCHAR(SUBSTR(JSON_VALUE(TO_CLOB(r.\"SnapshotJson\"), '$.title.ar' RETURNING VARCHAR2(4000)), 1, 120)), TO_NCHAR(SUBSTR(JSON_VALUE(TO_CLOB(r.\"SnapshotJson\"), '$.title.en' RETURNING VARCHAR2(4000)), 1, 120)) FROM \"dynamicfields_display_revisions\" r WHERE r.\"DisplayId\" = d.\"Id\" AND r.\"Number\" = d.\"LatestRevision\") WHERE d.\"LatestRevision\" > 0");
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
