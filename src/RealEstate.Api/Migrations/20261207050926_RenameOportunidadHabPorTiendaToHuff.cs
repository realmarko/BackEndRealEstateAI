using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class RenameOportunidadHabPorTiendaToHuff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "hab_por_tienda",
                table: "oportunidad_scores",
                newName: "huff_captured_demand");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "huff_captured_demand",
                table: "oportunidad_scores",
                newName: "hab_por_tienda");
        }
    }
}
