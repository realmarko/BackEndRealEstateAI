using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddOportunidadScore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "oportunidad_scores",
                columns: table => new
                {
                    cvegeo = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    giro_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    hab_por_tienda = table.Column<double>(type: "double precision", nullable: true),
                    demanda_percentil = table.Column<double>(type: "double precision", nullable: true),
                    poblacion_vecindad = table.Column<int>(type: "integer", nullable: true),
                    neighbor_count = table.Column<int>(type: "integer", nullable: false),
                    oferta_vecindad = table.Column<int>(type: "integer", nullable: true),
                    vialidad_score = table.Column<double>(type: "double precision", nullable: true),
                    vialidad_explanation = table.Column<string>(type: "text", nullable: true),
                    computed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_oportunidad_scores", x => new { x.cvegeo, x.giro_key });
                });

            migrationBuilder.CreateIndex(
                name: "ix_oportunidad_scores_giro_key",
                table: "oportunidad_scores",
                column: "giro_key");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "oportunidad_scores");
        }
    }
}
