using System.IO;
using System.Printing;
using System.Windows.Documents;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Aplicacion_Distribuidora.Views;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Nombre sugerido y PDF generado con "Microsoft Print to PDF"
    public class ExportadorPdfTests
    {
        private const string Titulo = "Comprobante 30/10/2026";

        private static readonly DatosNegocio Negocio = new DatosNegocio
        {
            Nombre = "Distribuidora de Prueba", Direccion = "Av. Siempre Viva 742", Telefono = "555-1234"
        };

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

        // Windows permite desinstalar la impresora: sin ella no hay nada que probar
        private static PrintQueue ColaPdf() =>
            new LocalPrintServer().GetPrintQueues().FirstOrDefault(ExportadorPdf.EsImpresoraPdf);

        private static ComprobantePedido ComprobanteDe(int lineas) =>
            new ComprobantePedido
            {
                Id = 1, Fecha = DateTime.Now, FechaEntrega = DateTime.Today, Cliente = "Ana", Dni = "1",
                Direccion = "Calle 1", Telefono = "123", Vendedor = "Vende", TipoEntrega = "Envío",
                FormaDePago = "Contado", Estado = "Registrado", Total = lineas * 10m,
                Lineas = Enumerable.Range(1, lineas)
                    .Select(i => new LineaComprobante { Producto = $"Producto {i}", Cantidad = 1, PrecioUnitario = 10m })
                    .ToList()
            };

        private static DocumentPaginator ComprobanteLargo() =>
            ((IDocumentPaginatorSource)DocumentosImpresos.Comprobante(ComprobanteDe(120), Negocio)).DocumentPaginator;

        [Theory]
        [InlineData(Titulo, "Comprobante 30-10-2026")]
        [InlineData("Comprobante del pedido N° 12", "Comprobante del pedido N° 12")]
        public void NombreArchivo_NoTieneCaracteresInvalidos(string titulo, string esperado)
        {
            Assert.Equal(esperado, ExportadorPdf.NombreArchivo(titulo));
        }

        [Fact]
        public void Guardar_GeneraElPdfEnLaRutaIndicada()
        {
            EnSta(() =>
            {
                var cola = ColaPdf();
                if (cola == null)
                    return;

                string ruta = Path.Combine(Path.GetTempPath(), ExportadorPdf.NombreArchivo(Titulo) + $" {Guid.NewGuid():N}.pdf");
                try
                {
                    ExportadorPdf.Guardar(ComprobanteLargo(), cola, cola.DefaultPrintTicket, Titulo, ruta);

                    byte[] archivo = File.ReadAllBytes(ruta);
                    Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(archivo, 0, 5));
                }
                finally
                {
                    File.Delete(ruta);
                }
            });
        }

        // "Descargar" de la vista previa: PDF en hoja A4, sin el cuadro de impresión
        [Fact]
        public void Descargar_GeneraElPdf()
        {
            EnSta(() =>
            {
                if (ExportadorPdf.ImpresoraPdf() == null)
                    return;

                string ruta = Path.Combine(Path.GetTempPath(), $"descarga {Guid.NewGuid():N}.pdf");
                try
                {
                    ExportadorPdf.Descargar(DocumentosImpresos.Comprobante(ComprobanteDe(1), Negocio), Titulo, ruta);
                    Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(ruta), 0, 5));
                }
                finally
                {
                    File.Delete(ruta);
                }
            });
        }

        [Fact]
        public void Guardar_ConElArchivoAbiertoEnOtroPrograma_Falla()
        {
            EnSta(() =>
            {
                var cola = ColaPdf();
                if (cola == null)
                    return;

                string ruta = Path.Combine(Path.GetTempPath(), $"abierto {Guid.NewGuid():N}.pdf");
                File.WriteAllText(ruta, "contenido anterior");
                try
                {
                    // Tiene que avisar claramente (antes no avisaba y se creía que el PDF se había guardado)
                    using (new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.None))
                        Assert.Contains("abierto en otro programa", Assert.Throws<InvalidOperationException>(() =>
                            ExportadorPdf.Guardar(ComprobanteLargo(), cola, cola.DefaultPrintTicket, Titulo, ruta)).Message);

                    Assert.Equal("contenido anterior", File.ReadAllText(ruta));
                }
                finally
                {
                    File.Delete(ruta);
                }
            });
        }
    }
}
