using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AdjustAutoZoneLotSizeAndFrontage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // AutoZone (id 43) — real site-requirement figures from the user (2026-12-20),
            // replacing the "estimación propia" placeholders seeded in
            // AdjustCannibalizationRadiiAndAddAutoZoneElektraCoppel (300 sqm / 12 m).
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 43,
                columns: new[] { "min_lot_size_sqm", "min_frontage_meters", "notes" },
                values: new object[] { 2000.0, 40.0, "Mínimo de lote (2000 m²) y frente mínimo (40 m) indicados directamente por el usuario (2026-12-20), reemplazando la estimación propia anterior (300 m² / 12 m)." });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 43,
                columns: new[] { "min_lot_size_sqm", "min_frontage_meters", "notes" },
                values: new object[] { 300.0, 12.0, "Estimación propia (formato de tienda especializada en autopartes) — no validada con la cadena. Radio de competencia (2.5 km) indicado directamente por el usuario (2026-12-18)." });
        }
    }
}
