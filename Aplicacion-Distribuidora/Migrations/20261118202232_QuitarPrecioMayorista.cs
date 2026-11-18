using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aplicacion_Distribuidora.Migrations
{
    /// <inheritdoc />
    public partial class QuitarPrecioMayorista : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CantidadMayorista",
                table: "Productos");

            migrationBuilder.DropColumn(
                name: "PrecioMayorista",
                table: "Productos");

            migrationBuilder.DropColumn(
                name: "ListaPrecios",
                table: "Clientes");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CantidadMayorista",
                table: "Productos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PrecioMayorista",
                table: "Productos",
                type: "decimal(65,30)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ListaPrecios",
                table: "Clientes",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Minorista")
                .Annotation("MySql:CharSet", "utf8mb4");
        }
    }
}
