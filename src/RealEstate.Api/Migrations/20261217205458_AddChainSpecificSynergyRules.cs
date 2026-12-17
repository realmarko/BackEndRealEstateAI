using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddChainSpecificSynergyRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "business_synergy_rules",
                columns: new[] { "id", "effect_type", "evaluated_giro_key", "nearby_giro_keywords", "nearby_giro_label", "notes", "radius_meters", "score_delta" },
                values: new object[,]
                {
                    { 10, 0, "pharmacy_guadalajara", "laboratorio clinico,laboratorio de analisis,analisis clinicos", "Laboratorio clínico", "Mismo delta que pharmacy (id 4). Desglose propio de Fase 0 para esta cadena: 76.9% (10/13).", 200, 10 },
                    { 11, 0, "pharmacy_ahorro", "laboratorio clinico,laboratorio de analisis,analisis clinicos", "Laboratorio clínico", "Mismo delta que pharmacy (id 4). Desglose propio de Fase 0 para esta cadena: 85.7% (18/21).", 200, 10 },
                    { 12, 0, "pharmacy_similares", "laboratorio clinico,laboratorio de analisis,analisis clinicos", "Laboratorio clínico", "Mismo delta que pharmacy (id 4). Desglose propio de Fase 0 para esta cadena: 73.7% (14/19).", 200, 10 },
                    { 13, 0, "supermarket_bodega_aurrera", "tortilleria,panaderia", "Tortillería/panadería", "Mismo delta que supermarket (id 6). Desglose propio de Fase 0 para esta cadena: 57.1% (8/14).", 200, 6 },
                    { 14, 0, "aurrera_express", "tortilleria,panaderia", "Tortillería/panadería", "Mismo delta que supermarket (id 6). Desglose propio de Fase 0 para esta cadena: 60% (6/10).", 200, 6 },
                    { 15, 0, "supermarket_chedraui", "tortilleria,panaderia", "Tortillería/panadería", "Mismo delta que supermarket (id 6). Desglose propio de Fase 0 para esta cadena: 53.3% (8/15).", 200, 6 }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "business_synergy_rules",
                keyColumn: "id",
                keyValue: 10);

            migrationBuilder.DeleteData(
                table: "business_synergy_rules",
                keyColumn: "id",
                keyValue: 11);

            migrationBuilder.DeleteData(
                table: "business_synergy_rules",
                keyColumn: "id",
                keyValue: 12);

            migrationBuilder.DeleteData(
                table: "business_synergy_rules",
                keyColumn: "id",
                keyValue: 13);

            migrationBuilder.DeleteData(
                table: "business_synergy_rules",
                keyColumn: "id",
                keyValue: 14);

            migrationBuilder.DeleteData(
                table: "business_synergy_rules",
                keyColumn: "id",
                keyValue: 15);
        }
    }
}
