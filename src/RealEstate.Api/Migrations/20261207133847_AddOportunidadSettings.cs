using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddOportunidadSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "oportunidad_settings",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    vialidad_weight = table.Column<double>(type: "double precision", nullable: false),
                    huff_distance_decay_exponent = table.Column<double>(type: "double precision", nullable: false),
                    huff_min_distance_meters = table.Column<double>(type: "double precision", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_oportunidad_settings", x => x.id);
                });

            migrationBuilder.InsertData(
                table: "oportunidad_settings",
                columns: new[] { "id", "huff_distance_decay_exponent", "huff_min_distance_meters", "updated_at", "vialidad_weight" },
                values: new object[] { 1, 2.0, 150.0, new DateTime(2026, 12, 7, 0, 0, 0, 0, DateTimeKind.Utc), 0.25 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "oportunidad_settings");
        }
    }
}
