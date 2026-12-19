using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data.Migrations.Oracle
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
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    FieldKey = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Key = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    DraftJson = table.Column<string>(type: "NCLOB", nullable: false),
                    LatestRevision = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    HasDraftChanges = table.Column<bool>(type: "BOOLEAN", nullable: false),
                    CreatedBy = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dynamicfields_displays", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "dynamicfields_integration_inbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    Type = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    Source = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dynamicfields_integration_inbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "dynamicfields_integration_outbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    Type = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Envelope = table.Column<string>(type: "NVARCHAR2(2000)", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    Attempts = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    LastError = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dynamicfields_integration_outbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "dynamicfields_display_revisions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    Number = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Fits = table.Column<string>(type: "NVARCHAR2(32)", maxLength: 32, nullable: false),
                    SnapshotJson = table.Column<string>(type: "NCLOB", nullable: false),
                    PublishedBy = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    DisplayId = table.Column<int>(type: "NUMBER(10)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dynamicfields_display_revisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_dynamicfields_display_revisions_dynamicfields_displays_DisplayId",
                        column: x => x.DisplayId,
                        principalTable: "dynamicfields_displays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_dynamicfields_display_revisions_DisplayId_Number",
                table: "dynamicfields_display_revisions",
                columns: new[] { "DisplayId", "Number" },
                unique: true,
                filter: "\"DisplayId\" IS NOT NULL");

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
