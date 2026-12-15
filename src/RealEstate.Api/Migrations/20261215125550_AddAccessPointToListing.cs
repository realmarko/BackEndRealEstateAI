using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAccessPointToListing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "access_point_latitude",
                table: "listings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "access_point_longitude",
                table: "listings",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "access_point_latitude",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "access_point_longitude",
                table: "listings");
        }
    }
}
