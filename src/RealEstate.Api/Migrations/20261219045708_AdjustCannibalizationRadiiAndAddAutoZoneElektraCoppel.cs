using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AdjustCannibalizationRadiiAndAddAutoZoneElektraCoppel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 3,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 500, "Estimación. Prioriza tráfico vehicular/peatonal y visibilidad por encima de densidad poblacional. Radio de competencia (500 m, antes 300 m) indicado directamente por el usuario (2026-12-18)." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 7,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 2500, "Estimación; en la práctica prioriza nivel socioeconómico medio-alto más que población total (nivel socioeconómico aún no se pondera en el score). Radio de competencia (2.5 km) indicado directamente por el usuario (2026-12-18)." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 35,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 1000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places. Radio de competencia (1 km, antes 1.5 km) indicado directamente por el usuario (2026-12-18)." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 36,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 1000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places. Radio de competencia (1 km, antes 1.5 km) indicado directamente por el usuario (2026-12-18)." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 37,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 1000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places. Radio de competencia (1 km, antes 1.5 km) indicado directamente por el usuario (2026-12-18)." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 38,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 1000, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places. Radio de competencia (1 km, antes 1.5 km) indicado directamente por el usuario (2026-12-18)." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 42,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 1000, "Estimación propia (formato de proximidad, no el hipermercado de 'Bodega Aurrera' id 36) — no validada con la cadena. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de este formato (y no de la Bodega Aurrera grande) en DENUE/Google Places. Radio de competencia (1 km, antes 700 m) indicado directamente por el usuario (2026-12-18)." });

            // tiendas_3b (id 24) has no HasData counterpart in ApplicationDbContext.cs — seeded
            // purely via AddTiendas3BAndCedisBusinessTypeCriteria's own InsertData, so the model
            // diff above can't see it. Updated by hand here for the same reason.
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 24,
                column: "competitor_exclusion_radius_meters",
                value: 1000);

            // Three new retail-chain giros, same "estimación propia, no validada con la cadena"
            // family as Neto/Bara/Waldo's (AddNetoBaraWaldosBusinessTypeCriteria) — no brief exists
            // for these, so site-selection numbers are this app's own reasonable estimate for the
            // format; only the competitor-exclusion radii (2.5 km for all three) came directly from
            // the user.
            migrationBuilder.InsertData(
                table: "business_type_criteria",
                columns: new[] { "id", "acceptable_land_use_categories", "anchor_category_keys", "benefits_from_nearby_residential_growth", "competitor_exclusion_radius_meters", "denue_search_term", "display_name", "google_places_type", "key", "max_lot_size_sqm", "min_frontage_meters", "min_lot_size_sqm", "own_brand_names", "prefers_corner_lot", "prefers_high_traffic", "prefers_primary_road_access", "notes" },
                values: new object[,]
                {
                    {
                        43,
                        "Urbano,Comercial",
                        "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica",
                        true,
                        2500,
                        "autozone",
                        "AutoZone",
                        null,
                        "autozone",
                        900.0,
                        12.0,
                        300.0,
                        "AUTOZONE",
                        true,
                        true,
                        true,
                        "Estimación propia (formato de tienda especializada en autopartes) — no validada con la cadena. Radio de competencia (2.5 km) indicado directamente por el usuario (2026-12-18)."
                    },
                    {
                        44,
                        "Urbano,Comercial",
                        "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica",
                        true,
                        2500,
                        "elektra",
                        "Elektra",
                        null,
                        "elektra",
                        700.0,
                        10.0,
                        200.0,
                        "ELEKTRA",
                        true,
                        true,
                        true,
                        "Estimación propia (tienda departamental con crédito — electrónica/línea blanca/muebles) — no validada con la cadena. Radio de competencia (2.5 km) indicado directamente por el usuario (2026-12-18)."
                    },
                    {
                        45,
                        "Urbano,Comercial",
                        "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica",
                        true,
                        2500,
                        "coppel",
                        "Coppel",
                        null,
                        "coppel",
                        800.0,
                        12.0,
                        220.0,
                        "COPPEL",
                        true,
                        true,
                        true,
                        "Estimación propia (mismo formato que Elektra — tienda departamental con crédito) — no validada con la cadena. Radio de competencia (2.5 km) indicado directamente por el usuario (2026-12-18)."
                    }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 3,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 300, "Estimación. Prioriza tráfico vehicular/peatonal y visibilidad por encima de densidad poblacional." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 7,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { null, "Estimación; en la práctica prioriza nivel socioeconómico medio-alto más que población total (nivel socioeconómico aún no se pondera en el score)." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 35,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 1500, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 36,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 1500, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 37,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 1500, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 38,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 1500, "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places." });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 42,
                columns: new[] { "competitor_exclusion_radius_meters", "notes" },
                values: new object[] { 700, "Estimación propia (formato de proximidad, no el hipermercado de 'Bodega Aurrera' id 36) — no validada con la cadena. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de este formato (y no de la Bodega Aurrera grande) en DENUE/Google Places." });

            migrationBuilder.DeleteData(table: "business_type_criteria", keyColumn: "id", keyValue: 43);
            migrationBuilder.DeleteData(table: "business_type_criteria", keyColumn: "id", keyValue: 44);
            migrationBuilder.DeleteData(table: "business_type_criteria", keyColumn: "id", keyValue: 45);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 24,
                column: "competitor_exclusion_radius_meters",
                value: 500);
        }
    }
}
