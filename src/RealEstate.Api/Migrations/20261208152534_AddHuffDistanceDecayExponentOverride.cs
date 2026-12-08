using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddHuffDistanceDecayExponentOverride : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "huff_distance_decay_exponent_override",
                table: "business_type_criteria",
                type: "double precision",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 1,
                column: "huff_distance_decay_exponent_override",
                value: 1.5);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 2,
                column: "huff_distance_decay_exponent_override",
                value: 2.2999999999999998);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 3,
                column: "huff_distance_decay_exponent_override",
                value: 2.5);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 4,
                column: "huff_distance_decay_exponent_override",
                value: 1.2);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 5,
                column: "huff_distance_decay_exponent_override",
                value: 1.6000000000000001);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 6,
                column: "huff_distance_decay_exponent_override",
                value: 1.3);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 7,
                column: "huff_distance_decay_exponent_override",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 8,
                column: "huff_distance_decay_exponent_override",
                value: 0.90000000000000002);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 9,
                column: "huff_distance_decay_exponent_override",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 10,
                column: "huff_distance_decay_exponent_override",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 11,
                column: "huff_distance_decay_exponent_override",
                value: 1.0);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 12,
                column: "huff_distance_decay_exponent_override",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 13,
                column: "huff_distance_decay_exponent_override",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 14,
                column: "huff_distance_decay_exponent_override",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 15,
                column: "huff_distance_decay_exponent_override",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 16,
                column: "huff_distance_decay_exponent_override",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 17,
                column: "huff_distance_decay_exponent_override",
                value: 2.2000000000000002);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 18,
                column: "huff_distance_decay_exponent_override",
                value: 0.90000000000000002);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 19,
                column: "huff_distance_decay_exponent_override",
                value: 1.3999999999999999);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 20,
                column: "huff_distance_decay_exponent_override",
                value: 1.0);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 21,
                column: "huff_distance_decay_exponent_override",
                value: 2.5);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 22,
                column: "huff_distance_decay_exponent_override",
                value: 1.3999999999999999);

            // Ids 23-28 (pizzería, tiendas_3b, CEDIS, Neto, Bara, Waldo's) weren't seeded by the
            // HasData block the scaffolder diffed above — each came from its own later migration
            // (AddPizzeriaBusinessTypeCriteria, AddTiendas3BAndCedisBusinessTypeCriteria,
            // AddNetoBaraWaldosBusinessTypeCriteria), same situation as id 23 in
            // AddMaxLotSizeToBusinessTypeCriteria — added by hand so a fresh database gets the same
            // values this migration also applies directly to dev/prod. Same convenience-goods
            // reasoning as Oxxo/farmacia (id 3) for the small discount-format chains; CEDIS is a
            // distribution center, not consumer retail, so it's left null like the other
            // not-applicable giros above.
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 23,
                column: "huff_distance_decay_exponent_override",
                value: 2.1);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 24,
                column: "huff_distance_decay_exponent_override",
                value: 2.3);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 25,
                column: "huff_distance_decay_exponent_override",
                value: null);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 26,
                column: "huff_distance_decay_exponent_override",
                value: 2.3);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 27,
                column: "huff_distance_decay_exponent_override",
                value: 2.3);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 28,
                column: "huff_distance_decay_exponent_override",
                value: 2.1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "huff_distance_decay_exponent_override",
                table: "business_type_criteria");
        }
    }
}
