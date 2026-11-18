using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Ventas a clientes no registrados (con código anónimo) y el Registro de ventas
    [Collection("BaseDeDatos")]
    public class VentasAnonimasTests
    {
        private readonly BaseDeDatosPruebas _bd;
        private readonly Vendedor _vendedor;

        public VentasAnonimasTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
            _vendedor = _bd.CrearVendedor("v");
        }

        private static List<DetallePedidoTemp> Lineas(Producto producto, int cantidad)
        {
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, cantidad);
            return detalles;
        }

        [Fact]
        public void VentaAnonima_CreaClienteConCodigoYQuedaPagada()
        {
            var producto = _bd.CrearProducto("A1", 100, 10);

            Pedido primero, segundo;
            using (var db = _bd.NuevoContexto())
            {
                primero = ServicioPedidos.RegistrarAnonimo(db, _vendedor.Id, "Retiro", Lineas(producto, 2), "Efectivo");
                segundo = ServicioPedidos.RegistrarAnonimo(db, _vendedor.Id, "Retiro", Lineas(producto, 1), "Transferencia");
            }

            using var lectura = _bd.NuevoContexto();
            var c1 = lectura.Clientes.Find(primero.ClienteId);
            var c2 = lectura.Clientes.Find(segundo.ClienteId);
            Assert.True(c1.Anonimo);
            Assert.Equal("ANON-000001", c1.Codigo);
            Assert.Equal("ANON-000002", c2.Codigo);
            Assert.Equal("Cliente anónimo ANON-000001", c1.NombreCompleto);

            // Pagado en el momento y con el stock descontado
            Assert.Equal(200, ServicioPagos.Cobrado(lectura, primero.Id));
            Assert.Equal(7, lectura.Productos.Find(producto.Id).Stock);
        }

        [Fact]
        public void VentaAnonima_SinElegirComoPaga_NoSeRegistra()
        {
            var producto = _bd.CrearProducto("A1", 100, 10);
            using var db = _bd.NuevoContexto();

            Assert.Throws<InvalidOperationException>(() =>
                ServicioPedidos.RegistrarAnonimo(db, _vendedor.Id, "Retiro", Lineas(producto, 1), null));
            Assert.Empty(db.Clientes.Where(c => c.Anonimo));
        }

        [Fact]
        public void VentaAnonimaQueFalla_NoDejaClienteGuardado()
        {
            var producto = _bd.CrearProducto("A1", 100, 2);
            var lineas = Lineas(producto, 2);
            using (var db = _bd.NuevoContexto())
            {
                db.Productos.Find(producto.Id).Stock = 1;   // alguien vendió mientras se armaba el pedido
                db.SaveChanges();
            }

            using (var db = _bd.NuevoContexto())
                Assert.Throws<InvalidOperationException>(() =>
                    ServicioPedidos.RegistrarAnonimo(db, _vendedor.Id, "Retiro", lineas, "Efectivo"));

            using var lectura = _bd.NuevoContexto();
            Assert.Empty(lectura.Clientes.Where(c => c.Anonimo));
            Assert.Empty(lectura.Pedidos);
        }

        [Fact]
        public void Anonimos_NoAparecenEnElBuscadorDeClientes()
        {
            var producto = _bd.CrearProducto("A1", 100, 10);
            using var db = _bd.NuevoContexto();
            ServicioPedidos.RegistrarAnonimo(db, _vendedor.Id, "Retiro", Lineas(producto, 1), "Efectivo");

            Assert.Empty(ServicioClientes.Buscar(db, "anónimo"));
            Assert.Empty(ServicioClientes.Buscar(db, "ANON"));
        }

        [Fact]
        public void ReportesDeVentas_SeparaEfectivoTransferenciaYProductos()
        {
            var agua = _bd.CrearProducto("A1", 100, 20);
            var soda = _bd.CrearProducto("S1", 50, 20);
            var ana = _bd.CrearCliente("Ana", "Contado");

            using (var db = _bd.NuevoContexto())
            {
                ServicioPedidos.RegistrarAnonimo(db, _vendedor.Id, "Retiro", Lineas(agua, 2), "Efectivo");       // 200
                ServicioPedidos.Registrar(db, ana.Id, _vendedor.Id, "Envio", Lineas(soda, 3), "Transferencia");  // 150
                ServicioPedidos.Registrar(db, ana.Id, _vendedor.Id, "Envio", Lineas(agua, 1));                   // 100 sin pagar
            }

            using var lectura = _bd.NuevoContexto();
            var todo = ServicioVentas.Armar(lectura, DateTime.Today, DateTime.Today);
            Assert.Equal(3, todo.Cantidad);
            Assert.Equal(450, todo.Total);
            Assert.Equal(200, todo.Efectivo);
            Assert.Equal(150, todo.Transferencia);
            Assert.Equal(100, todo.SinCobrar);
            Assert.Equal(6, todo.Unidades);
            Assert.Equal(1, todo.VentasAnonimas);
            Assert.Equal(3, todo.Ventas.SelectMany(v => v.Productos).Where(p => p.ProductoId == agua.Id).Sum(p => p.Unidades));
            Assert.Equal(3, todo.Ventas.SelectMany(v => v.Productos).Where(p => p.ProductoId == soda.Id).Sum(p => p.Unidades));

            var conDos = new FilaVenta
            {
                Productos = new List<ProductoVendido>
                {
                    new ProductoVendido { Producto = "Agua", Unidades = 2, PrecioUnitario = 100, Importe = 200 },
                    new ProductoVendido { Producto = "Soda", Unidades = 1, PrecioUnitario = 50, Importe = 50 }
                }
            };
            Assert.Equal("2 × Agua y 1 más ▾", conDos.ProductosResumen);
            Assert.Equal("2 × Agua, 1 × Soda", conDos.ProductosTexto);
            var lineaAgua = todo.Ventas.SelectMany(v => v.Productos).First(p => p.ProductoId == agua.Id);
            Assert.Equal(100, lineaAgua.PrecioUnitario);

            var anonimas = ServicioVentas.Armar(lectura, DateTime.Today, DateTime.Today, ServicioVentas.NoRegistrados);
            var venta = Assert.Single(anonimas.Ventas);
            Assert.Equal("ANON-000001", venta.Codigo);
            Assert.Equal("Efectivo", venta.PagoTexto);

            // Se puede buscar por el código
            Assert.Single(ServicioVentas.Armar(lectura, DateTime.Today, DateTime.Today, busqueda: "ANON-000001").Ventas);
            Assert.Equal(2, ServicioVentas.Armar(lectura, DateTime.Today, DateTime.Today, ServicioVentas.Registrados).Ventas.Count);
        }
    }
}
