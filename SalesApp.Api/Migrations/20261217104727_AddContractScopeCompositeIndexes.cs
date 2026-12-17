using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SalesApp.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddContractScopeCompositeIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Contracts_MatriculaId_IsActive_SaleStartDate",
                table: "Contracts",
                columns: new[] { "MatriculaId", "IsActive", "SaleStartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_TempMatricula_IsActive_SaleStartDate",
                table: "Contracts",
                columns: new[] { "TempMatricula", "IsActive", "SaleStartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_UserInternalId_IsActive_SaleStartDate",
                table: "Contracts",
                columns: new[] { "UserInternalId", "IsActive", "SaleStartDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Contracts_MatriculaId_IsActive_SaleStartDate",
                table: "Contracts");

            migrationBuilder.DropIndex(
                name: "IX_Contracts_TempMatricula_IsActive_SaleStartDate",
                table: "Contracts");

            migrationBuilder.DropIndex(
                name: "IX_Contracts_UserInternalId_IsActive_SaleStartDate",
                table: "Contracts");
        }
    }
}
