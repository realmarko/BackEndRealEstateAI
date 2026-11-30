using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddHeightParkingShapeToBusinessTypeCriteria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "min_building_height_meters",
                table: "business_type_criteria",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "min_parking_spaces",
                table: "business_type_criteria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "requires_regular_shape",
                table: "business_type_criteria",
                type: "boolean",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 1,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 2,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 3,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 4,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 5,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 6,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 7,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 8,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 9,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 10,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 11,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 12,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 13,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 14,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 15,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 16,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 17,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 18,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 19,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 20,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 21,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 22,
                columns: new[] { "min_building_height_meters", "min_parking_spaces", "requires_regular_shape" },
                values: new object[] { null, null, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "min_building_height_meters",
                table: "business_type_criteria");

            migrationBuilder.DropColumn(
                name: "min_parking_spaces",
                table: "business_type_criteria");

            migrationBuilder.DropColumn(
                name: "requires_regular_shape",
                table: "business_type_criteria");
        }
    }
}
