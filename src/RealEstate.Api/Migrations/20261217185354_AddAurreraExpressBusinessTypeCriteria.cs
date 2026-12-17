using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAurreraExpressBusinessTypeCriteria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "business_type_criteria",
                columns: new[] { "id", "acceptable_land_use_categories", "anchor_category_keys", "benefits_from_nearby_residential_growth", "competitor_exclusion_radius_meters", "denue_search_term", "display_name", "google_places_type", "huff_distance_decay_exponent_override", "key", "max_lot_size_sqm", "min_anchors_nearby", "min_building_height_meters", "min_cus_ratio", "min_frontage_meters", "min_lot_size_sqm", "min_parking_spaces", "min_population_in_radius", "notes", "own_brand_names", "population_radius_km", "prefers_corner_lot", "prefers_high_traffic", "prefers_primary_road_access", "requires_paved_street_access", "requires_regular_shape" },
                values: new object[] { 42, "Urbano,Comercial", null, true, 700, "bodega aurrera express", "Bodega Aurrera Express", "supermarket", 2.0, "aurrera_express", 1500.0, null, null, null, 20.0, 800.0, null, 12000, "Estimación propia (formato de proximidad, no el hipermercado de 'Bodega Aurrera' id 36) — no validada con la cadena. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de este formato (y no de la Bodega Aurrera grande) en DENUE/Google Places.", "BODEGA AURRERA EXPRESS", 1.5, true, true, true, false, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 42);
        }
    }
}
