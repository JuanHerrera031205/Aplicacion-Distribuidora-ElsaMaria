using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    [Collection("BaseDeDatos")]
    public class ServicioPagosTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public ServicioPagosTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        // Registra un pedido de 3 x $100 = $300 (el tipo, contado o cuenta corriente, es el del cliente)
        private Pedido CrearPedido(Cliente cliente)
        {
            var vendedor = _bd.CrearVendedor("v" + Guid.NewGuid().ToString("N")[..6]);
            var producto = _bd.CrearProducto("P" + Guid.NewGuid().ToString("N")[..6], 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 3);

            using var db = _bd.NuevoContexto();
            return ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles);
        }

        [Fact]
        public void PagarPedidoEnCuentaCorriente_CancelaLaDeuda()
        {
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var pedido = CrearPedido(cliente);

            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedido.Id, "Efectivo");

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(0, verificar.Clientes.Find(cliente.Id).Saldo);
            var pago = verificar.Pagos.Single();
            Assert.Equal(300, pago.Importe);
            Assert.Equal("Efectivo", pago.MetodoPago);
        }

        // Problema 5: pagar un pedido de contado no debe dejar el saldo negativo.
        // Pasa con un cliente que era de contado y después se cambió a cuenta corriente.
        [Fact]
        public void PagarPedidoDeContadoDeClienteConCuentaCorriente_NoTocaElSaldo()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var pedidoContado = CrearPedido(cliente);                       // de cuando era de contado
            using (var db = _bd.NuevoContexto())
                ServicioClientes.Modificar(db, cliente.Id, ModificarEliminarClienteTests.Datos(tipo: "CuentaCorriente"));
            CrearPedido(cliente);                                           // ya en cuenta corriente: deuda 300

            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedidoContado.Id, "Transferencia");

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(300, verificar.Clientes.Find(cliente.Id).Saldo);
        }

        // Problema 6: pagar no debe borrar el estado de entrega
        [Fact]
        public void Pagar_NoCambiaElEstadoDeEntrega()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var pedido = CrearPedido(cliente);

            using (var db = _bd.NuevoContexto())
            {
                db.Pedidos.Find(pedido.Id).Estado = "EnDistribucion";
                db.SaveChanges();
            }

            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedido.Id, "Efectivo");

            using var verificar = _bd.NuevoContexto();
            var guardado = verificar.Pedidos.Find(pedido.Id);
            Assert.Equal("EnDistribucion", guardado.Estado);
            Assert.True(ServicioPagos.EstaPagado(verificar, guardado));
        }

        [Fact]
        public void PedidoSinPago_NoFiguraComoPagado()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var pedido = CrearPedido(cliente);

            using var db = _bd.NuevoContexto();
            Assert.False(ServicioPagos.EstaPagado(db, db.Pedidos.Find(pedido.Id)));
        }

        [Fact]
        public void PagarDosVeces_SeRechazaYNoDescuentaDosVeces()
        {
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var pedido = CrearPedido(cliente);

            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedido.Id, "Efectivo");

            using (var db = _bd.NuevoContexto())
                Assert.Throws<InvalidOperationException>(() => ServicioPagos.Registrar(db, pedido.Id, "Efectivo"));

            using var verificar = _bd.NuevoContexto();
            Assert.Single(verificar.Pagos);
            Assert.Equal(0, verificar.Clientes.Find(cliente.Id).Saldo);
        }

        [Fact]
        public void PedidoCancelado_NoSePuedePagar()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var pedido = CrearPedido(cliente);

            using (var db = _bd.NuevoContexto())
            {
                db.Pedidos.Find(pedido.Id).Estado = "Cancelado";
                db.SaveChanges();
            }

            using (var db = _bd.NuevoContexto())
                Assert.Throws<InvalidOperationException>(() => ServicioPagos.Registrar(db, pedido.Id, "Efectivo"));

            using var verificar = _bd.NuevoContexto();
            Assert.Empty(verificar.Pagos);
        }

        // Pagos parciales: el pedido queda pagado recién cuando la suma de los pagos llega al total
        [Fact]
        public void PagosParciales_CompletanElPedido()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var pedido = CrearPedido(cliente);
            decimal total = pedido.Total;

            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedido.Id, "Efectivo", total - 40);

            using (var db = _bd.NuevoContexto())
            {
                Assert.False(ServicioPagos.EstaPagado(db, db.Pedidos.Find(pedido.Id)));
                Assert.Equal(40, ServicioPagos.Deuda(db, "Contado"));
                Assert.Equal("Parcial", ServicioPagos.TextoPagoCorto(ServicioPagos.Cobrado(db, pedido.Id), total));
            }

            // No se puede pagar más de lo que falta
            using (var db = _bd.NuevoContexto())
                Assert.Throws<InvalidOperationException>(() => ServicioPagos.Registrar(db, pedido.Id, "Efectivo", 41));

            // Sin importe se cobra todo lo que falta
            using (var db = _bd.NuevoContexto())
                Assert.Equal(40, ServicioPagos.Registrar(db, pedido.Id, "Transferencia").Importe);

            using var verificar = _bd.NuevoContexto();
            Assert.True(ServicioPagos.EstaPagado(verificar, verificar.Pedidos.Find(pedido.Id)));
            Assert.Equal(2, verificar.Pagos.Count(pg => pg.PedidoId == pedido.Id));
            Assert.Equal(0, ServicioPagos.Deuda(verificar, "Contado"));
        }

        // El saldo de cuenta corriente baja con cada pago parcial
        [Fact]
        public void PagoParcial_DeCuentaCorriente_BajaElSaldo()
        {
            var cliente = _bd.CrearCliente("Luis", "CuentaCorriente");
            var pedido = CrearPedido(cliente);

            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedido.Id, "Efectivo", 30);

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(pedido.Total - 30, verificar.Clientes.Find(cliente.Id).Saldo);
        }

        [Fact]
        public void PedidoInexistente_SeRechaza()
        {
            using var db = _bd.NuevoContexto();
            Assert.Throws<InvalidOperationException>(() => ServicioPagos.Registrar(db, 999999, "Efectivo"));
        }

        // La lista de la pantalla Registrar pago: ni pagados ni cancelados
        [Fact]
        public void PendientesDePago_NoIncluyePagadosNiCancelados()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var pendiente = CrearPedido(cliente);
            var pagado = CrearPedido(cliente);
            var cancelado = CrearPedido(cliente);
            var parcial = CrearPedido(cliente);

            using (var db = _bd.NuevoContexto())
            {
                ServicioPagos.Registrar(db, pagado.Id, "Efectivo");
                ServicioPedidos.Cancelar(db, cancelado.Id);
                ServicioPagos.Registrar(db, parcial.Id, "Efectivo", 10);   // pagó una parte: sigue pendiente
            }

            using var verificar = _bd.NuevoContexto();
            var ids = ServicioPagos.PendientesDePago(verificar).Select(p => p.Id).OrderBy(id => id).ToList();
            Assert.Equal(new[] { pendiente.Id, parcial.Id }, ids);
        }

        // El filtro "Pagados" de Reportes usa esta misma consulta: se verifica que MySQL la acepte
        [Fact]
        public void ConsultaDePedidosPagados_FuncionaEnMySql()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var pagado = CrearPedido(cliente);
            CrearPedido(cliente);

            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pagado.Id, "Efectivo");

            using var verificar = _bd.NuevoContexto();
            var ids = verificar.Pedidos
                .Where(ServicioPagos.Pagados(verificar))
                .Select(p => p.Id)
                .ToList();
            Assert.Equal(new[] { pagado.Id }, ids);
        }
    }
}
