using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddNetoBaraWaldosBusinessTypeCriteria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Three more discount/convenience-format retail giros, same "neighborhood foot-traffic"
            // family as Tiendas 3B/Oxxo (see AnchorCategoryKeys below). Neto's dimensions (220-350 m²
            // lot, 10 m frontage) were given directly by the user (2026-12-06); Bara and Waldo's are
            // this app's own general estimates for a similar-format discount store, not sourced from
            // either chain — see each row's own Notes.
            migrationBuilder.InsertData(
                table: "business_type_criteria",
                columns: new[] { "id", "acceptable_land_use_categories", "anchor_category_keys", "benefits_from_nearby_residential_growth", "competitor_exclusion_radius_meters", "denue_search_term", "display_name", "google_places_type", "key", "max_lot_size_sqm", "min_anchors_nearby", "min_building_height_meters", "min_cus_ratio", "min_frontage_meters", "min_lot_size_sqm", "min_parking_spaces", "min_population_in_radius", "notes", "population_radius_km", "prefers_corner_lot", "prefers_high_traffic", "prefers_primary_road_access", "requires_regular_shape" },
                values: new object[,]
                {
                    {
                        26,
                        "Urbano,Comercial",
                        "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica",
                        true,
                        500,
                        "tiendas neto",
                        "Neto",
                        null,
                        "tiendas_neto",
                        350.0,
                        null,
                        null,
                        null,
                        10.0,
                        220.0,
                        null,
                        null,
                        "Superficie (220-350 m²) y frente mínimo (10 m) indicados directamente por el usuario (2026-12-06). Radio de competencia y categorías de uso de suelo son estimación propia, no validada con la cadena.",
                        null,
                        true,
                        true,
                        true,
                        null
                    },
                    {
                        27,
                        "Urbano,Comercial",
                        "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica",
                        true,
                        500,
                        "tiendas bara",
                        "Bara",
                        null,
                        "bara",
                        400.0,
                        null,
                        null,
                        null,
                        8.0,
                        200.0,
                        null,
                        null,
                        "Estimación propia (formato similar a Tiendas 3B/Neto — tienda de descuento de formato pequeño) — no validada con la cadena.",
                        null,
                        true,
                        true,
                        true,
                        null
                    },
                    {
                        28,
                        "Urbano,Comercial",
                        "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica",
                        true,
                        500,
                        "waldo's",
                        "Waldo's",
                        null,
                        "waldos",
                        600.0,
                        null,
                        null,
                        null,
                        10.0,
                        300.0,
                        null,
                        null,
                        "Estimación propia (tienda de variedades/descuento, formato algo mayor que una tienda de conveniencia por su mezcla de mercancía) — no validada con la cadena.",
                        null,
                        true,
                        true,
                        true,
                        null
                    }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 26);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 27);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 28);
        }
    }
}
