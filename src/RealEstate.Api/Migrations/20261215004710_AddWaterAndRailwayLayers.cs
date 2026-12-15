using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddWaterAndRailwayLayers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "railway_segments",
                columns: table => new
                {
                    osm_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "text", nullable: true),
                    fclass = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    path = table.Column<Geometry>(type: "geometry", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_railway_segments", x => x.osm_id);
                });

            migrationBuilder.CreateTable(
                name: "water_bodies",
                columns: table => new
                {
                    osm_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "text", nullable: true),
                    fclass = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    boundary = table.Column<Geometry>(type: "geometry", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_water_bodies", x => x.osm_id);
                });

            migrationBuilder.CreateTable(
                name: "water_features",
                columns: table => new
                {
                    osm_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "text", nullable: true),
                    fclass = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    path = table.Column<Geometry>(type: "geometry", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_water_features", x => x.osm_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_railway_segments_path",
                table: "railway_segments",
                column: "path")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "ix_water_bodies_boundary",
                table: "water_bodies",
                column: "boundary")
                .Annotation("Npgsql:IndexMethod", "GIST");

            migrationBuilder.CreateIndex(
                name: "ix_water_features_path",
                table: "water_features",
                column: "path")
                .Annotation("Npgsql:IndexMethod", "GIST");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "railway_segments");

            migrationBuilder.DropTable(
                name: "water_bodies");

            migrationBuilder.DropTable(
                name: "water_features");
        }
    }
}
