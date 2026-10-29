using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aplicacion_Distribuidora.Migrations
{
    /// <inheritdoc />
    public partial class CuentasActivas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Activo",
                table: "Vendedores",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: true);   // las cuentas que ya existen quedan activas (si no, nadie podría entrar)
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Activo",
                table: "Vendedores");
        }
    }
}
