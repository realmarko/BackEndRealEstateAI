using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCallePavimentadaToLeadAndTresBCriterio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "calle_pavimentada",
                table: "leads",
                type: "boolean",
                nullable: true);

            migrationBuilder.InsertData(
                table: "cadena_criterios",
                columns: new[] { "id", "codigo", "etiqueta_usuario", "excluyente", "explicacion", "operador", "perfil_id", "peso", "valor_max", "valor_min", "valor_texto" },
                values: new object[] { new Guid("00000000-0000-0000-0003-000000000019"), "calle_pavimentada", "Calle pavimentada", true, null, 6, new Guid("00000000-0000-0000-0002-000000000002"), 1m, null, null, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "cadena_criterios",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0003-000000000019"));

            migrationBuilder.DropColumn(
                name: "calle_pavimentada",
                table: "leads");
        }
    }
}
