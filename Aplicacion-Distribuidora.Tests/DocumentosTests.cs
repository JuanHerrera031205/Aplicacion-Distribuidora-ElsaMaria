using System.Windows.Documents;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Aplicacion_Distribuidora.Views;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Comprobante del pedido, hoja de reparto y caja impresa
    [Collection("BaseDeDatos")]
    public class DocumentosTests
    {
        private readonly BaseDeDatosPruebas _bd;
        private static readonly DatosNegocio Negocio = new DatosNegocio
        {
            Nombre = "Distribuidora de Prueba", Direccion = "Av. Siempre Viva 742", Telefono = "555-1234"
        };

        public DocumentosTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private int CrearPedido(Cliente cliente, Vendedor vendedor, string entrega, params (Producto Producto, int Cantidad)[] lineas)
        {
            var detalles = new List<DetallePedidoTemp>();
            foreach (var (producto, cantidad) in lineas)
                ServicioPedidos.AgregarProducto(detalles, producto, cantidad);
            using var db = _bd.NuevoContexto();
            return ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, entrega, detalles).Id;
        }

        private void Avanzar(int pedidoId, int veces)
        {
            using var db = _bd.NuevoContexto();
            for (int i = 0; i < veces; i++)
                ServicioPedidos.AvanzarEstado(db, pedidoId);
        }

        private static string Texto(FlowDocument documento) =>
            new TextRange(documento.ContentStart, documento.ContentEnd).Text;

        private static int Paginas(FlowDocument documento)
        {
            var paginador = ((IDocumentPaginatorSource)documento).DocumentPaginator;
            paginador.ComputePageCount();
            return paginador.PageCount;
        }

        // Los documentos de WPF se arman en un hilo STA
        private static void EnSta(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() => { try { accion(); } catch (Exception ex) { error = ex; } });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null)
                throw new Exception("Falló en el hilo STA", error);
        }

        [Fact]
        public void Comprobante_TieneLineasPagosYLoQueFalta()
        {
            var vendedor = _bd.CrearVendedor("vende");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var coca = _bd.CrearProducto("C1", 1500m, 10);
            var agua = _bd.CrearProducto("A1", 800m, 10);
            int pedidoId = CrearPedido(cliente, vendedor, "Envio", (coca, 2), (agua, 3));
            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedidoId, "Efectivo", 1000m);

            ComprobantePedido comprobante;
            using (var db = _bd.NuevoContexto())
                comprobante = ServicioDocumentos.Comprobante(db, pedidoId);

            Assert.Equal(2, comprobante.Lineas.Count);
            Assert.Equal(5400m, comprobante.Total);
            Assert.Equal(1000m, comprobante.Cobrado);
            Assert.Equal(4400m, comprobante.Falta);
            Assert.Equal("Envío", comprobante.TipoEntrega);

            EnSta(() =>
            {
                var documento = DocumentosImpresos.Comprobante(comprobante, Negocio);
                var texto = Texto(documento);
                Assert.Contains($"Comprobante de pedido N° {pedidoId}", texto);
                Assert.Contains("Distribuidora de Prueba", texto);
                Assert.Contains(comprobante.Cliente, texto);
                Assert.Contains($"{4400m:C}", texto);
                Assert.Contains("no válido como factura", texto);
                Assert.Equal(1, Paginas(documento));
            });
        }

        [Fact]
        public void Comprobante_DeUnPedidoQueNoExiste_Avisa()
        {
            using var db = _bd.NuevoContexto();
            Assert.Throws<InvalidOperationException>(() => ServicioDocumentos.Comprobante(db, 999999));
        }

        [Fact]
        public void HojaDeReparto_SoloEnDistribucion_YCobraSoloLoQueFaltaDeContado()
        {
            var vendedor = _bd.CrearVendedor("vende");
            var contado = _bd.CrearCliente("Contado", "Contado");
            var cuenta = _bd.CrearCliente("Cuenta", "CuentaCorriente");
            var producto = _bd.CrearProducto("P1", 1000m, 50);

            int aCobrar = CrearPedido(contado, vendedor, "Envio", (producto, 3));
            int pagadoEnParte = CrearPedido(contado, vendedor, "Envio", (producto, 2));
            int deCuenta = CrearPedido(cuenta, vendedor, "Envio", (producto, 1));
            int sinSalir = CrearPedido(contado, vendedor, "Envio", (producto, 1));
            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pagadoEnParte, "Transferencia", 500m);
            foreach (var id in new[] { aCobrar, pagadoEnParte, deCuenta })
                Avanzar(id, 2);   // Registrado → En preparación → En distribución
            Avanzar(sinSalir, 1);

            List<ParadaReparto> paradas;
            using (var db = _bd.NuevoContexto())
                paradas = ServicioDocumentos.HojaDeReparto(db);

            Assert.Equal(new[] { aCobrar, pagadoEnParte, deCuenta }, paradas.Select(p => p.PedidoId));
            Assert.Equal(3000m, paradas[0].ACobrar);
            Assert.Equal(1500m, paradas[1].ACobrar);
            Assert.True(paradas[2].CuentaCorriente);
            Assert.Equal(0m, paradas[2].ACobrar);
            Assert.Contains("3 × ", paradas[0].Productos);

            EnSta(() =>
            {
                var documento = DocumentosImpresos.HojaDeReparto(paradas, DateTime.Now, Negocio);
                var texto = Texto(documento);
                Assert.Contains("Hoja de reparto", texto);
                Assert.Contains($"{4500m:C}", texto);       // total a cobrar
                Assert.Contains("Cuenta", texto);
                Assert.True(Paginas(documento) >= 1);
            });
        }

        [Fact]
        public void Caja_ImpresaTieneLosTotalesYElArqueo()
        {
            var vendedor = _bd.CrearVendedor("vende");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("P1", 1000m, 50);
            int pedidoId = CrearPedido(cliente, vendedor, "Retiro", (producto, 2));
            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedidoId, "Efectivo");

            CajaDelDia caja;
            using (var db = _bd.NuevoContexto())
                caja = CajaDelDia.Armar(db, DateTime.Today);

            EnSta(() =>
            {
                var documento = DocumentosImpresos.Caja(caja, Negocio);
                var texto = Texto(documento);
                Assert.Contains("Caja del día", texto);
                Assert.Contains("Efectivo contado", texto);
                Assert.Contains($"{2000m:C}", texto);
                Assert.Equal(1, Paginas(documento));
            });
        }

        // Muchos pedidos no se cortan: el documento sigue en más páginas
        [Fact]
        public void HojaDeReparto_ConMuchosPedidos_UsaVariasPaginas()
        {
            var paradas = Enumerable.Range(1, 60).Select(i => new ParadaReparto
            {
                PedidoId = i, Cliente = $"Cliente {i}", Direccion = $"Calle {i}", Telefono = "123",
                Productos = "2 × Producto", Total = 100, ACobrar = 100
            }).ToList();

            EnSta(() => Assert.True(Paginas(DocumentosImpresos.HojaDeReparto(paradas, DateTime.Now, Negocio)) > 1));
        }
    }
}
