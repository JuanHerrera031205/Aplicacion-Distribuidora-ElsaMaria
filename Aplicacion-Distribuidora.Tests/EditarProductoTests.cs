using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Editar un producto y actualizar precios en bloque
    [Collection("BaseDeDatos")]
    public class EditarProductoTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public EditarProductoTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private static DatosProducto Datos(string nombre = "Agua mineral", string marca = "Sierra",
            string categoria = "Agua", decimal precio = 700, int minimo = 3) =>
            new DatosProducto { Nombre = nombre, Marca = marca, Categoria = categoria, Precio = precio, StockMinimo = minimo };

        [Fact]
        public void Editar_CambiaLosDatosPeroNoElCodigoNiElStock()
        {
            var producto = _bd.CrearProducto("P00001", 500, 12);

            using (var db = _bd.NuevoContexto())
                ServicioProductos.Editar(db, producto.Id, Datos(nombre: "  Agua   mineral ", precio: 650));

            using var verificar = _bd.NuevoContexto();
            var guardado = verificar.Productos.Find(producto.Id);
            Assert.Equal("Agua mineral", guardado.Nombre);
            Assert.Equal("Sierra", guardado.Marca);
            Assert.Equal("Agua", guardado.Categoria);
            Assert.Equal(650, guardado.Precio);
            Assert.Equal(3, guardado.StockMinimo);
            Assert.Equal("P00001", guardado.Codigo);
            Assert.Equal(12, guardado.Stock);
            Assert.Empty(verificar.MovimientosStock);   // editar no es un movimiento de stock
        }

        [Fact]
        public void Editar_ElPrecioNuevoNoCambiaLosPedidosYaRegistrados()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var producto = _bd.CrearProducto("A1", 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 2);
            int pedidoId;
            using (var db = _bd.NuevoContexto())
                pedidoId = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles).Id;

            using (var db = _bd.NuevoContexto())
                ServicioProductos.Editar(db, producto.Id, Datos(nombre: producto.Nombre, marca: producto.Marca, precio: 150));

            using var verificar = _bd.NuevoContexto();
            var pedido = verificar.Pedidos.Find(pedidoId);
            Assert.Equal(200, pedido.Total);
            Assert.Equal(100, verificar.DetallesPedido.Single(d => d.PedidoId == pedidoId).PrecioUnitario);
            Assert.Equal(200, verificar.Clientes.Find(cliente.Id).Saldo);
        }

        [Fact]
        public void Editar_NoPuedeQuedarIgualAOtroProducto()
        {
            var agua = _bd.CrearProducto("A1", 100, 10);
            var otro = _bd.CrearProducto("B1", 100, 10);
            using (var db = _bd.NuevoContexto())
            {
                var p = db.Productos.Find(otro.Id);
                p.Nombre = "Agua mineral"; p.Marca = "Sierra"; p.Activo = false;
                db.SaveChanges();
            }

            using (var db = _bd.NuevoContexto())
            {
                // "água MINERAL" = "Agua mineral" (sin importar tildes ni mayúsculas), aunque el otro esté dado de baja
                var error = Assert.Throws<InvalidOperationException>(() =>
                    ServicioProductos.Editar(db, agua.Id, Datos(nombre: "água MINERAL", marca: "sierra")));
                Assert.Contains("B1", error.Message);
                Assert.Contains("dado de baja", error.Message);
            }

            // El mismo producto sí puede "repetirse" a sí mismo (por ejemplo, para cambiar solo el precio)
            using (var db = _bd.NuevoContexto())
                ServicioProductos.Editar(db, otro.Id, Datos(precio: 999));
        }

        [Theory]
        [InlineData("", "Sierra", "Agua", 100, 0)]
        [InlineData("Agua", " ", "Agua", 100, 0)]
        [InlineData("Agua", "Sierra", "", 100, 0)]
        [InlineData("Agua", "Sierra", "Agua", 0, 0)]
        [InlineData("Agua", "Sierra", "Agua", 100, -1)]
        public void Editar_DatosInvalidos_NoGuarda(string nombre, string marca, string categoria, int precio, int minimo)
        {
            var producto = _bd.CrearProducto("A1", 100, 10);

            using (var db = _bd.NuevoContexto())
                Assert.Throws<InvalidOperationException>(() =>
                    ServicioProductos.Editar(db, producto.Id, Datos(nombre, marca, categoria, precio, minimo)));

            using var verificar = _bd.NuevoContexto();
            Assert.Equal("Producto A1", verificar.Productos.Find(producto.Id).Nombre);
        }

        [Theory]
        [InlineData(1000, 10, 0, 1100)]
        [InlineData(1000, -10, 0, 900)]
        [InlineData(999, 7.5, 0, 1073.93)]      // 1073,925 → 1073,93
        [InlineData(1234, 10, 10, 1360)]        // 1357,4 → 1360
        [InlineData(1234, 10, 50, 1350)]
        [InlineData(1234, 10, 100, 1400)]       // 1357,4 → 1400
        [InlineData(1250, 0, 100, 1300)]        // justo en la mitad: redondea para arriba
        public void PrecioActualizado_AplicaPorcentajeYRedondeo(decimal precio, decimal porcentaje, decimal redondeo, decimal esperado)
        {
            Assert.Equal(esperado, ServicioProductos.PrecioActualizado(precio, porcentaje, redondeo));
        }

        [Fact]
        public void ActualizarPrecios_SoloCambiaLosElegidos()
        {
            var a = _bd.CrearProducto("A1", 1000, 10);
            var b = _bd.CrearProducto("B1", 2000, 10);
            var c = _bd.CrearProducto("C1", 3000, 10);

            int cambiados;
            using (var db = _bd.NuevoContexto())
                cambiados = ServicioProductos.ActualizarPrecios(db, new[] { a.Id, b.Id }, 15, 100);

            Assert.Equal(2, cambiados);
            using var verificar = _bd.NuevoContexto();
            Assert.Equal(1200, verificar.Productos.Find(a.Id).Precio);   // 1150 → 1200
            Assert.Equal(2300, verificar.Productos.Find(b.Id).Precio);
            Assert.Equal(3000, verificar.Productos.Find(c.Id).Precio);
        }

        [Fact]
        public void ActualizarPrecios_NoDejaProductosSinPrecio()
        {
            var barato = _bd.CrearProducto("A1", 20, 10);

            using (var db = _bd.NuevoContexto())
            {
                var error = Assert.Throws<InvalidOperationException>(() =>
                    ServicioProductos.ActualizarPrecios(db, new[] { barato.Id }, -50, 100));   // 10 → redondea a 0
                Assert.Contains("sin precio", error.Message);

                Assert.Throws<InvalidOperationException>(() => ServicioProductos.ActualizarPrecios(db, new[] { barato.Id }, 0, 0));
                Assert.Throws<InvalidOperationException>(() => ServicioProductos.ActualizarPrecios(db, new[] { barato.Id }, -100, 0));
                Assert.Throws<InvalidOperationException>(() => ServicioProductos.ActualizarPrecios(db, Array.Empty<int>(), 10, 0));
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(20, verificar.Productos.Find(barato.Id).Precio);
        }
    }
}
