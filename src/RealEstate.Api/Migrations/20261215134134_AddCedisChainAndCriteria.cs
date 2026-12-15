using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCedisChainAndCriteria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "cadenas",
                columns: new[] { "id", "activa", "categoria", "creado_en", "modelo_adquisicion", "nombre", "notas_internas", "slug" },
                values: new object[] { new Guid("00000000-0000-0000-0001-000000000004"), true, "logistica", new DateTime(2026, 11, 30, 0, 0, 0, 0, DateTimeKind.Utc), "mixto", "3B CEDIS", null, "3b-cedis" });

            migrationBuilder.InsertData(
                table: "cadena_perfiles",
                columns: new[] { "id", "cadena_id", "comentarios", "fuente_tipo", "fuente_url", "verificado_en", "version", "vigente" },
                values: new object[] { new Guid("00000000-0000-0000-0002-000000000004"), new Guid("00000000-0000-0000-0001-000000000004"), "Requisitos aportados por el usuario en chat (2026-12-15), sin fuente pública citada ni contacto con expansión 3B todavía — ver CadenaCriterio.Explicacion de cada fila para lo que SÍ y NO se evalúa.", 3, null, new DateOnly(2026, 12, 15), 1, true });

            migrationBuilder.InsertData(
                table: "cadena_criterios",
                columns: new[] { "id", "codigo", "etiqueta_usuario", "excluyente", "explicacion", "operador", "perfil_id", "peso", "valor_max", "valor_min", "valor_texto" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0003-000000000020"), "superficie_m2", "Superficie mínima 15,000 m²", true, null, 0, new Guid("00000000-0000-0000-0002-000000000004"), 1m, null, 15000m, null },
                    { new Guid("00000000-0000-0000-0003-000000000021"), "vialidades_principales", "Acceso a vialidad principal o carretera (deseable)", false, null, 0, new Guid("00000000-0000-0000-0002-000000000004"), 2m, null, 1m, null },
                    { new Guid("00000000-0000-0000-0003-000000000022"), "regimen_propiedad", "Régimen privado", true, null, 5, new Guid("00000000-0000-0000-0002-000000000004"), 1m, null, null, "Privado" },
                    { new Guid("00000000-0000-0000-0003-000000000023"), "libre_gravamen", "Libre de gravamen", true, null, 6, new Guid("00000000-0000-0000-0002-000000000004"), 1m, null, null, null },
                    { new Guid("00000000-0000-0000-0003-000000000024"), "uso_suelo_compatible", "Uso de suelo compatible", true, null, 6, new Guid("00000000-0000-0000-0002-000000000004"), 1m, null, null, null },
                    { new Guid("00000000-0000-0000-0003-000000000025"), "calle_pavimentada", "Calle pavimentada", true, null, 6, new Guid("00000000-0000-0000-0002-000000000004"), 1m, null, null, null }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "cadena_criterios",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0003-000000000020"));

            migrationBuilder.DeleteData(
                table: "cadena_criterios",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0003-000000000021"));

            migrationBuilder.DeleteData(
                table: "cadena_criterios",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0003-000000000022"));

            migrationBuilder.DeleteData(
                table: "cadena_criterios",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0003-000000000023"));

            migrationBuilder.DeleteData(
                table: "cadena_criterios",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0003-000000000024"));

            migrationBuilder.DeleteData(
                table: "cadena_criterios",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0003-000000000025"));

            migrationBuilder.DeleteData(
                table: "cadena_perfiles",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0002-000000000004"));

            migrationBuilder.DeleteData(
                table: "cadenas",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0001-000000000004"));
        }
    }
}
