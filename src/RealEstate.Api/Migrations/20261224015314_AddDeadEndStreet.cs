using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddDeadEndStreet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_dead_end_street",
                table: "listings",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "requires_through_traffic",
                table: "business_type_criteria",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Seeds by key, not by id: the giros that live off people passing by. Editable
            // afterwards in /admin/giros.
            migrationBuilder.Sql(@"
                UPDATE business_type_criteria SET requires_through_traffic = TRUE
                WHERE requires_paved_street_access OR prefers_high_traffic OR key LIKE 'pharmacy%' OR key = 'restaurant';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_dead_end_street",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "requires_through_traffic",
                table: "business_type_criteria");
        }
    }
}
