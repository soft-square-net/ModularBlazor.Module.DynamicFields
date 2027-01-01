using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class AddDisplayTitles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PublishedTitleAr",
                schema: "dynamicfields",
                table: "displays",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublishedTitleEn",
                schema: "dynamicfields",
                table: "displays",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            // Existing published displays get the titles of their newest revision (its "ar" and "en" texts; a regional one
            // such as "ar-EG" is picked up the next time the display is published). FieldDisplay.Publish keeps them after.
            migrationBuilder.Sql("UPDATE d SET [PublishedTitleAr] = LEFT(JSON_VALUE(r.[SnapshotJson], '$.title.ar'), 120), [PublishedTitleEn] = LEFT(JSON_VALUE(r.[SnapshotJson], '$.title.en'), 120) FROM [dynamicfields].[displays] d JOIN [dynamicfields].[display_revisions] r ON r.[DisplayId] = d.[Id] AND r.[Number] = d.[LatestRevision] WHERE d.[LatestRevision] > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PublishedTitleAr",
                schema: "dynamicfields",
                table: "displays");

            migrationBuilder.DropColumn(
                name: "PublishedTitleEn",
                schema: "dynamicfields",
                table: "displays");
        }
    }
}
