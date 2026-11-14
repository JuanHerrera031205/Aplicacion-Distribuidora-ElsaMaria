using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aplicacion_Distribuidora.Migrations
{
    /// <inheritdoc />
    public partial class PagoComprasProveedor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "GastoId",
                table: "Compras",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Compras_GastoId",
                table: "Compras",
                column: "GastoId");

            migrationBuilder.AddForeignKey(
                name: "FK_Compras_Gastos_GastoId",
                table: "Compras",
                column: "GastoId",
                principalTable: "Gastos",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Compras_Gastos_GastoId",
                table: "Compras");

            migrationBuilder.DropIndex(
                name: "IX_Compras_GastoId",
                table: "Compras");

            migrationBuilder.DropColumn(
                name: "GastoId",
                table: "Compras");
        }
    }
}
