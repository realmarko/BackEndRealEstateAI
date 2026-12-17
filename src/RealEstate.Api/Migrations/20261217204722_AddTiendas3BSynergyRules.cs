using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddTiendas3BSynergyRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "business_synergy_rules",
                columns: new[] { "id", "effect_type", "evaluated_giro_key", "nearby_giro_keywords", "nearby_giro_label", "notes", "radius_meters", "score_delta" },
                values: new object[,]
                {
                    { 7, 0, "tiendas_3b", "taqueria,antojitos,tacos", "Taquería/antojitos", "Mismo delta que convenience_store (id 1) — 3B es el mismo formato de conveniencia que OXXO. Muestra propia de 3B en Fase 0: 67% (2/3), consistente pero insuficiente para calibrar un número distinto.", 200, 10 },
                    { 8, 0, "tiendas_3b", "estetica,barberia,salon de belleza", "Estética/barbería", "Mismo delta que convenience_store (id 2). Muestra propia de 3B en Fase 0: 100% (3/3).", 200, 8 },
                    { 9, 0, "tiendas_3b", "ferreteria,tlapaleria", "Ferretería/tlapalería", "Mismo delta que convenience_store (id 3). Muestra propia de 3B en Fase 0: 100% (3/3).", 200, 5 }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "business_synergy_rules",
                keyColumn: "id",
                keyValue: 7);

            migrationBuilder.DeleteData(
                table: "business_synergy_rules",
                keyColumn: "id",
                keyValue: 8);

            migrationBuilder.DeleteData(
                table: "business_synergy_rules",
                keyColumn: "id",
                keyValue: 9);
        }
    }
}
