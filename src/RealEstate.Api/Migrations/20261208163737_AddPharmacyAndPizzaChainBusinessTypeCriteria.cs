using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPharmacyAndPizzaChainBusinessTypeCriteria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "business_type_criteria",
                columns: new[] { "id", "acceptable_land_use_categories", "anchor_category_keys", "benefits_from_nearby_residential_growth", "competitor_exclusion_radius_meters", "denue_search_term", "display_name", "google_places_type", "huff_distance_decay_exponent_override", "key", "max_lot_size_sqm", "min_anchors_nearby", "min_building_height_meters", "min_cus_ratio", "min_frontage_meters", "min_lot_size_sqm", "min_parking_spaces", "min_population_in_radius", "notes", "own_brand_names", "population_radius_km", "prefers_corner_lot", "prefers_high_traffic", "prefers_primary_road_access", "requires_regular_shape" },
                values: new object[,]
                {
                    { 29, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 400, "farmacias guadalajara", "Farmacias Guadalajara", "pharmacy", 2.2999999999999998, "pharmacy_guadalajara", 2000.0, null, null, null, 10.0, 250.0, null, 8000, "Mismos criterios de sitio que 'Farmacia' genérica (id 2) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "FARMACIAS GUADALAJARA", 1.5, true, null, true, null },
                    { 30, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 400, "farmacias del ahorro", "Farmacias del Ahorro", "pharmacy", 2.2999999999999998, "pharmacy_ahorro", 2000.0, null, null, null, 10.0, 250.0, null, 8000, "Mismos criterios de sitio que 'Farmacia' genérica (id 2) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "FARMACIAS DEL AHORRO", 1.5, true, null, true, null },
                    { 31, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 400, "farmacias similares", "Farmacias Similares", "pharmacy", 2.2999999999999998, "pharmacy_similares", 2000.0, null, null, null, 10.0, 250.0, null, 8000, "Mismos criterios de sitio que 'Farmacia' genérica (id 2) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "FARMACIAS SIMILARES", 1.5, true, null, true, null },
                    { 32, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 400, "farmacia san pablo", "Farmacia San Pablo", "pharmacy", 2.2999999999999998, "pharmacy_sanpablo", 2000.0, null, null, null, 10.0, 250.0, null, 8000, "Mismos criterios de sitio que 'Farmacia' genérica (id 2) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places. Riesgo conocido (revisión 2026-12-08): \"San Pablo\" es también una colonia real en Puebla — una farmacia independiente nombrada así por la colonia, sin relación con la cadena, se contaría como canibalización por error. No hay forma confiable de distinguirlos sin verificar manualmente contra DENUE.", "FARMACIA SAN PABLO", 1.5, true, null, true, null },
                    { 33, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 800, "little caesars", "Little Caesars", "meal_takeaway", 2.1000000000000001, "pizzeria_littlecaesars", 600.0, null, null, null, 6.0, 80.0, null, 6000, "Mismos criterios de sitio que 'Pizzería' genérica (id 23) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "LITTLE CAESARS", 1.5, null, true, true, null },
                    { 34, "Urbano,Comercial", "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", true, 800, "domino's pizza", "Domino's Pizza", "meal_takeaway", 2.1000000000000001, "pizzeria_dominos", 600.0, null, null, null, 6.0, 80.0, null, 6000, "Mismos criterios de sitio que 'Pizzería' genérica (id 23) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places.", "DOMINO'S PIZZA", 1.5, null, true, true, null }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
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
        }
    }
}
