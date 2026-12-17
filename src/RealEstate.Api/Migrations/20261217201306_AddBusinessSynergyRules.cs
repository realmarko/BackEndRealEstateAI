using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddBusinessSynergyRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "business_synergy_rules",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    evaluated_giro_key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    nearby_giro_label = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    nearby_giro_keywords = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    effect_type = table.Column<int>(type: "integer", nullable: false),
                    score_delta = table.Column<int>(type: "integer", nullable: true),
                    radius_meters = table.Column<int>(type: "integer", nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_business_synergy_rules", x => x.id);
                });

            migrationBuilder.InsertData(
                table: "business_synergy_rules",
                columns: new[] { "id", "effect_type", "evaluated_giro_key", "nearby_giro_keywords", "nearby_giro_label", "notes", "radius_meters", "score_delta" },
                values: new object[,]
                {
                    { 1, 0, "convenience_store", "taqueria,antojitos,tacos", "Taquería/antojitos", "Fase 0: 61.7% de cobertura real (DENUE+Places) en la muestra de 11 municipios. Sección 8 del documento de referencia (OXXO: comida rápida al paso).", 200, 10 },
                    { 2, 0, "convenience_store", "estetica,barberia,salon de belleza", "Estética/barbería", "Fase 0: 80.9% de cobertura real — el giro satélite mejor cubierto de la muestra.", 200, 8 },
                    { 3, 0, "convenience_store", "ferreteria,tlapaleria", "Ferretería/tlapalería", "Fase 0: 53.2% de cobertura real.", 200, 5 },
                    { 4, 0, "pharmacy", "laboratorio clinico,laboratorio de analisis,analisis clinicos", "Laboratorio clínico", "Fase 0: 57.4% de cobertura real. Sección 8 (Farmacia: laboratorios de análisis clínicos).", 200, 10 },
                    { 5, 0, "pharmacy", "consultorio medico,consultorio dental,clinica dental", "Consultorio médico/dental", "No medido directamente en Fase 0 (se probó 'laboratorio clinico', no 'consultorio') — estimación por analogía, verificar cobertura real antes de confiar en el número.", 200, 8 },
                    { 6, 0, "supermarket", "tortilleria,panaderia", "Tortillería/panadería", "Fase 0: 51.1% de cobertura real para 'tortilleria'. Sección 8 (Supermercado/descuento: tortillerías y panaderías tradicionales).", 200, 6 }
                });

            migrationBuilder.CreateIndex(
                name: "ix_business_synergy_rules_evaluated_giro_key",
                table: "business_synergy_rules",
                column: "evaluated_giro_key");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "business_synergy_rules");
        }
    }
}
