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
        private const string TituloCaja = "Caja del día 30/10/2026";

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

        private static DocumentPaginator HojaDeReparto()
        {
            var paradas = Enumerable.Range(1, 60).Select(i => new ParadaReparto
            {
                PedidoId = i, Cliente = $"Cliente {i}", Direccion = $"Calle {i}", Telefono = "123",
                Productos = "2 × Producto", Total = 100, ACobrar = 100
            }).ToList();
            var documento = DocumentosImpresos.HojaDeReparto(paradas, DateTime.Now, Negocio);
            return ((IDocumentPaginatorSource)documento).DocumentPaginator;
        }

        [Theory]
        [InlineData(TituloCaja, "Caja del día 30-10-2026")]
        [InlineData("Comprobante del pedido N° 12", "Comprobante del pedido N° 12")]
        [InlineData("Hoja de reparto 30/10/2026", "Hoja de reparto 30-10-2026")]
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

                string ruta = Path.Combine(Path.GetTempPath(), ExportadorPdf.NombreArchivo(TituloCaja) + $" {Guid.NewGuid():N}.pdf");
                try
                {
                    ExportadorPdf.Guardar(HojaDeReparto(), cola, cola.DefaultPrintTicket, TituloCaja, ruta);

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
                    var paradas = new List<ParadaReparto> { new ParadaReparto { PedidoId = 1, Cliente = "Ana", Productos = "1 × Agua" } };
                    ExportadorPdf.Descargar(DocumentosImpresos.HojaDeReparto(paradas, DateTime.Now, Negocio), TituloCaja, ruta);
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
                            ExportadorPdf.Guardar(HojaDeReparto(), cola, cola.DefaultPrintTicket, TituloCaja, ruta)).Message);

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
