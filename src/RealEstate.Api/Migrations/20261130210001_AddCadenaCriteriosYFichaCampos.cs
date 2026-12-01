using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCadenaCriteriosYFichaCampos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "es_esquina",
                table: "leads",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "fondo_m",
                table: "leads",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "frente_m",
                table: "leads",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "libre_gravamen",
                table: "leads",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "num_vialidades_principales",
                table: "leads",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "regimen",
                table: "leads",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "uso_suelo_compatible",
                table: "leads",
                type: "boolean",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cadenas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    slug = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    categoria = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    modelo_adquisicion = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    notas_internas = table.Column<string>(type: "text", nullable: true),
                    creado_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cadenas", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cadena_perfiles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cadena_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    vigente = table.Column<bool>(type: "boolean", nullable: false),
                    verificado_en = table.Column<DateOnly>(type: "date", nullable: false),
                    fuente_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    fuente_tipo = table.Column<int>(type: "integer", nullable: false),
                    comentarios = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cadena_perfiles", x => x.id);
                    table.ForeignKey(
                        name: "fk_cadena_perfiles_cadenas_cadena_id",
                        column: x => x.cadena_id,
                        principalTable: "cadenas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cadena_criterios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    perfil_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    operador = table.Column<int>(type: "integer", nullable: false),
                    valor_min = table.Column<decimal>(type: "numeric", nullable: true),
                    valor_max = table.Column<decimal>(type: "numeric", nullable: true),
                    valor_texto = table.Column<string>(type: "text", nullable: true),
                    excluyente = table.Column<bool>(type: "boolean", nullable: false),
                    peso = table.Column<decimal>(type: "numeric", nullable: false),
                    etiqueta_usuario = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    explicacion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cadena_criterios", x => x.id);
                    table.ForeignKey(
                        name: "fk_cadena_criterios_cadena_perfiles_perfil_id",
                        column: x => x.perfil_id,
                        principalTable: "cadena_perfiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "cadenas",
                columns: new[] { "id", "activa", "categoria", "creado_en", "modelo_adquisicion", "nombre", "notas_internas", "slug" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0001-000000000001"), true, "conveniencia", new DateTime(2026, 11, 30, 0, 0, 0, 0, DateTimeKind.Utc), "renta", "Oxxo", null, "oxxo" },
                    { new Guid("00000000-0000-0000-0001-000000000002"), true, "abarrotes", new DateTime(2026, 11, 30, 0, 0, 0, 0, DateTimeKind.Utc), "mixto", "Tiendas 3B", null, "3b-tienda" },
                    { new Guid("00000000-0000-0000-0001-000000000003"), true, "abarrotes", new DateTime(2026, 11, 30, 0, 0, 0, 0, DateTimeKind.Utc), "mixto", "Tiendas Neto", null, "neto" }
                });

            migrationBuilder.InsertData(
                table: "cadena_perfiles",
                columns: new[] { "id", "cadena_id", "comentarios", "fuente_tipo", "fuente_url", "verificado_en", "version", "vigente" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0002-000000000001"), new Guid("00000000-0000-0000-0001-000000000001"), "Referencia pública (estudio-mercado-y-plan-de-accion-terrenos-cadenas.md); sin contacto directo con expansión Oxxo todavía.", 2, null, new DateOnly(2026, 11, 27), 1, true },
                    { new Guid("00000000-0000-0000-0002-000000000002"), new Guid("00000000-0000-0000-0001-000000000002"), "Página oficial de 3B (captura 2026-11-27); la superficie de terreno (vs. local/bodega ya construidos) está pendiente de confirmar con expansión — ver el criterio superficie_m2.", 0, null, new DateOnly(2026, 11, 27), 1, true },
                    { new Guid("00000000-0000-0000-0002-000000000003"), new Guid("00000000-0000-0000-0001-000000000003"), "Referencia pública (estudio-mercado-y-plan-de-accion-terrenos-cadenas.md); sin contacto directo con expansión Neto todavía.", 2, null, new DateOnly(2026, 11, 27), 1, true }
                });

            migrationBuilder.InsertData(
                table: "cadena_criterios",
                columns: new[] { "id", "codigo", "etiqueta_usuario", "excluyente", "explicacion", "operador", "perfil_id", "peso", "valor_max", "valor_min", "valor_texto" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0003-000000000001"), "superficie_m2", "Superficie mínima 300 m²", true, null, 0, new Guid("00000000-0000-0000-0002-000000000001"), 1m, null, 300m, null },
                    { new Guid("00000000-0000-0000-0003-000000000002"), "frente_m", "Frente mínimo 15 m", true, null, 0, new Guid("00000000-0000-0000-0002-000000000001"), 1m, null, 15m, null },
                    { new Guid("00000000-0000-0000-0003-000000000003"), "fondo_m", "Fondo deseable 18 m", false, null, 0, new Guid("00000000-0000-0000-0002-000000000001"), 2m, null, 18m, null },
                    { new Guid("00000000-0000-0000-0003-000000000004"), "es_esquina", "Debe ser esquina", true, null, 6, new Guid("00000000-0000-0000-0002-000000000001"), 1m, null, null, null },
                    { new Guid("00000000-0000-0000-0003-000000000005"), "vialidades_principales", "2 o más vialidades principales (deseable)", false, null, 0, new Guid("00000000-0000-0000-0002-000000000001"), 2m, null, 2m, null },
                    { new Guid("00000000-0000-0000-0003-000000000006"), "regimen_propiedad", "Régimen privado", true, null, 5, new Guid("00000000-0000-0000-0002-000000000001"), 1m, null, null, "Privado" },
                    { new Guid("00000000-0000-0000-0003-000000000007"), "libre_gravamen", "Libre de gravamen", true, null, 6, new Guid("00000000-0000-0000-0002-000000000001"), 1m, null, null, null },
                    { new Guid("00000000-0000-0000-0003-000000000008"), "uso_suelo_compatible", "Uso de suelo compatible", true, null, 6, new Guid("00000000-0000-0000-0002-000000000001"), 1m, null, null, null },
                    { new Guid("00000000-0000-0000-0003-000000000009"), "superficie_m2", "Superficie mínima 450 m²", true, "Mínimo publicado para local/bodega; para un terreno baldío el mínimo real puede ser distinto — confirmar con expansión 3B.", 0, new Guid("00000000-0000-0000-0002-000000000002"), 1m, null, 450m, null },
                    { new Guid("00000000-0000-0000-0003-000000000010"), "frente_m", "Frente mayor a 10 m", true, null, 1, new Guid("00000000-0000-0000-0002-000000000002"), 1m, null, 10m, null },
                    { new Guid("00000000-0000-0000-0003-000000000011"), "regimen_propiedad", "Régimen privado", true, null, 5, new Guid("00000000-0000-0000-0002-000000000002"), 1m, null, null, "Privado" },
                    { new Guid("00000000-0000-0000-0003-000000000012"), "libre_gravamen", "Libre de gravamen", true, null, 6, new Guid("00000000-0000-0000-0002-000000000002"), 1m, null, null, null },
                    { new Guid("00000000-0000-0000-0003-000000000013"), "uso_suelo_compatible", "Uso de suelo compatible", true, null, 6, new Guid("00000000-0000-0000-0002-000000000002"), 1m, null, null, null },
                    { new Guid("00000000-0000-0000-0003-000000000014"), "superficie_m2", "Superficie entre 220 y 350 m²", true, null, 3, new Guid("00000000-0000-0000-0002-000000000003"), 1m, 350m, 220m, null },
                    { new Guid("00000000-0000-0000-0003-000000000015"), "frente_m", "Frente mínimo 10 m", true, null, 0, new Guid("00000000-0000-0000-0002-000000000003"), 1m, null, 10m, null },
                    { new Guid("00000000-0000-0000-0003-000000000016"), "regimen_propiedad", "Régimen privado", true, null, 5, new Guid("00000000-0000-0000-0002-000000000003"), 1m, null, null, "Privado" },
                    { new Guid("00000000-0000-0000-0003-000000000017"), "libre_gravamen", "Libre de gravamen", true, null, 6, new Guid("00000000-0000-0000-0002-000000000003"), 1m, null, null, null },
                    { new Guid("00000000-0000-0000-0003-000000000018"), "uso_suelo_compatible", "Uso de suelo compatible", true, null, 6, new Guid("00000000-0000-0000-0002-000000000003"), 1m, null, null, null }
                });

            migrationBuilder.CreateIndex(
                name: "ix_cadena_criterios_perfil_id_codigo",
                table: "cadena_criterios",
                columns: new[] { "perfil_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cadena_perfiles_cadena_id_version",
                table: "cadena_perfiles",
                columns: new[] { "cadena_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cadenas_slug",
                table: "cadenas",
                column: "slug",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cadena_criterios");

            migrationBuilder.DropTable(
                name: "cadena_perfiles");

            migrationBuilder.DropTable(
                name: "cadenas");

            migrationBuilder.DropColumn(
                name: "es_esquina",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "fondo_m",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "frente_m",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "libre_gravamen",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "num_vialidades_principales",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "regimen",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "uso_suelo_compatible",
                table: "leads");
        }
    }
}
