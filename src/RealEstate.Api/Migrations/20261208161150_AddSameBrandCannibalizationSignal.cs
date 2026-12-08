using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddSameBrandCannibalizationSignal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "same_brand_nearby",
                table: "oportunidad_scores",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "own_brand_names",
                table: "business_type_criteria",
                type: "text",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 1,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 2,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 3,
                column: "own_brand_names",
                value: "OXXO");

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 4,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 5,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 6,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 7,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 8,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 9,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 10,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 11,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 12,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 13,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 14,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 15,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 16,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 17,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 18,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 19,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 20,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 21,
                column: "own_brand_names",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 22,
                column: "own_brand_names",
                value: null);

            // Ids 24, 26-28 (tiendas_3b, Neto, Bara, Waldo's) weren't seeded by the HasData block
            // the scaffolder diffed above — same situation as id 23 in
            // AddMaxLotSizeToBusinessTypeCriteria — added by hand so a fresh database gets the same
            // values this migration also applies directly to dev/prod. Each giro IS its own chain by
            // definition, so these are the only other rows (besides Oxxo, id 3) where cannibalization
            // has one unambiguous brand to check against.
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 24,
                column: "own_brand_names",
                value: "3B");

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 26,
                column: "own_brand_names",
                value: "NETO");

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 27,
                column: "own_brand_names",
                value: "BARA");

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 28,
                column: "own_brand_names",
                value: "WALDO");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "same_brand_nearby",
                table: "oportunidad_scores");

            migrationBuilder.DropColumn(
                name: "own_brand_names",
                table: "business_type_criteria");
        }
    }
}
