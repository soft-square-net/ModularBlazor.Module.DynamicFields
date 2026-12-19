using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class AddDisplays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dynamicfields_displays",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    FieldKey = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Key = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    DraftJson = table.Column<string>(type: "longtext", nullable: false),
                    LatestRevision = table.Column<int>(type: "int", nullable: false),
                    HasDraftChanges = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    CreatedBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dynamicfields_displays", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "dynamicfields_integration_inbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Type = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Source = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dynamicfields_integration_inbox", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "dynamicfields_integration_outbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Type = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Envelope = table.Column<string>(type: "longtext", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    SentAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    LastError = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dynamicfields_integration_outbox", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "dynamicfields_display_revisions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    Number = table.Column<int>(type: "int", nullable: false),
                    Fits = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    SnapshotJson = table.Column<string>(type: "longtext", nullable: false),
                    PublishedBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    DisplayId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dynamicfields_display_revisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_dynamicfields_display_revisions_dynamicfields_displays_Displ~",
                        column: x => x.DisplayId,
                        principalTable: "dynamicfields_displays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_dynamicfields_display_revisions_DisplayId_Number",
                table: "dynamicfields_display_revisions",
                columns: new[] { "DisplayId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dynamicfields_displays_TenantId",
                table: "dynamicfields_displays",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_dynamicfields_displays_TenantId_FieldKey_Key",
                table: "dynamicfields_displays",
                columns: new[] { "TenantId", "FieldKey", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dynamicfields_integration_inbox_ProcessedAt",
                table: "dynamicfields_integration_inbox",
                column: "ProcessedAt");

            migrationBuilder.CreateIndex(
                name: "IX_dynamicfields_integration_outbox_SentAt_OccurredAt",
                table: "dynamicfields_integration_outbox",
                columns: new[] { "SentAt", "OccurredAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dynamicfields_display_revisions");

            migrationBuilder.DropTable(
                name: "dynamicfields_integration_inbox");

            migrationBuilder.DropTable(
                name: "dynamicfields_integration_outbox");

            migrationBuilder.DropTable(
                name: "dynamicfields_displays");
        }
    }
}
