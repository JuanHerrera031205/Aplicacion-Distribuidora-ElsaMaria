using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Revisión de los importes: el formato y que las cuentas de todas las pantallas coincidan entre sí
    [Collection("BaseDeDatos")]
    public class ImportesTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public ImportesTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        // ---------- Formato ----------

        [Fact]
        public void ElFormatoEsArgentinoEnElCodigoYEnLasTablas()
        {
            Assert.Equal("es-AR", System.Globalization.CultureInfo.CurrentCulture.Name);
            string esperado = $"{1234567.5m:C}";
            Assert.Contains("1.234.567,50", esperado);
            Assert.StartsWith("$", esperado);

            // Lo que muestra una tabla (StringFormat de WPF) es igual a lo que arma el código
            string enPantalla = null;
            var hilo = new Thread(() =>
            {
                ProteccionDatosReales.CrearApp();
                var texto = new TextBlock { DataContext = 1234567.5m };
                texto.SetBinding(TextBlock.TextProperty, new Binding { StringFormat = "{0:C}" });
                var fecha = new TextBlock { DataContext = new DateTime(2026, 11, 18) };
                fecha.SetBinding(TextBlock.TextProperty, new Binding { StringFormat = "{0:d}" });
                var panel = new StackPanel();
                panel.Children.Add(texto);
                panel.Children.Add(fecha);
                panel.Measure(new Size(500, 500));
                enPantalla = texto.Text + "|" + fecha.Text;
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            Assert.Equal(esperado + "|18/11/2026", enPantalla);
        }

        // ---------- Centavos ----------

        [Fact]
        public void LosImportesVanConCentavosComoMaximo()
        {
            var lista = new List<IngresoProductoTemp>();
            Assert.Contains("2 decimales", Assert.Throws<InvalidOperationException>(() => ServicioProductos.AgregarALista(lista,
                new IngresoProductoTemp { Nombre = "Agua", Marca = "M", Categoria = "Agua", Precio = 10.555m, Cantidad = 1 })).Message);
            Assert.Contains("2 decimales", Assert.Throws<InvalidOperationException>(() => ServicioProductos.AgregarALista(lista,
                new IngresoProductoTemp { Nombre = "Agua", Marca = "M", Categoria = "Agua", Precio = 10, Costo = 3.333m, Cantidad = 1 })).Message);
            ServicioProductos.AgregarALista(lista,
                new IngresoProductoTemp { Nombre = "Agua", Marca = "M", Categoria = "Agua", Precio = 10.55m, Costo = 3.33m, Cantidad = 1 });

            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            int pedido = Vender(cliente, vendedor, (producto, 1));
            using var db = _bd.NuevoContexto();
            Assert.Contains("2 decimales", Assert.Throws<InvalidOperationException>(
                () => ServicioPagos.Registrar(db, pedido, "Efectivo", 10.555m)).Message);
            Assert.Equal(10.55m, ServicioPagos.Registrar(db, pedido, "Efectivo", 10.55m).Importe);
        }

        // Un total viejo con más de 2 decimales se salda pagando lo que se ve en pantalla
        [Fact]
        public void UnTotalViejoConMasDecimalesSeSaldaConLoQueSeVe()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            int pedido = Vender(cliente, vendedor, (producto, 1));
            using (var db = _bd.NuevoContexto())
            {
                db.Pedidos.Find(pedido).Total = 99.999m;
                db.SaveChanges();
            }

            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedido, "Efectivo", 100.00m);

            using var verificar = _bd.NuevoContexto();
            Assert.True(ServicioPagos.EstaPagado(verificar, verificar.Pedidos.Find(pedido)));
        }

        // ---------- Compras ----------

        // El mismo producto comprado a dos costos distintos: cada parte con su costo, y el total es la suma
        [Fact]
        public void Compra_MismoProductoADosCostos_ElTotalSumaCadaParteConSuCosto()
        {
            var lista = new List<IngresoProductoTemp>();
            ServicioProductos.AgregarALista(lista,
                new IngresoProductoTemp { Nombre = "Agua", Marca = "M", Categoria = "Agua", Precio = 500, Costo = 100, Cantidad = 10 });
            ServicioProductos.AgregarALista(lista,
                new IngresoProductoTemp { Nombre = "agua", Marca = "m", Categoria = "Agua", Precio = 550, Costo = 120, Cantidad = 5 });
            ServicioProductos.AgregarALista(lista,
                new IngresoProductoTemp { Nombre = "Agua", Marca = "M", Categoria = "Agua", Precio = 550, Costo = 100, Cantidad = 2 });

            Assert.Equal(2, lista.Count);
            Assert.Equal(12 * 100 + 5 * 120, lista.Sum(l => l.Subtotal));
            Assert.All(lista, l => Assert.Equal(550, l.Precio));   // el precio de venta es uno solo

            using (var db = _bd.NuevoContexto())
                ServicioProductos.RegistrarIngreso(db, lista);

            using var verificar = _bd.NuevoContexto();
            var compra = verificar.Compras.Include(c => c.Detalles).Single();
            Assert.Equal(1800, compra.Total);
            Assert.Equal(compra.Total, compra.Detalles.Sum(d => d.Subtotal));
            var agua = verificar.Productos.Single();
            Assert.Equal(17, agua.Stock);
            Assert.Equal(550, agua.Precio);
        }

        // ---------- Pedidos ----------

        // El total del pedido sale de cantidad × precio, aunque la pantalla mande otro subtotal
        [Fact]
        public void ElTotalDelPedidoEsCantidadPorPrecio()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 150, 10);
            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, producto, 3);
            lineas[0].Subtotal = 1;   // un subtotal que no coincide

            using var db = _bd.NuevoContexto();
            var pedido = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", lineas);
            Assert.Equal(450, pedido.Total);
        }

        // ---------- Todas las pantallas dicen lo mismo ----------

        // Un día con ventas de todo tipo: contado y cuenta corriente, precio mayorista, pagos en partes,
        // un pedido modificado con devolución, uno cancelado y el pago de una deuda de otro día.
        // Los importes que representan lo mismo tienen que dar igual en todas las pantallas.
        [Fact]
        public void UnDiaCompleto_LosImportesCoincidenEnTodasLasPantallas()
        {
            var vendedor = _bd.CrearVendedor("v");
            var ana = _bd.CrearCliente("Ana", "Contado");
            var luis = _bd.CrearCliente("Luis", "CuentaCorriente");
            var mayorista = _bd.CrearCliente("Kiosco", "Contado");
            var agua = _bd.CrearProducto("A1", 100, 100);
            var soda = _bd.CrearProducto("S1", 250, 100);
            using (var db = _bd.NuevoContexto())
            {
                db.Clientes.Find(mayorista.Id).ListaPrecios = ListasPrecios.Mayorista;
                var p = db.Productos.Find(agua.Id);
                p.PrecioMayorista = 80; p.CantidadMayorista = 6; p.Costo = 50;
                db.Productos.Find(soda.Id).Costo = 150;
                db.SaveChanges();
            }
            agua = Leer(agua.Id);
            soda = Leer(soda.Id);

            // Un pedido de ayer que se paga hoy (cuenta como cobrado hoy, no como vendido hoy)
            int deAyer = Vender(ana, vendedor, (agua, 2));
            using (var db = _bd.NuevoContexto())
            {
                db.Pedidos.Find(deAyer).Fecha = DateTime.Today.AddDays(-1).AddHours(10);
                db.SaveChanges();
            }

            int contado = Vender(ana, vendedor, (agua, 3), (soda, 2));                           // 300 + 500 = 800
            int porCantidad = Vender(ana, vendedor, (agua, 6));                                  // 6 × 80 = 480 (mayorista por cantidad)
            int cuentaCorriente = Vender(luis, vendedor, (soda, 4));                             // 1000, sin pagar
            int kiosco = Vender(mayorista, vendedor, (agua, 2), true);                           // 2 × 80 = 160
            int aModificar = Vender(ana, vendedor, (agua, 10));                                  // 10 × 80 = 800 → baja a 4 × 80 = 320 (conserva su precio)
            int cancelado = Vender(ana, vendedor, (soda, 1));                                    // 250, se paga y se cancela

            using (var db = _bd.NuevoContexto())
            {
                ServicioPagos.Registrar(db, deAyer, "Efectivo");                    // 200
                ServicioPagos.Registrar(db, contado, "Efectivo", 300);
                ServicioPagos.Registrar(db, contado, "Transferencia", 500);         // pagado
                ServicioPagos.Registrar(db, porCantidad, "Transferencia", 100);     // parcial: faltan 380
                ServicioPagos.Registrar(db, cuentaCorriente, "Efectivo", 250);      // a cuenta: faltan 750
                ServicioPagos.Registrar(db, kiosco, "Efectivo");                    // 160
                ServicioPagos.Registrar(db, aModificar, "Efectivo");                // 800
                ServicioPagos.Registrar(db, cancelado, "Transferencia");            // 250
                ServicioPedidos.Cancelar(db, cancelado);                            // se devuelven 250
            }
            using (var db = _bd.NuevoContexto())
            {
                var pedido = db.Pedidos.Include(p => p.Detalles).ThenInclude(d => d.Producto).Single(p => p.Id == aModificar);
                var lineas = ServicioPedidos.LineasDelPedido(pedido);
                ServicioPedidos.CambiarCantidad(lineas, agua.Id, 4, disponible: 100);
                var resultado = ServicioPedidos.Modificar(db, aModificar, "Retiro", lineas);
                Assert.Equal(800 - 4 * 80, resultado.ADevolver);   // conserva el precio al que se vendió (80)
            }

            using var verificar = _bd.NuevoContexto();
            var hoy = DateTime.Today;

            // Vendido hoy: 800 + 480 + 1000 + 160 + 320 (el modificado) = 2760; el cancelado y el de ayer no cuentan
            const decimal vendido = 800 + 480 + 1000 + 160 + 320;
            var reporte = ServicioVentas.Armar(verificar, hoy, hoy);
            var ganancias = ServicioRentabilidad.Calcular(verificar, hoy, hoy);
            var inicio = ServicioInicio.Armar(verificar, hoy);
            Assert.Equal(vendido, reporte.Total);
            Assert.Equal(vendido, ganancias.Ventas);
            Assert.Equal(vendido, inicio.VentasHoy);
            Assert.Equal(vendido, inicio.Ventas.Single(v => v.EsHoy).Importe);
            Assert.Equal(200, inicio.VentasAyer);   // el de ayer (2 × 100) se vendió ayer
            Assert.Equal(5, reporte.Cantidad);
            Assert.Equal(1, reporte.Canceladas);

            // Costo y ganancia: agua 3+6+2+4 = 15 u. × 50, soda 2+4 = 6 u. × 150
            Assert.Equal(15 * 50 + 6 * 150, ganancias.Costo);
            Assert.Equal(vendido - (15 * 50 + 6 * 150), ganancias.Ganancia);

            // Falta cobrar de lo vendido hoy: 380 (parcial) + 750 (cuenta corriente)
            Assert.Equal(380 + 750, reporte.SinCobrar);
            // Cobrado de esas ventas: lo vendido menos lo que falta
            Assert.Equal(vendido - reporte.SinCobrar, reporte.Efectivo + reporte.Transferencia);

            // Plata que entró hoy: todos los pagos de hoy (incluido el de ayer) menos lo devuelto hoy
            //   efectivo: 200 + 300 + 250 + 160 + 800 − 480 (devolución del modificado) = 1230
            //   transferencia: 500 + 100 + 250 − 250 (devolución del cancelado) = 600
            Assert.Equal(1230, inicio.EfectivoHoy);
            Assert.Equal(600, inicio.TransferenciaHoy);
            Assert.Equal(1830, inicio.CobradoHoy);

            // Deudas: lo mismo en Clientes, en la ficha, en el saldo de cuenta corriente y en el comprobante
            var deudas = ServicioPagos.DeudaPorCliente(verificar);
            Assert.Equal(380, deudas[ana.Id]);
            Assert.Equal(750, deudas[luis.Id]);
            Assert.False(deudas.ContainsKey(mayorista.Id));
            Assert.Equal(380, FichaCliente.Armar(verificar, ana.Id).Debe);
            Assert.Equal(750, FichaCliente.Armar(verificar, luis.Id).Debe);
            Assert.Equal(750, verificar.Clientes.Find(luis.Id).Saldo);
            Assert.Equal(750, ServicioPagos.Deuda(verificar, "CuentaCorriente"));
            Assert.Equal(380, ServicioPagos.Deuda(verificar, "Contado"));
            Assert.Equal(380 + 750, inicio.DeudaTotal);
            Assert.Equal(380, ServicioDocumentos.Comprobante(verificar, porCantidad).Falta);
            Assert.Equal(0, ServicioDocumentos.Comprobante(verificar, aModificar).Falta);

            // Cada pedido: su total es la suma de sus líneas
            foreach (var pedido in verificar.Pedidos.Include(p => p.Detalles).ToList())
                Assert.Equal(pedido.Total, pedido.Detalles.Sum(d => d.Cantidad * d.PrecioUnitario));
        }

        private Producto Leer(int id)
        {
            using var db = _bd.NuevoContexto();
            return db.Productos.Find(id);
        }

        private int Vender(Cliente cliente, Vendedor vendedor, params (Producto Producto, int Cantidad)[] lineas) =>
            Vender(cliente, vendedor, lineas, false);

        private int Vender(Cliente cliente, Vendedor vendedor, (Producto Producto, int Cantidad) linea, bool mayorista) =>
            Vender(cliente, vendedor, new[] { linea }, mayorista);

        private int Vender(Cliente cliente, Vendedor vendedor, (Producto Producto, int Cantidad)[] lineas, bool mayorista)
        {
            var detalles = new List<DetallePedidoTemp>();
            foreach (var (producto, cantidad) in lineas)
                ServicioPedidos.AgregarProducto(detalles, producto, cantidad, clienteMayorista: mayorista);
            using var db = _bd.NuevoContexto();
            return ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles).Id;
        }
    }
}
