using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Late.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class LevelTimeLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "min_seg",
                table: "niveles",
                type: "decimal(6,2)",
                precision: 6,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "musica_seg",
                table: "niveles",
                type: "decimal(6,2)",
                precision: 6,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.UpdateData(
                table: "niveles",
                keyColumn: "id",
                keyValue: 1,
                columns: new[] { "min_seg", "musica_seg" },
                values: new object[] { 37.00m, 278.99m });

            migrationBuilder.UpdateData(
                table: "niveles",
                keyColumn: "id",
                keyValue: 2,
                columns: new[] { "min_seg", "musica_seg" },
                values: new object[] { 9.50m, 107.24m });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "min_seg",
                table: "niveles");

            migrationBuilder.DropColumn(
                name: "musica_seg",
                table: "niveles");
        }
    }
}
