using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aplicacion_Distribuidora.Migrations
{
    /// <inheritdoc />
    public partial class StockMinimo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "StockMinimo",
                table: "Productos",
                type: "int",
                nullable: false,
                defaultValue: 5);   // los productos que ya existen avisan cuando queden 5 o menos (Producto.StockMinimoPorDefecto)
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StockMinimo",
                table: "Productos");
        }
    }
}
