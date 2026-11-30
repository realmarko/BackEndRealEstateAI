using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddTiendas3BAndCedisBusinessTypeCriteria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Two distinct formats under the same retail banner (Femsa), not one row with two
            // profiles: the storefront format (id 24) is a neighborhood grocery/discount store a
            // visitor evaluates a commercial lot against, while the CEDIS (id 25) is the chain's
            // own regional distribution center — a completely different site-selection problem
            // (industrial land, truck docks, headcount) that happens to share the brand name.
            //
            // Both seeded from a criteria brief supplied directly for this catalog addition, not
            // independently sourced the way the original catalog's municipal-code/press-clipping
            // citations were — see each row's own Notes for exactly which numbers came from that
            // brief verbatim vs. which had to be inferred to fill a non-nullable column the brief
            // didn't address.
            migrationBuilder.InsertData(
                table: "business_type_criteria",
                columns: new[] { "id", "acceptable_land_use_categories", "benefits_from_nearby_residential_growth", "competitor_exclusion_radius_meters", "denue_search_term", "display_name", "google_places_type", "key", "max_lot_size_sqm", "min_building_height_meters", "min_cus_ratio", "min_frontage_meters", "min_lot_size_sqm", "min_parking_spaces", "min_population_in_radius", "notes", "population_radius_km", "prefers_corner_lot", "prefers_high_traffic", "prefers_primary_road_access", "requires_regular_shape" },
                values: new object[,]
                {
                    {
                        24,
                        "Urbano,Comercial",
                        true,
                        500,
                        "tienda 3b",
                        "Tienda 3B",
                        "grocery_or_supermarket",
                        "tiendas_3b",
                        null,
                        3.5,
                        null,
                        10.0,
                        450.0,
                        null,
                        4000,
                        "Superficie/frente/altura/forma del brief del cliente. \"Estacionamiento adicional a los m²\" pide ÁREA, no cajones — sin campo para eso hoy, se deja min_parking_spaces en null. prefers_primary_road_access = false: el brief describe calle comercial de colonia, no avenida principal. Radio/mínimo de población y radio de competencia son estimación propia, no del brief.",
                        1.0,
                        null,
                        true,
                        false,
                        true
                    },
                    {
                        25,
                        "Industrial,Comercial",
                        false,
                        null,
                        "centro de distribución",
                        "CEDIS Tiendas 3B",
                        null,
                        "cedis_tiendas_3b",
                        null,
                        9.0,
                        null,
                        60.0,
                        15000.0,
                        50,
                        50000,
                        "Superficie/altura/estacionamiento/forma del brief. Brief pide zona Industrial pero uso de suelo Comercial — se aceptan ambas. min_frontage_meters (60 m) es inferencia propia para el patio de los 21 andenes de carga que pide el brief — ese conteo no se modela (no existe ese campo en Listing), queda sin evaluar. prefers_high_traffic=false: CEDIS quiere vialidades libres para reparto. Radio/mínimo de población es estimación propia para \"alta densidad poblacional\".",
                        5.0,
                        null,
                        false,
                        true,
                        true
                    }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 24);

            migrationBuilder.DeleteData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 25);
        }
    }
}
