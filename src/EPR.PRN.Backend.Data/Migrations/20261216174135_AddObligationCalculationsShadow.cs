using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EPR.PRN.Backend.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddObligationCalculationsShadow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmptyCdpCalculations",
                columns: table => new
                {
                    SubmitterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    WriteToMaster = table.Column<bool>(type: "bit", nullable: false),
                    CalculatedOn = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmptyCdpCalculations", x => new { x.SubmitterId, x.Year, x.WriteToMaster });
                });

            migrationBuilder.CreateTable(
                name: "ObligationCalculationsShadow",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrganisationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MaterialId = table.Column<int>(type: "int", nullable: false),
                    MaterialObligationValue = table.Column<int>(type: "int", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    CalculatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Tonnage = table.Column<int>(type: "int", nullable: false),
                    SubmitterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmitterTypeId = table.Column<int>(type: "int", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ObligationCalculationsShadow", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ObligationCalculationsShadow_Material_MaterialId",
                        column: x => x.MaterialId,
                        principalTable: "Material",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ObligationCalculationsShadow_ObligationCalculationOrganisationSubmitterType_SubmitterTypeId",
                        column: x => x.SubmitterTypeId,
                        principalTable: "ObligationCalculationOrganisationSubmitterType",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ObligationCalculationsShadow_MaterialId",
                table: "ObligationCalculationsShadow",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_ObligationCalculationsShadow_SubmitterId_Year_CalculatedOn",
                table: "ObligationCalculationsShadow",
                columns: new[] { "SubmitterId", "Year", "CalculatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_ObligationCalculationsShadow_SubmitterTypeId",
                table: "ObligationCalculationsShadow",
                column: "SubmitterTypeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmptyCdpCalculations");

            migrationBuilder.DropTable(
                name: "ObligationCalculationsShadow");
        }
    }
}
