using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class WidenQroBusRutaTransitRadius : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Both radii were a flat 8km guess when first entered (2026-11-24) — per
            // project_appreciation_signals_optimization_goal's own "best next move" note, that
            // undershot each city's real sprawl. Widened here using the AGEB centroid distance
            // distribution actually queried from /api/geomarketing/agebs for each municipio
            // (22014 Querétaro, 21114 Puebla) against the project's own point: 14km covers 382/430
            // (89%) of Querétaro capital's AGEBs (up from 254/430 at 8km) — matches QroBus's own
            // description naming routes reaching Huimilpan, well past the historic center. 12km
            // covers 485/497 (97.6%) of Puebla capital's AGEBs (up from 347/497 at 8km), past which
            // more radius buys almost nothing (489/497 at 14km). Still a single-point approximation
            // of a route network, same simplification the original entries already disclosed in
            // their own description text — not a claim about either system's literal route geometry.
            migrationBuilder.UpdateData(
                table: "infrastructure_projects",
                keyColumn: "id",
                keyValue: new Guid("09db8511-6421-4a47-a12e-1ac54d39f61b"),
                columns: new[] { "affected_radius_meters", "description" },
                values: new object[]
                {
                    14000.0,
                    "Expansión activa de rutas del sistema QroBus (AMEQ) en 2026: rutas L59 y C70 con recorridos extendidos y nuevas conexiones, llegada a Huimilpan, ampliación de la ruta C-51 con 5 paradas nuevas, 80 unidades nuevas en operación para agosto 2026. Coordenada en el centro de Santiago de Querétaro; radio ampliado a 14 km (desde 8 km) para cubrir la mancha urbana hacia el norte (Juriquilla, El Marqués), que el radio original dejaba fuera."
                });

            migrationBuilder.UpdateData(
                table: "infrastructure_projects",
                keyColumn: "id",
                keyValue: new Guid("824c529a-cf90-4bb1-bcb4-40a07dbe940d"),
                columns: new[] { "affected_radius_meters", "description" },
                values: new object[]
                {
                    12000.0,
                    "Red Urbana de Transporte Articulado (RUTA): sistema BRT de Puebla con 3 líneas troncales (desde 2013) más la Línea 4 (Periférico Ecológico, Finsa-Valsequillo). ~95 millones de pasajeros entre enero-noviembre 2025, ampliación a 500 mil tarjetas de acceso por alta demanda (feb. 2026). Coordenada en el Zócalo de Puebla; radio ampliado a 12 km (desde 8 km) para cubrir más de la mancha urbana periférica que el radio original dejaba fuera."
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "infrastructure_projects",
                keyColumn: "id",
                keyValue: new Guid("09db8511-6421-4a47-a12e-1ac54d39f61b"),
                columns: new[] { "affected_radius_meters", "description" },
                values: new object[]
                {
                    8000.0,
                    "Expansión activa de rutas del sistema QroBus (AMEQ) en 2026: rutas L59 y C70 con recorridos extendidos y nuevas conexiones, llegada a Huimilpan, ampliación de la ruta C-51 con 5 paradas nuevas, 80 unidades nuevas en operación para agosto 2026. Coordenada en el centro de Santiago de Querétaro; radio amplio para aproximar la red de rutas troncales."
                });

            migrationBuilder.UpdateData(
                table: "infrastructure_projects",
                keyColumn: "id",
                keyValue: new Guid("824c529a-cf90-4bb1-bcb4-40a07dbe940d"),
                columns: new[] { "affected_radius_meters", "description" },
                values: new object[]
                {
                    8000.0,
                    "Red Urbana de Transporte Articulado (RUTA): sistema BRT de Puebla con 3 líneas troncales (desde 2013) más la Línea 4 (Periférico Ecológico, Finsa-Valsequillo). ~95 millones de pasajeros entre enero-noviembre 2025, ampliación a 500 mil tarjetas de acceso por alta demanda (feb. 2026). Coordenada en el Zócalo de Puebla; radio amplio para aproximar la red troncal que cubre el área urbana central."
                });
        }
    }
}
