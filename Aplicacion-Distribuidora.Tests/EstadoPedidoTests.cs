using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    public class RecorridoDeEstadosTests
    {
        [Theory]
        [InlineData("Registrado", "Envio", "EnPreparacion")]
        [InlineData("EnPreparacion", "Envio", "EnDistribucion")]
        [InlineData("EnDistribucion", "Envio", "Entregado")]
        [InlineData("Registrado", "Retiro", "EnPreparacion")]
        [InlineData("EnPreparacion", "Retiro", "Entregado")]   // el retiro no pasa por distribución
        [InlineData("Entregado", "Envio", null)]
        [InlineData("Cancelado", "Envio", null)]
        public void SiguienteEstado(string estado, string tipoEntrega, string esperado)
        {
            Assert.Equal(esperado, ServicioPedidos.SiguienteEstado(estado, tipoEntrega));
        }

        [Theory]
        [InlineData("Registrado", true)]
        [InlineData("EnPreparacion", true)]
        [InlineData("EnDistribucion", true)]
        [InlineData("Entregado", false)]
        [InlineData("Cancelado", false)]
        public void SePuedeCancelar(string estado, bool esperado)
        {
            Assert.Equal(esperado, ServicioPedidos.SePuedeCancelar(estado));
        }

        [Theory]
        [InlineData("EnPreparacion", "En preparación")]
        [InlineData("EnDistribucion", "En distribución")]
        [InlineData("Registrado", "Registrado")]
        public void NombreEstado(string estado, string esperado)
        {
            Assert.Equal(esperado, ServicioPedidos.NombreEstado(estado));
        }
    }

    [Collection("BaseDeDatos")]
    public class CambiosDeEstadoTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public CambiosDeEstadoTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        // Registra un pedido de 3 x $100 = $300 y deja el producto con stock 7
        private (Pedido pedido, Cliente cliente, Producto producto) CrearPedido(
            string tipoDeCliente, string tipoEntrega = "Envio")
        {
            // Usuario y código distintos en cada llamada: la base no permite repetirlos
            string sufijo = Guid.NewGuid().ToString("N")[..6];
            var vendedor = _bd.CrearVendedor("v" + sufijo);
            var cliente = _bd.CrearCliente("Ana", tipoDeCliente);
            var producto = _bd.CrearProducto("A" + sufijo, 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 3);

            using var db = _bd.NuevoContexto();
            var pedido = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, tipoEntrega, detalles);
            return (pedido, cliente, producto);
        }

        private string EstadoGuardado(int pedidoId)
        {
            using var db = _bd.NuevoContexto();
            return db.Pedidos.Find(pedidoId).Estado;
        }

        [Fact]
        public void AvanzarRecorreTodosLosEstadosHastaEntregado()
        {
            var (pedido, _, _) = CrearPedido("Contado", "Envio");
            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedido.Id, "Efectivo");   // contado: se entrega una vez pagado

            foreach (var esperado in new[] { "EnPreparacion", "EnDistribucion", "Entregado" })
            {
                using (var db = _bd.NuevoContexto())
                    Assert.Equal(esperado, ServicioPedidos.AvanzarEstado(db, pedido.Id));
                Assert.Equal(esperado, EstadoGuardado(pedido.Id));
            }

            using (var db = _bd.NuevoContexto())
                Assert.Throws<InvalidOperationException>(() => ServicioPedidos.AvanzarEstado(db, pedido.Id));
            Assert.Equal("Entregado", EstadoGuardado(pedido.Id));
        }

        // Contado: no se puede entregar sin pago. Puede avanzar hasta el paso anterior a "Entregado".
        [Theory]
        [InlineData("Envio")]
        [InlineData("Retiro")]
        public void PedidoDeContado_NoSeEntregaHastaPagarlo(string tipoEntrega)
        {
            var (pedido, _, _) = CrearPedido("Contado", tipoEntrega);
            int pasosAntesDeEntregar = tipoEntrega == "Retiro" ? 1 : 2;
            for (int i = 0; i < pasosAntesDeEntregar; i++)
                using (var db = _bd.NuevoContexto())
                    ServicioPedidos.AvanzarEstado(db, pedido.Id);

            string antes = EstadoGuardado(pedido.Id);
            using (var db = _bd.NuevoContexto())
            {
                var error = Assert.Throws<InvalidOperationException>(() => ServicioPedidos.AvanzarEstado(db, pedido.Id));
                Assert.Contains("Registrá el pago", error.Message);
            }
            Assert.Equal(antes, EstadoGuardado(pedido.Id));

            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedido.Id, "Transferencia");
            using (var db = _bd.NuevoContexto())
                Assert.Equal("Entregado", ServicioPedidos.AvanzarEstado(db, pedido.Id));
        }

        // Cuenta corriente: se entrega aunque no esté pagado, porque el importe ya es deuda del cliente
        [Fact]
        public void PedidoDeCuentaCorriente_SeEntregaSinPagar()
        {
            var (pedido, _, _) = CrearPedido("CuentaCorriente", "Retiro");
            using (var db = _bd.NuevoContexto())
            {
                ServicioPedidos.AvanzarEstado(db, pedido.Id);
                Assert.Equal("Entregado", ServicioPedidos.AvanzarEstado(db, pedido.Id));
            }
        }

        [Fact]
        public void DeudaContado_SumaSoloPedidosDeContadoSinPagarNiCancelar()
        {
            var (sinPagar, _, _) = CrearPedido("Contado");      // $300
            var (pagado, _, _) = CrearPedido("Contado");
            var (cancelado, _, _) = CrearPedido("Contado");
            CrearPedido("CuentaCorriente");                     // va en la deuda de cuenta corriente, no acá

            using (var db = _bd.NuevoContexto())
            {
                ServicioPagos.Registrar(db, pagado.Id, "Efectivo");
                ServicioPedidos.Cancelar(db, cancelado.Id);
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(300, ServicioPagos.Deuda(verificar, "Contado"));
        }

        [Fact]
        public void Cancelar_DevuelveStockYQuitaLaDeuda()
        {
            var (pedido, cliente, producto) = CrearPedido("CuentaCorriente");

            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Cancelar(db, pedido.Id);

            using var verificar = _bd.NuevoContexto();
            Assert.Equal("Cancelado", verificar.Pedidos.Find(pedido.Id).Estado);
            Assert.Equal(10, verificar.Productos.Find(producto.Id).Stock);
            Assert.Equal(0, verificar.Clientes.Find(cliente.Id).Saldo);
        }

        [Fact]
        public void CancelarPedidoDeContado_NoTocaElSaldo()
        {
            var (pedido, cliente, producto) = CrearPedido("Contado");

            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Cancelar(db, pedido.Id);

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(10, verificar.Productos.Find(producto.Id).Stock);
            Assert.Equal(0, verificar.Clientes.Find(cliente.Id).Saldo);
        }

        // Un pedido pagado y sin entregar se puede cancelar: se anula el pago, se devuelve el stock
        // y se informa cuánto hay que reintegrarle al cliente (antes quedaba trabado sin salida)
        [Theory]
        [InlineData("Contado")]
        [InlineData("CuentaCorriente")]
        public void PedidoPagado_AlCancelarSeAnulaElPago(string tipoDeCliente)
        {
            var (pedido, cliente, producto) = CrearPedido(tipoDeCliente);
            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedido.Id, "Efectivo");

            using (var db = _bd.NuevoContexto())
            {
                Assert.Equal(300, ServicioPedidos.ImporteADevolver(db, pedido.Id));
                Assert.Equal(300, ServicioPedidos.Cancelar(db, pedido.Id));
            }

            Assert.Equal("Cancelado", EstadoGuardado(pedido.Id));
            using var verificar = _bd.NuevoContexto();
            // El pago no se borra: queda registrado como anulado, con la fecha de la devolución
            var pago = Assert.Single(verificar.Pagos.Where(pg => pg.PedidoId == pedido.Id));
            Assert.True(pago.Anulado);
            Assert.NotNull(pago.FechaAnulacion);
            Assert.Equal(10, verificar.Productos.Find(producto.Id).Stock);
            Assert.Equal(0, verificar.Clientes.Find(cliente.Id).Saldo);   // no queda deuda ni saldo a favor
        }

        [Fact]
        public void PedidoEntregado_NoSePuedeCancelar()
        {
            var (pedido, _, _) = CrearPedido("Contado", "Retiro");
            using (var db = _bd.NuevoContexto())
            {
                ServicioPagos.Registrar(db, pedido.Id, "Efectivo");   // contado: se entrega una vez pagado
                ServicioPedidos.AvanzarEstado(db, pedido.Id);
                ServicioPedidos.AvanzarEstado(db, pedido.Id);
            }
            Assert.Equal("Entregado", EstadoGuardado(pedido.Id));

            using (var db = _bd.NuevoContexto())
                Assert.Throws<InvalidOperationException>(() => ServicioPedidos.Cancelar(db, pedido.Id));
        }

        [Fact]
        public void CancelarDosVeces_NoDevuelveElStockDosVeces()
        {
            var (pedido, _, producto) = CrearPedido("Contado");

            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Cancelar(db, pedido.Id);
            using (var db = _bd.NuevoContexto())
                Assert.Throws<InvalidOperationException>(() => ServicioPedidos.Cancelar(db, pedido.Id));

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(10, verificar.Productos.Find(producto.Id).Stock);
        }

        // La lista de la pantalla usa esta consulta (nombre del cliente + si está pagado): se verifica en MySQL
        [Fact]
        public void ConsultaDeLaListaDePedidos_FuncionaEnMySql()
        {
            var (pedido, _, _) = CrearPedido("Contado");
            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedido.Id, "Efectivo");

            using var verificar = _bd.NuevoContexto();
            var fila = verificar.Pedidos
                .Select(p => new
                {
                    Cliente = p.Cliente.Nombre + " " + p.Cliente.Apellido,
                    Pagado = verificar.Pagos.Where(pg => pg.PedidoId == p.Id && !pg.Anulado).Sum(pg => pg.Importe) >= p.Total
                })
                .Single();

            Assert.Equal("Ana Prueba", fila.Cliente);
            Assert.True(fila.Pagado);
        }
    }
}
