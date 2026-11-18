using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    [Collection("BaseDeDatos")]
    public class ModificarPedidoTests
    {
        private readonly BaseDeDatosPruebas _bd;
        private readonly Vendedor _vendedor;

        public ModificarPedidoTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
            _vendedor = _bd.CrearVendedor("v");
        }

        private int Registrar(Cliente cliente, params (Producto Producto, int Cantidad)[] lineas)
        {
            var detalles = new List<DetallePedidoTemp>();
            foreach (var (producto, cantidad) in lineas)
                ServicioPedidos.AgregarProducto(detalles, producto, cantidad);
            using var db = _bd.NuevoContexto();
            return ServicioPedidos.Registrar(db, cliente.Id, _vendedor.Id, "Envio", detalles).Id;
        }

        // Las líneas del pedido tal como las arma la pantalla al abrirlo
        private List<DetallePedidoTemp> Lineas(int pedidoId)
        {
            using var db = _bd.NuevoContexto();
            var pedido = db.Pedidos.Include(p => p.Detalles).ThenInclude(d => d.Producto).Single(p => p.Id == pedidoId);
            return ServicioPedidos.LineasDelPedido(pedido);
        }

        private ResultadoModificacion Modificar(int pedidoId, List<DetallePedidoTemp> lineas, string tipoEntrega = "Envio")
        {
            using var db = _bd.NuevoContexto();
            return ServicioPedidos.Modificar(db, pedidoId, tipoEntrega, lineas, _vendedor.Id);
        }

        private Producto Producto(int id)
        {
            using var db = _bd.NuevoContexto();
            return db.Productos.Find(id);
        }

        private Pedido Pedido(int id)
        {
            using var db = _bd.NuevoContexto();
            return db.Pedidos.Include(p => p.Detalles).Single(p => p.Id == id);
        }

        [Fact]
        public void SubirCantidad_DescuentaSoloLaDiferenciaYActualizaElTotal()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            int pedidoId = Registrar(cliente, (producto, 2));

            var lineas = Lineas(pedidoId);
            ServicioPedidos.CambiarCantidad(lineas, producto.Id, 5, disponible: 10);   // 8 libres + 2 del pedido
            var resultado = Modificar(pedidoId, lineas);

            Assert.Equal(200, resultado.TotalAnterior);
            Assert.Equal(500, resultado.TotalNuevo);
            Assert.Equal(500, resultado.FaltaCobrar);
            Assert.Equal(5, Producto(producto.Id).Stock);   // 10 - 5
            Assert.Equal(5, Assert.Single(Pedido(pedidoId).Detalles).Cantidad);

            using var db = _bd.NuevoContexto();
            var movimiento = db.MovimientosStock.Single(m => m.Tipo == TiposMovimiento.ModificacionPedido);
            Assert.Equal(-3, movimiento.Cantidad);
            Assert.Equal(pedidoId, movimiento.PedidoId);
            Assert.Equal(_vendedor.Id, movimiento.VendedorId);
        }

        [Fact]
        public void QuitarProducto_DevuelveSuStockYBorraLaLinea()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var a = _bd.CrearProducto("A1", 100, 10);
            var b = _bd.CrearProducto("B1", 50, 10);
            int pedidoId = Registrar(cliente, (a, 2), (b, 4));

            var lineas = Lineas(pedidoId);
            lineas.RemoveAll(l => l.ProductoId == b.Id);
            var resultado = Modificar(pedidoId, lineas);

            Assert.Equal(200, resultado.TotalNuevo);
            Assert.Equal(10, Producto(b.Id).Stock);
            Assert.Equal(8, Producto(a.Id).Stock);
            Assert.Equal(a.Id, Assert.Single(Pedido(pedidoId).Detalles).ProductoId);
        }

        [Fact]
        public void LosProductosQueYaTeniaConservanSuPrecioYLosNuevosVanAlPrecioDeHoy()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var a = _bd.CrearProducto("A1", 100, 10);
            var b = _bd.CrearProducto("B1", 50, 10);
            int pedidoId = Registrar(cliente, (a, 1));

            // Después de registrar el pedido, aumentan los dos precios
            using (var db = _bd.NuevoContexto())
            {
                db.Productos.Find(a.Id).Precio = 130;
                db.Productos.Find(b.Id).Precio = 70;
                db.SaveChanges();
            }

            var lineas = Lineas(pedidoId);
            ServicioPedidos.CambiarCantidad(lineas, a.Id, 2, disponible: 10);
            ServicioPedidos.AgregarProducto(lineas, Producto(b.Id), 3, disponible: 10);
            var resultado = Modificar(pedidoId, lineas);

            Assert.Equal(2 * 100 + 3 * 70, resultado.TotalNuevo);
            var detalles = Pedido(pedidoId).Detalles.ToDictionary(d => d.ProductoId);
            Assert.Equal(100, detalles[a.Id].PrecioUnitario);
            Assert.Equal(70, detalles[b.Id].PrecioUnitario);
        }

        [Fact]
        public void SiCambiaElPrecioDeUnProductoNuevoMientrasSeModifica_AvisaYNoGuarda()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var a = _bd.CrearProducto("A1", 100, 10);
            var b = _bd.CrearProducto("B1", 50, 10);
            int pedidoId = Registrar(cliente, (a, 1));

            var lineas = Lineas(pedidoId);
            ServicioPedidos.AgregarProducto(lineas, Producto(b.Id), 1);

            using (var db = _bd.NuevoContexto())
            {
                db.Productos.Find(b.Id).Precio = 80;
                db.SaveChanges();
            }

            var error = Assert.Throws<InvalidOperationException>(() => Modificar(pedidoId, lineas));
            Assert.Contains("Cambió el precio", error.Message);
            Assert.Equal(80, lineas.Single(l => l.ProductoId == b.Id).PrecioUnitario);   // la pantalla ya muestra el nuevo
            Assert.Equal(10, Producto(b.Id).Stock);
            Assert.Equal(100, Pedido(pedidoId).Total);

            // Confirmando otra vez, se guarda con el precio nuevo
            Assert.Equal(180, Modificar(pedidoId, lineas).TotalNuevo);
        }

        [Fact]
        public void SinStockSuficiente_NoCambiaNada()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 5);
            int pedidoId = Registrar(cliente, (producto, 2));   // quedan 3 libres

            var lineas = Lineas(pedidoId);
            lineas[0].Cantidad = 6;      // necesita 4 más
            lineas[0].Subtotal = 600;

            var error = Assert.Throws<InvalidOperationException>(() => Modificar(pedidoId, lineas));
            Assert.Contains("Stock disponible: 5", error.Message);
            Assert.Equal(3, Producto(producto.Id).Stock);
            Assert.Equal(2, Assert.Single(Pedido(pedidoId).Detalles).Cantidad);

            // En la pantalla, el control es el mismo: 3 libres + 2 del pedido
            Assert.Throws<InvalidOperationException>(() =>
                ServicioPedidos.CambiarCantidad(Lineas(pedidoId), producto.Id, 6, disponible: 5));
        }

        [Theory]
        [InlineData("EnDistribucion")]
        [InlineData("Entregado")]
        [InlineData("Cancelado")]
        public void UnPedidoQueYaSalio_NoSePuedeModificar(string estado)
        {
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var producto = _bd.CrearProducto("A1", 100, 10);
            int pedidoId = Registrar(cliente, (producto, 2));
            using (var db = _bd.NuevoContexto())
            {
                db.Pedidos.Find(pedidoId).Estado = estado;
                db.SaveChanges();
            }

            var lineas = Lineas(pedidoId);
            lineas[0].Cantidad = 1;
            var error = Assert.Throws<InvalidOperationException>(() => Modificar(pedidoId, lineas));
            Assert.Contains("ya no se puede modificar", error.Message);
            Assert.False(ServicioPedidos.SePuedeModificar(estado));
        }

        [Fact]
        public void EnPreparacion_SePuedeModificar()
        {
            Assert.True(ServicioPedidos.SePuedeModificar("Registrado"));
            Assert.True(ServicioPedidos.SePuedeModificar("EnPreparacion"));
        }

        [Fact]
        public void SinCambiosOSinProductos_NoGuarda()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            int pedidoId = Registrar(cliente, (producto, 2));

            Assert.Contains("ningún cambio",
                Assert.Throws<InvalidOperationException>(() => Modificar(pedidoId, Lineas(pedidoId))).Message);
            Assert.Contains("cancelá el pedido",
                Assert.Throws<InvalidOperationException>(() => Modificar(pedidoId, new List<DetallePedidoTemp>())).Message);
        }

        [Fact]
        public void CambiarSoloElTipoDeEntrega()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            int pedidoId = Registrar(cliente, (producto, 2));

            Modificar(pedidoId, Lineas(pedidoId), "Retiro");

            Assert.Equal("Retiro", Pedido(pedidoId).TipoEntrega);
            Assert.Equal(8, Producto(producto.Id).Stock);
            using var db = _bd.NuevoContexto();
            Assert.DoesNotContain(db.MovimientosStock, m => m.Tipo == TiposMovimiento.ModificacionPedido);
        }

        [Fact]
        public void SiYaPagoYElTotalBaja_SeDevuelveLaDiferenciaYLaCajaDeHoyLoMuestra()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            int pedidoId = Registrar(cliente, (producto, 10));
            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedidoId, "Efectivo");   // pagó 1000

            var lineas = Lineas(pedidoId);
            ServicioPedidos.CambiarCantidad(lineas, producto.Id, 7, disponible: 10);
            var resultado = Modificar(pedidoId, lineas);

            Assert.Equal(300, resultado.ADevolver);
            Assert.Equal(0, resultado.FaltaCobrar);

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(700, ServicioPagos.Cobrado(verificar, pedidoId));
            Assert.True(ServicioPagos.EstaPagado(verificar, verificar.Pedidos.Find(pedidoId)));

            // Hoy: entró 1000, se devolvieron 1000 y se volvió a cobrar 700 → quedan 700 en efectivo
            Assert.Equal(700, ServicioInicio.CobradoDelDia(verificar, DateTime.Today, "Efectivo"));
            Assert.Equal(1000, verificar.Pagos.Where(pg => pg.PedidoId == pedidoId && pg.Anulado).Sum(pg => pg.Importe));
        }

        [Fact]
        public void SiPagoEnPartesYElTotalBaja_SoloSeAnulaLoQueSobra()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            int pedidoId = Registrar(cliente, (producto, 10));
            var ayer = DateTime.Today.AddDays(-1).AddHours(10);
            using (var db = _bd.NuevoContexto())
            {
                ServicioPagos.Registrar(db, pedidoId, "Transferencia", 600);
                ServicioPagos.Registrar(db, pedidoId, "Efectivo", 200);
                // El de transferencia fue ayer
                db.Pagos.Single(pg => pg.MetodoPago == "Transferencia").Fecha = ayer;
                db.SaveChanges();
            }

            var lineas = Lineas(pedidoId);
            ServicioPedidos.CambiarCantidad(lineas, producto.Id, 5, disponible: 10);   // total 500, pagó 800
            var resultado = Modificar(pedidoId, lineas);

            Assert.Equal(300, resultado.ADevolver);
            using var verificar = _bd.NuevoContexto();
            Assert.Equal(500, ServicioPagos.Cobrado(verificar, pedidoId));

            // Lo cobrado ayer no cambia: los pagos no se borran
            Assert.Equal(600, ServicioInicio.CobradoDelDia(verificar, ayer));
            // Hoy: +200 efectivo cobrado, -200 efectivo y -600 transferencia devueltos, +500 transferencia vuelta a cobrar
            Assert.Equal(0, ServicioInicio.CobradoDelDia(verificar, DateTime.Today, "Efectivo"));
            Assert.Equal(-100, ServicioInicio.CobradoDelDia(verificar, DateTime.Today, "Transferencia"));
        }

        [Fact]
        public void CuentaCorriente_ElSaldoDelClienteSeRecalcula()
        {
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var producto = _bd.CrearProducto("A1", 100, 10);
            int pedidoId = Registrar(cliente, (producto, 2));

            var lineas = Lineas(pedidoId);
            ServicioPedidos.CambiarCantidad(lineas, producto.Id, 6, disponible: 10);
            Modificar(pedidoId, lineas);

            using var db = _bd.NuevoContexto();
            Assert.Equal(600, db.Clientes.Find(cliente.Id).Saldo);
        }

        [Fact]
        public void ProductoDadoDeBaja_SePuedeBajarPeroNoSubir()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            int pedidoId = Registrar(cliente, (producto, 4));
            using (var db = _bd.NuevoContexto())
            {
                db.Productos.Find(producto.Id).Activo = false;
                db.SaveChanges();
            }

            var subir = Lineas(pedidoId);
            subir[0].Cantidad = 5;
            Assert.Contains("dado de baja", Assert.Throws<InvalidOperationException>(() => Modificar(pedidoId, subir)).Message);

            var bajar = Lineas(pedidoId);
            ServicioPedidos.CambiarCantidad(bajar, producto.Id, 1, disponible: 10);
            Modificar(pedidoId, bajar);
            Assert.Equal(9, Producto(producto.Id).Stock);
        }

        [Fact]
        public void AgregarProducto_ConDisponible_CuentaLoQueElPedidoYaTenia()
        {
            var producto = new Producto { Id = 1, Nombre = "Agua", Marca = "X", Precio = 10, Stock = 0 };
            var lineas = new List<DetallePedidoTemp>();

            // Sin stock libre, pero el pedido ya tenía 3: se pueden volver a agregar hasta 3
            ServicioPedidos.AgregarProducto(lineas, producto, 3, disponible: 3);
            Assert.Throws<InvalidOperationException>(() => ServicioPedidos.AgregarProducto(lineas, producto, 1, disponible: 3));
            Assert.Throws<InvalidOperationException>(() => ServicioPedidos.AgregarProducto(new List<DetallePedidoTemp>(), producto, 1));
        }

        [Fact]
        public void CambiarCantidad_ValidaLaCantidad()
        {
            var lineas = new List<DetallePedidoTemp>
            {
                new DetallePedidoTemp { ProductoId = 1, NombreProducto = "Agua", Cantidad = 2, PrecioLista = 10, PrecioUnitario = 10, Subtotal = 20 }
            };

            Assert.Throws<InvalidOperationException>(() => ServicioPedidos.CambiarCantidad(lineas, 1, 0, 10));
            Assert.Throws<InvalidOperationException>(() => ServicioPedidos.CambiarCantidad(lineas, 2, 1, 10));
            Assert.Throws<InvalidOperationException>(() => ServicioPedidos.CambiarCantidad(lineas, 1, 11, 10));

            ServicioPedidos.CambiarCantidad(lineas, 1, 4, 10);
            Assert.Equal(40, lineas[0].Subtotal);
        }
    }
}
