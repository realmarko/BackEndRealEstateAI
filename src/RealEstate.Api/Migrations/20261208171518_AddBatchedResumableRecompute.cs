using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddBatchedResumableRecompute : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "recompute_run_id",
                table: "oportunidad_scores",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "oportunidad_recompute_runs",
                columns: table => new
                {
                    giro_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    total_agebs = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_oportunidad_recompute_runs", x => x.giro_key);
                });

            migrationBuilder.CreateIndex(
                name: "ix_oportunidad_scores_giro_key_recompute_run_id",
                table: "oportunidad_scores",
                columns: new[] { "giro_key", "recompute_run_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "oportunidad_recompute_runs");

            migrationBuilder.DropIndex(
                name: "ix_oportunidad_scores_giro_key_recompute_run_id",
                table: "oportunidad_scores");

            migrationBuilder.DropColumn(
                name: "recompute_run_id",
                table: "oportunidad_scores");
        }
    }
}
