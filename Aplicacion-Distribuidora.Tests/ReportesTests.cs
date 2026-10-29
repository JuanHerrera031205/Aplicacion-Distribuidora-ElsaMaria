using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Aplicacion_Distribuidora.Views;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    [Collection("BaseDeDatos")]
    public class ReportesTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public ReportesTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private Pedido CrearPedido(Cliente cliente, Vendedor vendedor, Producto producto)
        {
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 1);
            using var db = _bd.NuevoContexto();
            return ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles);
        }

        [Fact]
        public void MuestraElMetodoDePagoDeCadaPedido()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 50);

            var efectivo = CrearPedido(cliente, vendedor, producto);
            var transferencia = CrearPedido(cliente, vendedor, producto);
            var pendiente = CrearPedido(cliente, vendedor, producto);
            var cancelado = CrearPedido(cliente, vendedor, producto);
            var devuelto = CrearPedido(cliente, vendedor, producto);
            var parcial = CrearPedido(cliente, vendedor, producto);
            var dosPagos = CrearPedido(cliente, vendedor, producto);

            using (var db = _bd.NuevoContexto())
            {
                ServicioPagos.Registrar(db, efectivo.Id, "Efectivo");
                ServicioPagos.Registrar(db, transferencia.Id, "Transferencia");
                ServicioPedidos.Cancelar(db, cancelado.Id);
                ServicioPagos.Registrar(db, devuelto.Id, "Efectivo");
                ServicioPedidos.Cancelar(db, devuelto.Id);              // pagado y cancelado: el pago se anula
                ServicioPagos.Registrar(db, parcial.Id, "Efectivo", 30);
                ServicioPagos.Registrar(db, dosPagos.Id, "Efectivo", 30);
                ServicioPagos.Registrar(db, dosPagos.Id, "Transferencia");
            }

            using var verificar = _bd.NuevoContexto();
            var filas = ReportesView.ArmarFilas(verificar, verificar.Pedidos).ToDictionary(f => f.Id);

            Assert.Equal(7, filas.Count);
            Assert.Equal("Efectivo", filas[efectivo.Id].MetodoPago);
            Assert.Equal("Transferencia", filas[transferencia.Id].MetodoPago);
            Assert.Equal("Sin pagar", filas[pendiente.Id].MetodoPago);
            Assert.Equal("-", filas[cancelado.Id].MetodoPago);
            Assert.Equal("Devuelto", filas[devuelto.Id].MetodoPago);
            Assert.Equal("Efectivo (parcial)", filas[parcial.Id].MetodoPago);
            Assert.Equal("Efectivo + Transferencia", filas[dosPagos.Id].MetodoPago);
            Assert.Equal(30, filas[parcial.Id].Cobrado);

            // El resto de las columnas sigue llegando igual que antes
            var fila = filas[efectivo.Id];
            Assert.Equal("Ana", fila.Cliente.Nombre);
            Assert.Equal("Contado", fila.FormaDePago);
            Assert.Equal(100, fila.Total);
        }

        // Una venta se confirma recién cuando se cobra: los pedidos pendientes de pago (incluida la deuda
        // en cuenta corriente) van a "pendiente de cobro", y los cancelados no suman en ningún lado
        [Fact]
        public void TotalDeVentas_SoloSumaLosPedidosCobrados()
        {
            var vendedor = _bd.CrearVendedor("v");
            var contado = _bd.CrearCliente("Ana", "Contado");
            var cuentaCorriente = _bd.CrearCliente("Luis", "CuentaCorriente");
            var producto = _bd.CrearProducto("A1", 100, 50);
            var cobrado = CrearPedido(contado, vendedor, producto);
            var sinCobrar = CrearPedido(contado, vendedor, producto);
            var deuda = CrearPedido(cuentaCorriente, vendedor, producto);
            var aCancelar = CrearPedido(contado, vendedor, producto);
            var parcial = CrearPedido(contado, vendedor, producto);

            using (var db = _bd.NuevoContexto())
            {
                var filas = ReportesView.ArmarFilas(db, db.Pedidos);
                Assert.Equal(0, ReportesView.TotalVentas(filas));   // todavía no se cobró nada
                Assert.Equal(500, ReportesView.SinCobrar(filas));
            }

            using (var db = _bd.NuevoContexto())
            {
                ServicioPagos.Registrar(db, cobrado.Id, "Efectivo");
                ServicioPedidos.Cancelar(db, aCancelar.Id);
                ServicioPagos.Registrar(db, parcial.Id, "Efectivo", 40);   // pagó una parte: todavía no es venta
            }

            using (var verificar = _bd.NuevoContexto())
            {
                var filas = ReportesView.ArmarFilas(verificar, verificar.Pedidos);
                Assert.Equal(100, ReportesView.TotalVentas(filas));       // solo el cobrado del todo
                Assert.Equal(260, ReportesView.SinCobrar(filas));         // sinCobrar + deuda + lo que falta del parcial
                Assert.Equal(40, ReportesView.ACuenta(filas));
                Assert.Equal(5, filas.Count);   // el cancelado se sigue viendo en la tabla
            }

            // Al saldar la deuda de cuenta corriente, recién ahí suma a las ventas
            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, deuda.Id, "Transferencia");

            using var final = _bd.NuevoContexto();
            var filasFinales = ReportesView.ArmarFilas(final, final.Pedidos);
            Assert.Equal(200, ReportesView.TotalVentas(filasFinales));
            Assert.Equal(160, ReportesView.SinCobrar(filasFinales));
        }

        [Fact]
        public void RespetaLosFiltrosYElOrdenPorFecha()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 50);
            var primero = CrearPedido(cliente, vendedor, producto);
            var segundo = CrearPedido(cliente, vendedor, producto);

            using var db = _bd.NuevoContexto();
            var todas = ReportesView.ArmarFilas(db, db.Pedidos);
            Assert.Equal(new[] { segundo.Id, primero.Id }, todas.Select(f => f.Id));

            var filtradas = ReportesView.ArmarFilas(db, db.Pedidos.Where(p => p.Id == primero.Id));
            Assert.Equal(primero.Id, Assert.Single(filtradas).Id);
        }

        // "Hasta" incluye todo ese día (hasta las 23:59) pero no el día siguiente, ni siquiera a las 00:00
        [Fact]
        public void FiltroHasta_IncluyeTodoElDiaPeroNoElSiguiente()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 50);
            var finDelDia = CrearPedido(cliente, vendedor, producto);
            var medianoche = CrearPedido(cliente, vendedor, producto);

            var dia = new DateTime(2026, 3, 10);
            using (var db = _bd.NuevoContexto())
            {
                db.Pedidos.Find(finDelDia.Id).Fecha = dia.AddHours(23).AddMinutes(59);
                db.Pedidos.Find(medianoche.Id).Fecha = dia.AddDays(1);
                db.SaveChanges();
            }

            using var verificar = _bd.NuevoContexto();
            var ids = ReportesView.Filtrar(verificar, verificar.Pedidos, dia, dia.AddHours(15), "Todos", "Todos")
                .Select(p => p.Id).ToList();
            Assert.Equal(new[] { finDelDia.Id }, ids);
        }

        // El estado de entrega y el pago se filtran por separado: un pedido entregado puede estar pagado o no
        [Fact]
        public void FiltroDePago_EsIndependienteDelEstado()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 50);
            var pagado = CrearPedido(cliente, vendedor, producto);
            var sinPagar = CrearPedido(cliente, vendedor, producto);
            var cancelado = CrearPedido(cliente, vendedor, producto);
            var parcial = CrearPedido(cliente, vendedor, producto);

            using (var db = _bd.NuevoContexto())
            {
                ServicioPagos.Registrar(db, pagado.Id, "Efectivo");
                ServicioPedidos.Cancelar(db, cancelado.Id);
                ServicioPagos.Registrar(db, parcial.Id, "Efectivo", 10);
                db.Pedidos.Find(pagado.Id).Estado = "EnPreparacion";
                db.Pedidos.Find(sinPagar.Id).Estado = "EnPreparacion";
                db.SaveChanges();
            }

            using var verificar = _bd.NuevoContexto();
            List<int> Ids(string estado, string pago) =>
                ReportesView.Filtrar(verificar, verificar.Pedidos, null, null, estado, pago)
                    .Select(p => p.Id).OrderBy(id => id).ToList();

            Assert.Equal(new[] { pagado.Id }, Ids("Todos", "Pagados"));
            Assert.Equal(new[] { sinPagar.Id, parcial.Id }, Ids("Todos", "SinPagar"));   // el cancelado no se cobra
            Assert.Equal(new[] { pagado.Id, sinPagar.Id }, Ids("EnPreparacion", "Todos"));
            Assert.Equal(new[] { pagado.Id }, Ids("EnPreparacion", "Pagados"));
        }

        // Reportes y Cuentas corrientes calculan la deuda igual: un saldo a favor no resta la deuda de otro cliente
        [Fact]
        public void DeudaTotal_SoloSumaSaldosPositivosDeCuentaCorriente()
        {
            var clientes = new[]
            {
                new Cliente { FormaDePago = "CuentaCorriente", Saldo = 300 },
                new Cliente { FormaDePago = "CuentaCorriente", Saldo = -50 },
                new Cliente { FormaDePago = "Contado", Saldo = 100 }
            };
            Assert.Equal(300, ServicioClientes.DeudaTotal(clientes));
        }
    }

    public class TextoPantallaTests
    {
        [Theory]
        [InlineData("CuentaCorriente", "Cuenta corriente")]
        [InlineData("EnPreparacion", "En preparación")]
        [InlineData("EnDistribucion", "En distribución")]
        [InlineData("Envio", "Envío")]
        [InlineData("Contado", "Contado")]
        [InlineData(null, null)]
        public void Mostrar_TraduceLosValoresGuardados(string guardado, string esperado)
        {
            Assert.Equal(esperado, TextoPantalla.Mostrar(guardado));
        }

        [Theory]
        [InlineData("juan perez", true)]       // varias palabras, sin tildes
        [InlineData("PÉREZ Juan", true)]       // en cualquier orden y con mayúsculas
        [InlineData("3512", true)]             // parte del DNI
        [InlineData("juan gomez", false)]      // todas las palabras tienen que aparecer
        [InlineData("", true)]                 // sin búsqueda se muestra todo
        public void Coincide_BuscaCadaPalabraEnLosCampos(string busqueda, bool esperado)
        {
            Assert.Equal(esperado, TextoPantalla.Coincide(busqueda, "Juan", "Pérez", "35123456"));
        }

        [Theory]
        [InlineData("15", true)]
        [InlineData("#15", true)]
        [InlineData("15 ana", true)]
        [InlineData("16", false)]
        [InlineData("1", false)]               // el número tiene que ser exacto
        public void CoincidePedido_AceptaElNumeroDePedido(string busqueda, bool esperado)
        {
            Assert.Equal(esperado, TextoPantalla.CoincidePedido(busqueda, 15, "Ana López"));
        }
    }

    public class NombreCompletoTests
    {
        [Fact]
        public void ProductoYClienteSeMuestranSinAmbiguedad()
        {
            Assert.Equal("Agua 500ml - Villavicencio", new Producto { Nombre = "Agua 500ml", Marca = "Villavicencio" }.NombreCompleto);
            Assert.Equal("Juan Pérez", new Cliente { Nombre = "Juan", Apellido = "Pérez" }.NombreCompleto);
        }
    }
}
