using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Historial de stock y ajustes manuales
    [Collection("BaseDeDatos")]
    public class MovimientosStockTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public MovimientosStockTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private int RegistrarPedido(Cliente cliente, Vendedor vendedor, Producto producto, int cantidad)
        {
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, cantidad);
            using var db = _bd.NuevoContexto();
            return ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles).Id;
        }

        private List<MovimientoStock> Movimientos(int productoId)
        {
            using var db = _bd.NuevoContexto();
            return db.MovimientosStock.Where(m => m.ProductoId == productoId).OrderBy(m => m.Id).ToList();
        }

        private int Stock(int productoId)
        {
            using var db = _bd.NuevoContexto();
            return db.Productos.Find(productoId).Stock;
        }

        [Fact]
        public void Venta_DejaUnMovimientoConElPedidoYLaCuenta()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);

            int pedidoId = RegistrarPedido(cliente, vendedor, producto, 3);

            var m = Assert.Single(Movimientos(producto.Id));
            Assert.Equal(TiposMovimiento.Venta, m.Tipo);
            Assert.Equal(-3, m.Cantidad);
            Assert.Equal(10, m.StockAnterior);
            Assert.Equal(7, m.StockResultante);
            Assert.Equal(pedidoId, m.PedidoId);
            Assert.Equal(vendedor.Id, m.VendedorId);
            Assert.Equal(7, Stock(producto.Id));
        }

        [Fact]
        public void Cancelacion_DevuelveElStockConSuMovimiento()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            int pedidoId = RegistrarPedido(cliente, vendedor, producto, 4);

            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Cancelar(db, pedidoId, vendedor.Id);

            var movimientos = Movimientos(producto.Id);
            Assert.Equal(2, movimientos.Count);
            var cancelacion = movimientos[1];
            Assert.Equal(TiposMovimiento.Cancelacion, cancelacion.Tipo);
            Assert.Equal(4, cancelacion.Cantidad);
            Assert.Equal(6, cancelacion.StockAnterior);
            Assert.Equal(10, cancelacion.StockResultante);
            Assert.Equal(pedidoId, cancelacion.PedidoId);
            Assert.Equal(10, Stock(producto.Id));
        }

        [Fact]
        public void Ingreso_ProductoNuevoYReposicion_QuedanEnElHistorial()
        {
            var vendedor = _bd.CrearVendedor("v");

            Producto nuevo;
            using (var db = _bd.NuevoContexto())
                nuevo = ServicioProductos.RegistrarIngreso(db, new List<IngresoProductoTemp>
                {
                    new IngresoProductoTemp { Nombre = "Agua", Marca = "Sierra", Categoria = "Agua", Precio = 500, Cantidad = 24 }
                }, vendedor.Id).Single();

            using (var db = _bd.NuevoContexto())
                ServicioProductos.RegistrarIngreso(db, new List<IngresoProductoTemp>
                {
                    new IngresoProductoTemp { Nombre = "Agua", Marca = "Sierra", Categoria = "Agua", Precio = 550, Cantidad = 6 }
                }, vendedor.Id, "R-0001");

            var movimientos = Movimientos(nuevo.Id);
            Assert.Equal(new[] { 24, 6 }, movimientos.Select(m => m.Cantidad));
            Assert.All(movimientos, m => Assert.Equal(TiposMovimiento.Ingreso, m.Tipo));
            Assert.All(movimientos, m => Assert.Equal(vendedor.Id, m.VendedorId));
            Assert.Equal(0, movimientos[0].StockAnterior);
            Assert.Equal(24, movimientos[0].StockResultante);
            Assert.Equal(30, movimientos[1].StockResultante);
            Assert.Equal(30, Stock(nuevo.Id));

            // En la pantalla, cada ingreso dice con qué compra entró (el N° del Historial de compras)
            using var verificar = _bd.NuevoContexto();
            var compras = verificar.Compras.OrderBy(c => c.Id).Select(c => c.Id).ToList();
            var filas = ServicioStock.Historial(verificar, null, null, productoId: nuevo.Id).OrderBy(f => f.Id).ToList();
            Assert.Equal($"Compra N° {compras[0]}", filas[0].Detalle);
            Assert.Equal($"Compra N° {compras[1]} · Comprobante R-0001", filas[1].Detalle);
        }

        [Fact]
        public void AjusteDeSalida_DescuentaConMotivoYNoDejaStockNegativo()
        {
            var vendedor = _bd.CrearVendedor("v");
            var producto = _bd.CrearProducto("A1", 100, 10);

            using (var db = _bd.NuevoContexto())
                ServicioStock.Ajustar(db, producto.Id, TipoAjuste.Salida, 3, "Rotura", "  se cayó  un pack ", vendedor.Id);

            var m = Assert.Single(Movimientos(producto.Id));
            Assert.Equal(TiposMovimiento.Ajuste, m.Tipo);
            Assert.Equal(-3, m.Cantidad);
            Assert.Equal("Rotura", m.Motivo);
            Assert.Equal("se cayó un pack", m.Observacion);
            Assert.Equal(vendedor.Id, m.VendedorId);
            Assert.Equal(7, Stock(producto.Id));

            using (var db = _bd.NuevoContexto())
            {
                var error = Assert.Throws<InvalidOperationException>(() =>
                    ServicioStock.Ajustar(db, producto.Id, TipoAjuste.Salida, 8, "Vencimiento", "", vendedor.Id));
                Assert.Contains("el stock", error.Message);
            }
            Assert.Equal(7, Stock(producto.Id));
            Assert.Single(Movimientos(producto.Id));
        }

        [Fact]
        public void AjusteDeEntrada_Suma()
        {
            var producto = _bd.CrearProducto("A1", 100, 10);

            using (var db = _bd.NuevoContexto())
                ServicioStock.Ajustar(db, producto.Id, TipoAjuste.Entrada, 2, "Devolución de cliente", null, null);

            Assert.Equal(12, Stock(producto.Id));
            Assert.Equal(2, Assert.Single(Movimientos(producto.Id)).Cantidad);
        }

        [Fact]
        public void Conteo_FijaElStockContadoYAnotaLaDiferencia()
        {
            var producto = _bd.CrearProducto("A1", 100, 10);

            using (var db = _bd.NuevoContexto())
                ServicioStock.Ajustar(db, producto.Id, TipoAjuste.Conteo, 8, null, "", null);

            var m = Assert.Single(Movimientos(producto.Id));
            Assert.Equal(-2, m.Cantidad);
            Assert.Equal(ServicioStock.MotivoConteo, m.Motivo);
            Assert.Equal(8, Stock(producto.Id));

            // Contar lo mismo que ya hay no es un ajuste
            using (var db = _bd.NuevoContexto())
                Assert.Throws<InvalidOperationException>(() =>
                    ServicioStock.Ajustar(db, producto.Id, TipoAjuste.Conteo, 8, null, "", null));

            // Contar 0 sí se puede (se terminó todo)
            using (var db = _bd.NuevoContexto())
                ServicioStock.Ajustar(db, producto.Id, TipoAjuste.Conteo, 0, null, "", null);
            Assert.Equal(0, Stock(producto.Id));
        }

        [Theory]
        [InlineData(TipoAjuste.Salida, 0, "Rotura", "")]              // cantidad cero
        [InlineData(TipoAjuste.Salida, 2, null, "")]                  // sin motivo
        [InlineData(TipoAjuste.Salida, 2, "Devolución de cliente", "")]   // motivo de entrada en una salida
        [InlineData(TipoAjuste.Entrada, 2, "Otro", "   ")]            // "Otro" sin explicar
        public void Ajuste_DatosInvalidos_NoCambiaNada(TipoAjuste tipo, int cantidad, string motivo, string observacion)
        {
            var producto = _bd.CrearProducto("A1", 100, 10);

            using (var db = _bd.NuevoContexto())
                Assert.Throws<InvalidOperationException>(() =>
                    ServicioStock.Ajustar(db, producto.Id, tipo, cantidad, motivo, observacion, null));

            Assert.Equal(10, Stock(producto.Id));
            Assert.Empty(Movimientos(producto.Id));
        }

        [Fact]
        public void Diferencia_MismaReglaQueMuestraLaVentana()
        {
            Assert.Equal(-3, ServicioStock.Diferencia(TipoAjuste.Salida, 3, 10));
            Assert.Equal(3, ServicioStock.Diferencia(TipoAjuste.Entrada, 3, 10));
            Assert.Equal(-7, ServicioStock.Diferencia(TipoAjuste.Conteo, 3, 10));
            Assert.Equal(5, ServicioStock.Diferencia(TipoAjuste.Conteo, 15, 10));
        }

        [Fact]
        public void Historial_FiltraPorProductoTipoYFechaDelMasNuevoAlMasViejo()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var a = _bd.CrearProducto("A1", 100, 10);
            var b = _bd.CrearProducto("B1", 100, 10);

            int pedidoId = RegistrarPedido(cliente, vendedor, a, 2);
            using (var db = _bd.NuevoContexto())
            {
                ServicioStock.Ajustar(db, a.Id, TipoAjuste.Salida, 1, "Rotura", "", vendedor.Id);
                ServicioStock.Ajustar(db, b.Id, TipoAjuste.Entrada, 5, "Mercadería encontrada", "", null);
            }

            // Un movimiento viejo, fuera del rango de fechas
            using (var db = _bd.NuevoContexto())
            {
                var viejo = db.MovimientosStock.Single(m => m.ProductoId == b.Id);
                viejo.Fecha = DateTime.Today.AddDays(-60);
                db.SaveChanges();
            }

            using var verificar = _bd.NuevoContexto();

            var deA = ServicioStock.Historial(verificar, null, null, productoId: a.Id);
            Assert.Equal(new[] { TiposMovimiento.Ajuste, TiposMovimiento.Venta }, deA.Select(m => m.Tipo));
            Assert.Equal($"Pedido N° {pedidoId}", deA[1].Detalle);
            Assert.Equal("v", deA[0].Usuario);
            Assert.Equal("-1", deA[0].CantidadTexto);
            Assert.Equal("10 → 8", deA[1].StockTexto);

            var ventas = ServicioStock.Historial(verificar, null, null, TiposMovimiento.Venta);
            Assert.Equal(a.Id, Assert.Single(ventas).ProductoId);

            var ultimoMes = ServicioStock.Historial(verificar, DateTime.Today.AddDays(-30), DateTime.Today);
            Assert.DoesNotContain(ultimoMes, m => m.ProductoId == b.Id);
            Assert.Equal(2, ultimoMes.Count);

            var deB = Assert.Single(ServicioStock.Historial(verificar, null, null, productoId: b.Id));
            Assert.Equal("+5", deB.CantidadTexto);
            Assert.Equal("-", deB.UsuarioTexto);
        }

        [Fact]
        public void LosMovimientosCuadranConElStock()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 0);

            using (var db = _bd.NuevoContexto())
                ServicioStock.Ajustar(db, producto.Id, TipoAjuste.Conteo, 20, null, "", null);
            int p1 = RegistrarPedido(cliente, vendedor, Recargar(producto.Id), 5);
            RegistrarPedido(cliente, vendedor, Recargar(producto.Id), 3);
            using (var db = _bd.NuevoContexto())
            {
                ServicioPedidos.Cancelar(db, p1);
                ServicioStock.Ajustar(db, producto.Id, TipoAjuste.Salida, 2, "Vencimiento", "", null);
            }

            var movimientos = Movimientos(producto.Id);
            Assert.Equal(Stock(producto.Id), movimientos.Sum(m => m.Cantidad));
            // Cada movimiento arranca donde terminó el anterior
            for (int i = 1; i < movimientos.Count; i++)
                Assert.Equal(movimientos[i - 1].StockResultante, movimientos[i].StockAnterior);
        }

        [Fact]
        public void EliminarUnProductoSinVentas_BorraTambienSuHistorial()
        {
            var producto = _bd.CrearProducto("A1", 100, 10);
            using (var db = _bd.NuevoContexto())
                ServicioStock.Ajustar(db, producto.Id, TipoAjuste.Salida, 1, "Rotura", "", null);

            using (var db = _bd.NuevoContexto())
                ServicioProductos.Eliminar(db, producto.Id);

            using var verificar = _bd.NuevoContexto();
            Assert.Null(verificar.Productos.Find(producto.Id));
            Assert.Empty(verificar.MovimientosStock.Where(m => m.ProductoId == producto.Id));
        }

        private Producto Recargar(int productoId)
        {
            using var db = _bd.NuevoContexto();
            return db.Productos.Find(productoId);
        }
    }
}
