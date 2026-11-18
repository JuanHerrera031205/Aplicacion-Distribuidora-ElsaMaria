using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aplicacion_Distribuidora.Migrations
{
    /// <inheritdoc />
    public partial class CompletarCostoDeVentasSinCosto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Ventas que quedaron con costo 0 (el producto no tenía costo cuando se vendió) y cuyo producto
            // ya tiene costo cargado: se completan con ese costo, como hace ahora ServicioProductos.CompletarCostoDeVentas
            migrationBuilder.Sql(
                "UPDATE `DetallesPedido` d JOIN `Productos` p ON p.`Id` = d.`ProductoId` " +
                "SET d.`CostoUnitario` = p.`Costo` " +
                "WHERE d.`CostoUnitario` <= 0 AND p.`Costo` > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
