using System.Windows.Documents;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Aplicacion_Distribuidora.Views;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Comprobante del pedido impreso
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

        // Un envío con dirección de entrega la muestra en lugar de la del cliente
        [Fact]
        public void Comprobante_DeUnEnvioConDireccionDeEntrega_LaMuestra()
        {
            var vendedor = _bd.CrearVendedor("vende");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("P1", 1000m, 50);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 1);
            int pedidoId;
            using (var db = _bd.NuevoContexto())
                pedidoId = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Envio", detalles,
                    direccionEntrega: "Belgrano 450, casa de la hermana").Id;

            using var verificar = _bd.NuevoContexto();
            Assert.Equal("Belgrano 450, casa de la hermana", ServicioDocumentos.Comprobante(verificar, pedidoId).Direccion);
        }

        // Muchos productos no se cortan: el documento sigue en más páginas
        [Fact]
        public void Comprobante_ConMuchosProductos_UsaVariasPaginas()
        {
            int lineas = 120;
            var comprobante =
            new ComprobantePedido
            {
                Id = 1, Fecha = DateTime.Now, FechaEntrega = DateTime.Today, Cliente = "Ana", Dni = "1",
                Direccion = "Calle 1", Telefono = "123", Vendedor = "Vende", TipoEntrega = "Envío",
                FormaDePago = "Contado", Estado = "Registrado", Total = lineas * 10m,
                Lineas = Enumerable.Range(1, lineas)
                    .Select(i => new LineaComprobante { Producto = $"Producto {i}", Cantidad = 1, PrecioUnitario = 10m })
                    .ToList()
            };

            EnSta(() => Assert.True(Paginas(DocumentosImpresos.Comprobante(comprobante, Negocio)) > 1));
        }
    }
}
