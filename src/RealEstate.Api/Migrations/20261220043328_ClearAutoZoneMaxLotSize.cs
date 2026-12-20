using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class ClearAutoZoneMaxLotSize : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // AutoZone (id 43) — AdjustAutoZoneLotSizeAndFrontage (2026-12-20) raised
            // min_lot_size_sqm to 2000 but left max_lot_size_sqm at its old value (900),
            // which predates that change and is now below the new minimum. Confirmed with the
            // user (2026-12-20) that AutoZone has no recommended maximum lot size, so this
            // clears it to null instead of guessing a figure.
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 43,
                column: "max_lot_size_sqm",
                value: null);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 43,
                column: "max_lot_size_sqm",
                value: 900.0);
        }
    }
}
