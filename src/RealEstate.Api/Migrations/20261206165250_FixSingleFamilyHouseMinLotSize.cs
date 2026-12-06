using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class FixSingleFamilyHouseMinLotSize : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 15,
                columns: new[] { "min_lot_size_sqm", "notes" },
                values: new object[] { 40.0, "40 m² por indicación directa del usuario (2026-12-01), reemplazando la estimación anterior de 120 m²." });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 15,
                columns: new[] { "min_lot_size_sqm", "notes" },
                values: new object[] { 120.0, "Estimación; dimensiones de mercado típicas para una casa unifamiliar de clase media, sin restricción de precio/ingreso (a diferencia de \"Casa de Interés Social\"). Verificar contra el reglamento municipal específico." });
        }
    }
}
