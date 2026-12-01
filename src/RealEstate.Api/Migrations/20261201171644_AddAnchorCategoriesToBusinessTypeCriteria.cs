using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RealEstate.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAnchorCategoriesToBusinessTypeCriteria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "anchor_category_keys",
                table: "business_type_criteria",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "min_anchors_nearby",
                table: "business_type_criteria",
                type: "integer",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 1,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 2,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 3,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 4,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 5,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 6,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 7,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 8,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 9,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 10,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 11,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 12,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 13,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 14,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 15,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 16,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 17,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 18,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 19,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 20,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 21,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 22,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });

            // Ids 23 (Pizzería) and 24 (Tienda 3B) were seeded directly via InsertData in
            // AddPizzeriaBusinessTypeCriteria/AddTiendas3BAndCedisBusinessTypeCriteria, not through
            // this entity's own HasData in ApplicationDbContext.cs — so `dotnet ef migrations add`
            // can't see or diff them; these two UpdateData calls are hand-written for the same
            // reason those two migrations' own seed rows were. Both are "depende de tráfico
            // peatonal, similar a tienda de conveniencia/cafetería" per their own seed Notes — same
            // anchor set as the rest of the convenience-store family. Id 25 (CEDIS Tiendas 3B) is a
            // logistics/warehouse giro, not retail foot traffic, so it's left out (stays null).
            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 23,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });

            migrationBuilder.UpdateData(
                table: "business_type_criteria",
                keyColumn: "id",
                keyValue: 24,
                columns: new[] { "anchor_category_keys", "min_anchors_nearby" },
                values: new object[] { "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "anchor_category_keys",
                table: "business_type_criteria");

            migrationBuilder.DropColumn(
                name: "min_anchors_nearby",
                table: "business_type_criteria");
        }
    }
}
