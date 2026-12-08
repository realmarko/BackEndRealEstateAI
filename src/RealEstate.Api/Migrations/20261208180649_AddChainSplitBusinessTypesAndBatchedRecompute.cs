using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddChainSplitBusinessTypesAndBatchedRecompute : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "recompute_run_id",
                table: "oportunidad_scores",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "oportunidad_recompute_runs",
                columns: table => new
                {
                    giro_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    total_agebs = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_oportunidad_recompute_runs", x => x.giro_key);
                });

            migrationBuilder.InsertData(
                table: "business_type_criteria",
                columns: new[] { "id", "acceptable_land_use_categories", "anchor_category_keys", "benefits_from_nearby_residential_growth", "competitor_exclusion_radius_meters", "denue_search_term", "display_name", "google_places_type", "huff_distance_decay_exponent_override", "key", "max_lot_size_sqm", "min_anchors_nearby", "min_building_height_meters", "min_cus_ratio", "min_frontage_meters", "min_lot_size_sqm", "min_parking_spaces", "min_population_in_radius", "notes", "own_brand_names", "population_radius_km", "prefers_corner_lot", "prefers_high_traffic", "prefers_primary_road_access", "requires_regular_shape" },
                values: new object[,]
                {
                    { 29, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 400, "farmacias guadalajara", "Farmacias Guadalajara", "pharmacy", 2.2999999999999998, "pharmacy_guadalajara", 2000.0, null, null, null, 10.0, 250.0, null, 8000, "Mismos criterios de sitio que 'Farmacia' genérica (id 2) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "FARMACIAS GUADALAJARA", 1.5, true, null, true, null },
                    { 30, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 400, "farmacias del ahorro", "Farmacias del Ahorro", "pharmacy", 2.2999999999999998, "pharmacy_ahorro", 2000.0, null, null, null, 10.0, 250.0, null, 8000, "Mismos criterios de sitio que 'Farmacia' genérica (id 2) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "FARMACIAS DEL AHORRO", 1.5, true, null, true, null },
                    { 31, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 400, "farmacias similares", "Farmacias Similares", "pharmacy", 2.2999999999999998, "pharmacy_similares", 2000.0, null, null, null, 10.0, 250.0, null, 8000, "Mismos criterios de sitio que 'Farmacia' genérica (id 2) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "FARMACIAS SIMILARES", 1.5, true, null, true, null },
                    { 32, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 400, "farmacia san pablo", "Farmacia San Pablo", "pharmacy", 2.2999999999999998, "pharmacy_sanpablo", 2000.0, null, null, null, 10.0, 250.0, null, 8000, "Mismos criterios que 'Farmacia' (id 2) — fila separada para canibalización por cadena. Verificar con el primer recompute. Riesgo: \"San Pablo\" es también colonia real en Puebla — una farmacia independiente nombrada así se contaría como canibalización por error.", "FARMACIA SAN PABLO", 1.5, true, null, true, null },
                    { 33, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 800, "little caesars", "Little Caesars", "meal_takeaway", 2.1000000000000001, "pizzeria_littlecaesars", 600.0, null, null, null, 6.0, 80.0, null, 6000, "Mismos criterios de sitio que 'Pizzería' genérica (id 23) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "LITTLE CAESARS", 1.5, null, true, true, null },
                    { 34, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 800, "domino's pizza", "Domino's Pizza", "meal_takeaway", 2.1000000000000001, "pizzeria_dominos", 600.0, null, null, null, 6.0, 80.0, null, 6000, "Mismos criterios de sitio que 'Pizzería' genérica (id 23) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "DOMINO'S PIZZA", 1.5, null, true, true, null },
                    { 35, "Urbano,Comercial", null, true, 1500, "walmart", "Walmart", "supermarket", 1.3, "supermarket_walmart", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "WALMART", 3.0, null, null, true, null },
                    { 36, "Urbano,Comercial", null, true, 1500, "bodega aurrera", "Bodega Aurrera", "supermarket", 1.3, "supermarket_bodega_aurrera", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "BODEGA AURRERA", 3.0, null, null, true, null },
                    { 37, "Urbano,Comercial", null, true, 1500, "soriana", "Soriana", "supermarket", 1.3, "supermarket_soriana", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "SORIANA", 3.0, null, null, true, null },
                    { 38, "Urbano,Comercial", null, true, 1500, "chedraui", "Chedraui", "supermarket", 1.3, "supermarket_chedraui", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "CHEDRAUI", 3.0, null, null, true, null },
                    { 39, "Urbano,Comercial", null, true, 1500, "la comer", "La Comer", "supermarket", 1.3, "supermarket_lacomer", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios que 'Supermercado' (id 6) — fila separada para canibalización por cadena. Riesgo: el término de búsqueda \"la comer\" podría traer oferta no relacionada cuyo nombre solo contenga \"comer\" (ej. una lonchería), si DENUE/Places no buscan frase exacta. Verificar con el primer recompute.", "LA COMER", 3.0, null, null, true, null },
                    { 40, "Urbano,Comercial", null, true, 1500, "fresko", "Fresko", "supermarket", 1.3, "supermarket_fresko", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica (banner de La Comer). Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "FRESKO", 3.0, null, null, true, null },
                    { 41, "Urbano,Comercial", null, true, 1500, "city market", "City Market", "supermarket", 1.3, "supermarket_citymarket", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica (banner de La Comer). Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "CITY MARKET", 3.0, null, null, true, null }
                });

            migrationBuilder.CreateIndex(
                name: "ix_oportunidad_scores_giro_key_recompute_run_id",
                table: "oportunidad_scores",
                columns: new[] { "giro_key", "recompute_run_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "oportunidad_recompute_runs");

            migrationBuilder.DropIndex(
                name: "ix_oportunidad_scores_giro_key_recompute_run_id",
                table: "oportunidad_scores");

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 29);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 30);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 31);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 32);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 33);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 34);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 35);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 36);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 37);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 38);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 39);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 40);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 41);

            migrationBuilder.DropColumn(
                name: "recompute_run_id",
                table: "oportunidad_scores");
        }
    }
}
