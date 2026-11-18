using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Precio de venta (la empresa vende solo a precio minorista) y costo de lo vendido
    [Collection("BaseDeDatos")]
    public class ListasDePreciosTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public ListasDePreciosTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private Producto ProductoConCosto(decimal precio, decimal costo = 0, int stock = 100)
        {
            var producto = _bd.CrearProducto("A1", precio, stock);
            using var db = _bd.NuevoContexto();
            var p = db.Productos.Find(producto.Id);
            p.Costo = costo;
            db.SaveChanges();
            return p;
        }

        [Fact]
        public void SeCobraSiempreElPrecioDeVenta_SinImportarLaCantidad()
        {
            var p = new Producto { Id = 1, Nombre = "Agua", Marca = "X", Precio = 100, Stock = 50 };
            var lineas = new List<DetallePedidoTemp>();

            ServicioPedidos.AgregarProducto(lineas, p, 4);
            Assert.Equal(100, lineas[0].PrecioUnitario);
            ServicioPedidos.AgregarProducto(lineas, p, 20);
            Assert.Equal(100, lineas[0].PrecioUnitario);
            Assert.Equal(2400, lineas[0].Subtotal);

            ServicioPedidos.CambiarCantidad(lineas, 1, 3, 50);
            Assert.Equal(100, lineas[0].PrecioUnitario);
            Assert.Equal(300, lineas[0].Subtotal);
        }

        [Fact]
        public void Registrar_GuardaElPrecioDeVentaYElCosto()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = ProductoConCosto(100, costo: 55);

            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, producto, 2);
            int id;
            using (var db = _bd.NuevoContexto())
                id = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", lineas).Id;

            using var verificar = _bd.NuevoContexto();
            var detalle = verificar.DetallesPedido.Single(d => d.PedidoId == id);
            Assert.Equal(100, detalle.PrecioUnitario);
            Assert.Equal(55, detalle.CostoUnitario);
            Assert.Equal(200, verificar.Pedidos.Find(id).Total);
        }

        [Fact]
        public void Registrar_SiCambioElPrecioMientrasSeArmaba_AvisaConElPrecioNuevo()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = ProductoConCosto(100);

            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, producto, 2);
            using (var db = _bd.NuevoContexto())
            {
                db.Productos.Find(producto.Id).Precio = 120;
                db.SaveChanges();
            }

            using var registrar = _bd.NuevoContexto();
            var error = Assert.Throws<InvalidOperationException>(() =>
                ServicioPedidos.Registrar(registrar, cliente.Id, vendedor.Id, "Retiro", lineas));
            Assert.Contains("Cambió el precio", error.Message);
            Assert.Equal(120, lineas[0].PrecioUnitario);
            Assert.Equal(240, lineas[0].Subtotal);
        }

        [Fact]
        public void ElCostoDeUnaVentaViejaNoCambiaSiDespuesSubeElCosto()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = ProductoConCosto(100, costo: 60);
            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, producto, 1);
            int id;
            using (var db = _bd.NuevoContexto())
                id = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", lineas).Id;

            using (var db = _bd.NuevoContexto())
            {
                db.Productos.Find(producto.Id).Costo = 90;
                db.SaveChanges();
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(60, verificar.DetallesPedido.Single(d => d.PedidoId == id).CostoUnitario);
        }

        [Fact]
        public void ActualizarPrecios_CambiaElPrecioDeVenta()
        {
            var producto = ProductoConCosto(1000);
            using (var db = _bd.NuevoContexto())
                ServicioProductos.ActualizarPrecios(db, new[] { producto.Id }, 10, 0);

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(1100, verificar.Productos.Find(producto.Id).Precio);
        }
    }

    // Compras
    [Collection("BaseDeDatos")]
    public class ComprasTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public ComprasTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private static IngresoProductoTemp Linea(string nombre, int cantidad, decimal costo, decimal precio = 1000) =>
            new IngresoProductoTemp { Nombre = nombre, Marca = "Marca", Categoria = "Agua", Precio = precio, Cantidad = cantidad, Costo = costo };

        [Fact]
        public void Compra_QuedaRegistradaConCostoYMovimientos()
        {
            var vendedor = _bd.CrearVendedor("v");

            List<Producto> productos;
            using (var db = _bd.NuevoContexto())
                productos = ServicioProductos.RegistrarIngreso(db,
                    new List<IngresoProductoTemp> { Linea("Agua", 24, 400), Linea("Soda", 12, 300) },
                    vendedor.Id, "  A-0001-123  ");

            using var verificar = _bd.NuevoContexto();
            var compra = verificar.Compras.Include(c => c.Detalles).Single();
            Assert.Equal("A-0001-123", compra.Comprobante);
            Assert.Equal(24 * 400 + 12 * 300, compra.Total);
            Assert.Equal(2, compra.Detalles.Count);
            Assert.Equal(vendedor.Id, compra.VendedorId);

            var agua = verificar.Productos.Single(p => p.Nombre == "Agua");
            Assert.Equal(400, agua.Costo);
            Assert.Equal(24, agua.Stock);
            Assert.All(verificar.MovimientosStock.ToList(), m => Assert.Equal(compra.Id, m.CompraId));

            var fila = Assert.Single(ServicioCompras.Compras(verificar, null, null));
            Assert.Equal(36, fila.Unidades);
            Assert.Equal(2, fila.Productos);
            Assert.Equal("A-0001-123", fila.ComprobanteTexto);
            Assert.Equal("v", fila.Usuario);
            Assert.Equal(2, ServicioCompras.DetalleDe(verificar, compra.Id).Count);

            // Filtrado por fechas
            Assert.Single(ServicioCompras.Compras(verificar, DateTime.Today, DateTime.Today));
            Assert.Empty(ServicioCompras.Compras(verificar, DateTime.Today.AddDays(-10), DateTime.Today.AddDays(-1)));
        }

        [Fact]
        public void CompraSinCosto_NoBorraElCostoQueTenia()
        {
            using (var db = _bd.NuevoContexto())
                ServicioProductos.RegistrarIngreso(db, new List<IngresoProductoTemp> { Linea("Agua", 10, 400) });
            using (var db = _bd.NuevoContexto())
                ServicioProductos.RegistrarIngreso(db, new List<IngresoProductoTemp> { Linea("Agua", 5, 0) });

            using var verificar = _bd.NuevoContexto();
            var agua = verificar.Productos.Single();
            Assert.Equal(400, agua.Costo);
            Assert.Equal(15, agua.Stock);
            Assert.Equal("-", ServicioCompras.Compras(verificar, null, null).First().ComprobanteTexto);
        }

        [Fact]
        public void EliminarUnProductoCargadoPorError_LoSacaDeLaCompra()
        {
            List<Producto> productos;
            using (var db = _bd.NuevoContexto())
                productos = ServicioProductos.RegistrarIngreso(db,
                    new List<IngresoProductoTemp> { Linea("Agua", 2, 100), Linea("Error", 1, 50) });

            using (var db = _bd.NuevoContexto())
                ServicioProductos.Eliminar(db, productos.Single(p => p.Nombre == "Error").Id);

            using (var db = _bd.NuevoContexto())
            {
                var compra = db.Compras.Include(c => c.Detalles).Single();
                Assert.Equal(200, compra.Total);
                Assert.Single(compra.Detalles);
            }

            // Si era el único producto de la compra, la compra se borra
            using (var db = _bd.NuevoContexto())
                ServicioProductos.Eliminar(db, productos.Single(p => p.Nombre == "Agua").Id);
            using var verificar = _bd.NuevoContexto();
            Assert.Empty(verificar.Compras);
        }
    }
}
