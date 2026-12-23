using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddGooglePlacesFlagAndSaturationThresholds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "saturation_good_max",
                table: "business_type_criteria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "saturation_moderate_max",
                table: "business_type_criteria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "uses_google_places",
                table: "business_type_criteria",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 1,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { 1, 3, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 2,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { 2, 5, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 3,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { 1, 3, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 4,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { 2, 4, false });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 5,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 6,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 7,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 8,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 9,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 10,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 11,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 12,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 13,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 14,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 15,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 16,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 17,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 18,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 19,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 20,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 21,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 22,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 29,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 30,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 31,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 32,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 33,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 34,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 35,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 36,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 37,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 38,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 39,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 40,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 41,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 42,
                columns: new[] { "saturation_good_max", "saturation_moderate_max", "uses_google_places" },
                values: new object[] { null, null, true });
            // tiendas_3b (id 24) is not part of HasData, so the model diff can't see it. Rows with
            // no HasData get uses_google_places from the column default above.
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 24,
                columns: new[] { "saturation_good_max", "saturation_moderate_max" },
                values: new object[] { 0, 1 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "saturation_good_max",
                table: "business_type_criteria");

            migrationBuilder.DropColumn(
                name: "saturation_moderate_max",
                table: "business_type_criteria");

            migrationBuilder.DropColumn(
                name: "uses_google_places",
                table: "business_type_criteria");
        }
    }
}
