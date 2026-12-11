using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SalesApp.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddLateChecklist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContractStatusHistories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ContractId = table.Column<int>(type: "INTEGER", nullable: false),
                    FromStatusId = table.Column<int>(type: "INTEGER", nullable: true),
                    ToStatusId = table.Column<int>(type: "INTEGER", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractStatusHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContractStatusHistories_Contracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "Contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LateChecklistItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ContractId = table.Column<int>(type: "INTEGER", nullable: false),
                    OpenedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CurrentLateLevel = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Outcome = table.Column<int>(type: "INTEGER", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LateChecklistItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LateChecklistItems_Contracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "Contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LateChecklistAssignments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ItemId = table.Column<int>(type: "INTEGER", nullable: false),
                    AssignedUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AssignedByUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AssignedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LateChecklistAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LateChecklistAssignments_LateChecklistItems_ItemId",
                        column: x => x.ItemId,
                        principalTable: "LateChecklistItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LateChecklistContactAttempts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ItemId = table.Column<int>(type: "INTEGER", nullable: false),
                    Result = table.Column<int>(type: "INTEGER", nullable: false),
                    Channel = table.Column<int>(type: "INTEGER", nullable: false),
                    AttemptedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LateChecklistContactAttempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LateChecklistContactAttempts_LateChecklistItems_ItemId",
                        column: x => x.ItemId,
                        principalTable: "LateChecklistItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractStatusHistories_ContractId_ChangedAt",
                table: "ContractStatusHistories",
                columns: new[] { "ContractId", "ChangedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LateChecklistItems_ContractId_Outcome",
                table: "LateChecklistItems",
                columns: new[] { "ContractId", "Outcome" });

            migrationBuilder.CreateIndex(
                name: "IX_LateChecklistItems_OpenedAt",
                table: "LateChecklistItems",
                column: "OpenedAt");

            migrationBuilder.CreateIndex(
                name: "IX_LateChecklistAssignments_AssignedUserId",
                table: "LateChecklistAssignments",
                column: "AssignedUserId");

            migrationBuilder.CreateIndex(
                name: "IX_LateChecklistAssignments_ItemId_AssignedUserId",
                table: "LateChecklistAssignments",
                columns: new[] { "ItemId", "AssignedUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LateChecklistContactAttempts_ItemId_AttemptedAt",
                table: "LateChecklistContactAttempts",
                columns: new[] { "ItemId", "AttemptedAt" });

            // Backfill: open one cycle for every contract that is already late.
            migrationBuilder.Sql(@"
INSERT INTO LateChecklistItems (ContractId, OpenedAt, CurrentLateLevel, Outcome, ClosedAt)
SELECT c.Id, c.UpdatedAt, s.Name, 0, NULL
FROM Contracts c
JOIN ContractStatuses s ON s.Id = c.ContractStatusId
WHERE s.Name IN ('Late1', 'Late2', 'Late3') AND c.IsActive = 1;");

            // Feature flag (disabled by default; SuperAdmin always bypasses).
            migrationBuilder.Sql(@"
INSERT INTO FeatureFlags (""Key"", Name, Description, IsEnabled, CreatedAt, UpdatedAt)
SELECT 'late_checklist', 'Checklist de Atrasados',
       'Habilita o menu e a rota #/late-checklist para usuários não-SuperAdmin.',
       0, datetime('now'), datetime('now')
WHERE NOT EXISTS (SELECT 1 FROM FeatureFlags WHERE ""Key"" = 'late_checklist');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "LateChecklistAssignments");
            migrationBuilder.DropTable(name: "LateChecklistContactAttempts");
            migrationBuilder.DropTable(name: "LateChecklistItems");
            migrationBuilder.DropTable(name: "ContractStatusHistories");
            migrationBuilder.Sql("DELETE FROM FeatureFlags WHERE \"Key\" = 'late_checklist';");
        }
    }
}
