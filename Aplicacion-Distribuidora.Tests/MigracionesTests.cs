using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Las migraciones de verdad (las que se aplican al iniciar sesión), en una base temporal aparte
    // (DBDistribuidora_Migraciones). Las demás pruebas crean la base de una vez, sin pasar por ellas.
    [Collection("BaseDeDatos")]
    public class MigracionesTests
    {
        private static readonly string Conexion = AppDbContext.Conexion("DBDistribuidora_Migraciones");

        private static AppDbContext Contexto() => new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql(Conexion, ServerVersion.AutoDetect(Conexion))
            .Options);

        // Una venta que quedó con costo 0 se completa con el costo que ahora tiene el producto;
        // las que ya tenían costo, y las de productos todavía sin costo, no cambian
        [Fact]
        public void CompletarCostoDeVentasSinCosto_CompletaSoloLasQueNoTenianCosto()
        {
            using var db = Contexto();
            db.Database.EnsureDeleted();
            try
            {
                var migrador = db.GetService<IMigrator>();
                migrador.Migrate("20261118052107_DireccionEntregaYBebidasAlcoholicas");

                var vendedor = new Vendedor { Nombre = "V", Apellido = "P", DNI = "1", Usuario = "v", Contrasena = "x", Rol = "Administrador" };
                var cliente = new Cliente { Nombre = "Ana", Apellido = "P", DNI = "2", Direccion = "Calle 1", Telefono = "123", FormaDePago = "Contado" };
                var conCosto = new Producto { Codigo = "P1", Nombre = "Agua", Marca = "M", Categoria = "Agua", Precio = 100, Costo = 60, Stock = 10 };
                var sinCosto = new Producto { Codigo = "P2", Nombre = "Soda", Marca = "M", Categoria = "Otro", Precio = 50, Costo = 0, Stock = 10 };
                db.AddRange(vendedor, cliente, conCosto, sinCosto);
                db.SaveChanges();

                var pedido = new Pedido
                {
                    Fecha = DateTime.Now, FechaEntrega = DateTime.Today, ClienteId = cliente.Id, VendedorId = vendedor.Id,
                    FormaDePago = "Contado", TipoEntrega = "Retiro", Estado = "Registrado", Total = 400,
                    Detalles = new List<DetallePedido>
                    {
                        new DetallePedido { ProductoId = conCosto.Id, Cantidad = 2, PrecioUnitario = 100, CostoUnitario = 0 },   // vendido sin costo
                        new DetallePedido { ProductoId = conCosto.Id, Cantidad = 1, PrecioUnitario = 100, CostoUnitario = 45 },  // ya tenía costo
                        new DetallePedido { ProductoId = sinCosto.Id, Cantidad = 3, PrecioUnitario = 50, CostoUnitario = 0 }     // sigue sin costo
                    }
                };
                db.Pedidos.Add(pedido);
                db.SaveChanges();

                migrador.Migrate();   // hasta la última

                db.ChangeTracker.Clear();
                var costos = db.DetallesPedido.OrderBy(d => d.Id).Select(d => d.CostoUnitario).ToList();
                Assert.Equal(new[] { 60m, 45m, 0m }, costos);
                Assert.Empty(db.Database.GetPendingMigrations());
            }
            finally
            {
                db.Database.EnsureDeleted();
            }
        }
    }
}
