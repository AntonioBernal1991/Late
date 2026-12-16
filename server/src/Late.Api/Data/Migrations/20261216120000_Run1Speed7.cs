using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Late.Api.Data.Migrations
{
    /// <summary>Run1 pasa de 22 u/s a 7 u/s: su tiempo mínimo sube de 9,5 s a 31 s (228,4 u / 7 u/s = 32,6 s, con margen).</summary>
    public partial class Run1Speed7 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "niveles",
                keyColumn: "id",
                keyValue: 2,
                column: "min_seg",
                value: 31.00m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "niveles",
                keyColumn: "id",
                keyValue: 2,
                column: "min_seg",
                value: 9.50m);
        }
    }
}
