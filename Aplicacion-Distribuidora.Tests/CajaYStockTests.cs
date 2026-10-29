using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    [Collection("BaseDeDatos")]
    public class CajaTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public CajaTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private int CrearPedido(Cliente cliente, Vendedor vendedor, Producto producto)
        {
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 1);
            using var db = _bd.NuevoContexto();
            return ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles).Id;
        }

        private void CambiarFechas(int pedidoId, DateTime cobro, DateTime? anulacion = null)
        {
            using var db = _bd.NuevoContexto();
            foreach (var pago in db.Pagos.Where(pg => pg.PedidoId == pedidoId))
            {
                pago.Fecha = cobro;
                if (anulacion.HasValue)
                    pago.FechaAnulacion = anulacion;
            }
            db.SaveChanges();
        }

        [Fact]
        public void Caja_SeparaPorMetodoYDescuentaLasDevolucionesDelDiaEnQueSeDevolvieron()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 50);
            var lunes = new DateTime(2026, 3, 9);

            int efectivo = CrearPedido(cliente, vendedor, producto);
            int transferencia = CrearPedido(cliente, vendedor, producto);
            int parcial = CrearPedido(cliente, vendedor, producto);
            int devuelto = CrearPedido(cliente, vendedor, producto);

            using (var db = _bd.NuevoContexto())
            {
                ServicioPagos.Registrar(db, efectivo, "Efectivo");
                ServicioPagos.Registrar(db, transferencia, "Transferencia");
                ServicioPagos.Registrar(db, parcial, "Efectivo", 40);
                ServicioPagos.Registrar(db, devuelto, "Efectivo");
                ServicioPedidos.Cancelar(db, devuelto);
            }
            foreach (var id in new[] { efectivo, transferencia, parcial })
                CambiarFechas(id, lunes.AddHours(10));
            CambiarFechas(devuelto, lunes.AddHours(11), anulacion: lunes.AddDays(1).AddHours(9));   // se devolvió el martes

            using var verificar = _bd.NuevoContexto();

            var cajaLunes = CajaDelDia.Armar(verificar, lunes);
            Assert.Equal(240, cajaLunes.Cobrado("Efectivo"));        // 100 + 40 + 100 (el que después se devolvió)
            Assert.Equal(100, cajaLunes.Cobrado("Transferencia"));
            Assert.Equal(0, cajaLunes.Devuelto());
            Assert.Equal(340, cajaLunes.Neto());
            Assert.Equal(4, cajaLunes.Movimientos.Count);

            var cajaMartes = CajaDelDia.Armar(verificar, lunes.AddDays(1));
            var devolucion = Assert.Single(cajaMartes.Movimientos);
            Assert.Equal("Devolución", devolucion.Tipo);
            Assert.Equal(-100, devolucion.Importe);
            Assert.Equal(-100, cajaMartes.Neto("Efectivo"));         // salió efectivo de la caja
            Assert.Equal("Ana Prueba", devolucion.Cliente);

            Assert.Empty(CajaDelDia.Armar(verificar, lunes.AddDays(2)).Movimientos);
        }
    }

    [Collection("BaseDeDatos")]
    public class StockMinimoTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public StockMinimoTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        [Theory]
        [InlineData(10, 5, true, "")]
        [InlineData(5, 5, true, "Stock bajo")]          // en el mínimo ya avisa
        [InlineData(2, 5, true, "Stock bajo")]
        [InlineData(0, 5, true, "Sin stock")]
        [InlineData(0, 0, true, "Sin stock")]           // con mínimo 0, avisa solo cuando no queda nada
        [InlineData(1, 0, true, "")]
        [InlineData(0, 5, false, "Dado de baja")]       // un producto dado de baja no avisa
        public void StockBajo_SegunElMinimo(int stock, int minimo, bool activo, string estado)
        {
            var producto = new Producto { Stock = stock, StockMinimo = minimo, Activo = activo };
            Assert.Equal(estado, producto.EstadoStock);
            Assert.Equal(activo && estado != "", producto.StockBajo);
        }

        [Fact]
        public void Ingreso_GuardaElMinimo_YSinIndicarloUsaElValorPorDefecto()
        {
            var lista = new List<IngresoProductoTemp>();
            ServicioProductos.AgregarALista(lista, new IngresoProductoTemp
                { Nombre = "Agua", Marca = "X", Categoria = "Agua", Precio = 10, Cantidad = 20, StockMinimo = 8 });
            ServicioProductos.AgregarALista(lista, new IngresoProductoTemp
                { Nombre = "Soda", Marca = "X", Categoria = "Agua", Precio = 10, Cantidad = 20 });

            using (var db = _bd.NuevoContexto())
                ServicioProductos.RegistrarIngreso(db, lista);

            using (var db = _bd.NuevoContexto())
            {
                Assert.Equal(8, db.Productos.Single(p => p.Nombre == "Agua").StockMinimo);
                Assert.Equal(Producto.StockMinimoPorDefecto, db.Productos.Single(p => p.Nombre == "Soda").StockMinimo);
            }

            // Una reposición sin indicar el mínimo conserva el que tenía
            using (var db = _bd.NuevoContexto())
                ServicioProductos.RegistrarIngreso(db, new List<IngresoProductoTemp>
                    { new IngresoProductoTemp { Nombre = "Agua", Marca = "X", Categoria = "Agua", Precio = 10, Cantidad = 5 } });

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(8, verificar.Productos.Single(p => p.Nombre == "Agua").StockMinimo);
        }

        [Fact]
        public void CambiarStockMinimo_GuardaYNoAceptaNegativos()
        {
            var producto = _bd.CrearProducto("A1", 100, 50);

            using (var db = _bd.NuevoContexto())
            {
                ServicioProductos.CambiarStockMinimo(db, producto.Id, 12);
                Assert.Throws<InvalidOperationException>(() => ServicioProductos.CambiarStockMinimo(db, producto.Id, -1));
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(12, verificar.Productos.Find(producto.Id).StockMinimo);
        }
    }
}
