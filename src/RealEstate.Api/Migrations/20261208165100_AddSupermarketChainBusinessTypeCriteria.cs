using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddSupermarketChainBusinessTypeCriteria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "business_type_criteria",
                columns: new[] { "id", "acceptable_land_use_categories", "anchor_category_keys", "benefits_from_nearby_residential_growth", "competitor_exclusion_radius_meters", "denue_search_term", "display_name", "google_places_type", "huff_distance_decay_exponent_override", "key", "max_lot_size_sqm", "min_anchors_nearby", "min_building_height_meters", "min_cus_ratio", "min_frontage_meters", "min_lot_size_sqm", "min_parking_spaces", "min_population_in_radius", "notes", "own_brand_names", "population_radius_km", "prefers_corner_lot", "prefers_high_traffic", "prefers_primary_road_access", "requires_regular_shape" },
                values: new object[,]
                {
                    { 35, "Urbano,Comercial", null, true, 1500, "walmart", "Walmart", "supermarket", 1.3, "supermarket_walmart", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "WALMART", 3.0, null, null, true, null },
                    { 36, "Urbano,Comercial", null, true, 1500, "bodega aurrera", "Bodega Aurrera", "supermarket", 1.3, "supermarket_bodega_aurrera", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "BODEGA AURRERA", 3.0, null, null, true, null },
                    { 37, "Urbano,Comercial", null, true, 1500, "soriana", "Soriana", "supermarket", 1.3, "supermarket_soriana", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "SORIANA", 3.0, null, null, true, null },
                    { 38, "Urbano,Comercial", null, true, 1500, "chedraui", "Chedraui", "supermarket", 1.3, "supermarket_chedraui", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "CHEDRAUI", 3.0, null, null, true, null },
                    { 39, "Urbano,Comercial", null, true, 1500, "la comer", "La Comer", "supermarket", 1.3, "supermarket_lacomer", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Riesgo conocido (2026-12-08, refinado en revisión): el regex de marca (\"LA COMER\" como frase, no solo \"comer\") no debería dar falsos positivos de marca — el riesgo real está más arriba, en el término de búsqueda de DENUE/Google Places (\"la comer\"), que podría traer como oferta/competencia establecimientos no relacionados cuyo nombre solo contenga \"comer\" (ej. una lonchería o comedor), si la búsqueda de esas APIs no es de frase exacta. Verificar con el primer recompute.", "LA COMER", 3.0, null, null, true, null },
                    { 40, "Urbano,Comercial", null, true, 1500, "fresko", "Fresko", "supermarket", 1.3, "supermarket_fresko", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica (banner de La Comer). Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "FRESKO", 3.0, null, null, true, null },
                    { 41, "Urbano,Comercial", null, true, 1500, "city market", "City Market", "supermarket", 1.3, "supermarket_citymarket", null, null, null, null, 40.0, 3000.0, null, 25000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica (banner de La Comer). Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "CITY MARKET", 3.0, null, null, true, null }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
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
        }
    }
}
