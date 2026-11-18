using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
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

        private static RegistroVentas Hoy(AppDbContext db, string estado = ServicioVentas.Todos, string pago = ServicioVentas.Todos) =>
            ServicioVentas.Armar(db, DateTime.Today, DateTime.Today, estado: estado, pago: pago);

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
            var filas = Hoy(verificar).Ventas.ToDictionary(f => f.Id);

            Assert.Equal(7, filas.Count);
            Assert.Equal("Efectivo", filas[efectivo.Id].PagoTexto);
            Assert.Equal("Transferencia", filas[transferencia.Id].PagoTexto);
            Assert.Equal("Sin pagar", filas[pendiente.Id].PagoTexto);
            Assert.Equal("-", filas[cancelado.Id].PagoTexto);
            Assert.Equal("Devuelto", filas[devuelto.Id].PagoTexto);
            Assert.Equal("Efectivo (parcial)", filas[parcial.Id].PagoTexto);
            Assert.Equal("Efectivo + Transferencia", filas[dosPagos.Id].PagoTexto);
            Assert.Equal(30, filas[parcial.Id].Cobrado);

            var fila = filas[efectivo.Id];
            Assert.Equal("Ana Prueba", fila.Cliente);
            Assert.Equal("Contado", fila.TipoCliente);
            Assert.Equal(100, fila.Total);
        }

        // "Vendido" es todo lo que no se canceló (igual que en Ganancias), esté cobrado o no;
        // lo que falta cobrar (incluida la deuda en cuenta corriente) se muestra aparte
        [Fact]
        public void Vendido_SumaTodoLoNoCanceladoYLoQueFaltaCobrarVaAparte()
        {
            var vendedor = _bd.CrearVendedor("v");
            var contado = _bd.CrearCliente("Ana", "Contado");
            var cuentaCorriente = _bd.CrearCliente("Luis", "CuentaCorriente");
            var producto = _bd.CrearProducto("A1", 100, 50);
            var cobrado = CrearPedido(contado, vendedor, producto);
            CrearPedido(contado, vendedor, producto);
            var deuda = CrearPedido(cuentaCorriente, vendedor, producto);
            var aCancelar = CrearPedido(contado, vendedor, producto);
            var parcial = CrearPedido(contado, vendedor, producto);

            using (var db = _bd.NuevoContexto())
            {
                var registro = Hoy(db);
                Assert.Equal(500, registro.Total);
                Assert.Equal(500, registro.SinCobrar);   // todavía no se cobró nada
            }

            using (var db = _bd.NuevoContexto())
            {
                ServicioPagos.Registrar(db, cobrado.Id, "Efectivo");
                ServicioPedidos.Cancelar(db, aCancelar.Id);
                ServicioPagos.Registrar(db, parcial.Id, "Efectivo", 40);
            }

            using (var verificar = _bd.NuevoContexto())
            {
                var registro = Hoy(verificar);
                Assert.Equal(400, registro.Total);         // el cancelado no cuenta
                Assert.Equal(260, registro.SinCobrar);     // sin cobrar + deuda + lo que falta del parcial
                Assert.Equal(140, registro.Efectivo);
                Assert.Equal(4, registro.Cantidad);
                Assert.Equal(1, registro.Canceladas);
                Assert.Equal(5, registro.Ventas.Count);    // el cancelado se sigue viendo en la tabla
            }

            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, deuda.Id, "Transferencia");

            using var final = _bd.NuevoContexto();
            Assert.Equal(400, Hoy(final).Total);
            Assert.Equal(160, Hoy(final).SinCobrar);
        }

        [Fact]
        public void LasVentasMasNuevasVanPrimero()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 50);
            var primero = CrearPedido(cliente, vendedor, producto);
            var segundo = CrearPedido(cliente, vendedor, producto);

            using var db = _bd.NuevoContexto();
            Assert.Equal(new[] { segundo.Id, primero.Id }, Hoy(db).Ventas.Select(f => f.Id));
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
            var ids = ServicioVentas.Armar(verificar, dia, dia.AddHours(15)).Ventas.Select(v => v.Id).ToList();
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
                Hoy(verificar, estado, pago).Ventas.Select(v => v.Id).OrderBy(id => id).ToList();

            Assert.Equal(new[] { pagado.Id }, Ids("Todos", "Pagados"));
            Assert.Equal(new[] { sinPagar.Id, parcial.Id }, Ids("Todos", "SinPagar"));   // el cancelado no se cobra
            Assert.Equal(new[] { pagado.Id, sinPagar.Id }, Ids("EnPreparacion", "Todos"));
            Assert.Equal(new[] { pagado.Id }, Ids("EnPreparacion", "Pagados"));
            Assert.Equal(new[] { cancelado.Id }, Ids("Cancelado", "Todos"));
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
