using System;
using System.IO;
using System.Linq;
using System.Printing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Documents;
using System.Windows.Xps.Packaging;

namespace Aplicacion_Distribuidora.Services
{
    // Guarda un documento como PDF con el nombre que elige el programa.
    // Impreso de la forma normal, "Microsoft Print to PDF" abre su propio cuadro de guardado y no permite
    // sugerirle un nombre; por eso se le pasa la ruta directamente con la API de impresión XPS de Windows.
    public static class ExportadorPdf
    {
        private const string ControladorPdf = "Microsoft Print To PDF";
        private const int BloqueBytes = 4096;
        private const int EsperaMilisegundos = 60000;

        // "Caja del día 30/10/2026" -> "Caja del día 30-10-2026": un nombre de archivo no admite barras
        public static string NombreArchivo(string titulo)
        {
            var invalidos = Path.GetInvalidFileNameChars();
            return new string(titulo.Select(c => invalidos.Contains(c) ? '-' : c).ToArray()).Trim();
        }

        // Por el controlador y no por el nombre: la impresora se puede renombrar
        public static bool EsImpresoraPdf(PrintQueue cola) =>
            string.Equals(cola.QueueDriver?.Name, ControladorPdf, StringComparison.OrdinalIgnoreCase);

        // La impresora "Microsoft Print to PDF" de Windows (viene instalada en Windows 10 y 11); null si no está
        public static PrintQueue ImpresoraPdf()
        {
            using var servidor = new LocalPrintServer();
            return servidor.GetPrintQueues().FirstOrDefault(EsImpresoraPdf);
        }

        // "Descargar": guarda el documento como PDF en hoja A4, sin pasar por el cuadro de impresión de Windows
        public static void Descargar(FlowDocument documento, string titulo, string ruta)
        {
            var cola = ImpresoraPdf() ?? throw new InvalidOperationException(
                "No se encontró la impresora \"Microsoft Print to PDF\" de Windows, que se usa para generar el PDF. " +
                "Se activa en Configuración → Bluetooth y dispositivos → Impresoras y escáneres → Agregar dispositivo.");

            var ticket = cola.DefaultPrintTicket.Clone();
            ticket.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4);
            ticket.PageOrientation = PageOrientation.Portrait;

            var paginas = ((IDocumentPaginatorSource)documento).DocumentPaginator;
            Guardar(paginas, cola, ticket, titulo, ruta);
        }

        public static void Guardar(DocumentPaginator paginas, PrintQueue cola, PrintTicket ticket, string titulo, string ruta)
        {
            // Si el archivo está abierto en otro programa (por ejemplo, el lector de PDF), Windows no lo puede
            // reemplazar y no avisa: se controla antes, para no dar por guardado un PDF que no se guardó
            ControlarQueSePuedaEscribir(ruta);
            var antes = File.Exists(ruta) ? File.GetLastWriteTimeUtc(ruta) : (DateTime?)null;

            byte[] xps = ArmarXps(paginas, ticket);
            byte[] ticketXml = ticket.GetXmlStream().ToArray();

            try
            {
                using var terminado = new ManualResetEvent(false);
                int resultado = StartXpsPrintJob(cola.FullName, NombreArchivo(titulo), ruta, IntPtr.Zero,
                    terminado.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0,
                    out var trabajo, out var documento, out var flujoTicket);
                Marshal.ThrowExceptionForHR(resultado);

                Escribir(documento, xps);
                documento.Close();
                Escribir(flujoTicket, ticketXml);
                flujoTicket.Close();

                if (!terminado.WaitOne(EsperaMilisegundos))
                {
                    trabajo.Cancel();
                    throw new TimeoutException("Windows tardó demasiado en generar el PDF.");
                }

                trabajo.GetJobStatus(out var estado);
                if (estado.Completion != TrabajoCompletado)
                    throw new InvalidOperationException(
                        $"Windows no pudo generar el PDF (código 0x{estado.JobStatus:X8}). " +
                        "Si el archivo está abierto en otro programa, cerralo y volvé a intentar.");

                // Y se comprueba que de verdad quedó un PDF nuevo en el archivo
                if (!EsPdf(ruta) || (antes.HasValue && File.GetLastWriteTimeUtc(ruta) == antes.Value))
                    throw new InvalidOperationException(
                        "Windows no guardó el PDF. Si el archivo está abierto en otro programa, cerralo y volvé a intentar.");
            }
            catch
            {
                // Un trabajo fallido deja un archivo vacío que no sirve para nada
                if (File.Exists(ruta) && new FileInfo(ruta).Length == 0)
                    File.Delete(ruta);
                throw;
            }
        }

        private static void ControlarQueSePuedaEscribir(string ruta)
        {
            if (!File.Exists(ruta))
                return;
            try
            {
                using (new FileStream(ruta, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            }
            catch (IOException)
            {
                throw new InvalidOperationException(
                    $"No se puede guardar \"{Path.GetFileName(ruta)}\" porque está abierto en otro programa " +
                    "(por ejemplo, el lector de PDF). Cerralo y volvé a intentar, o guardalo con otro nombre.");
            }
            catch (UnauthorizedAccessException)
            {
                throw new InvalidOperationException(
                    $"No hay permiso para reemplazar \"{Path.GetFileName(ruta)}\". Guardalo en otra carpeta o con otro nombre.");
            }
        }

        // Un PDF empieza con "%PDF"
        private static bool EsPdf(string ruta)
        {
            if (!File.Exists(ruta))
                return false;
            var cabecera = new byte[4];
            using var archivo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return archivo.Read(cabecera, 0, 4) == 4 && System.Text.Encoding.ASCII.GetString(cabecera) == "%PDF";
        }

        private static byte[] ArmarXps(DocumentPaginator paginas, PrintTicket ticket)
        {
            string temporal = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xps");
            try
            {
                using (var xps = new XpsDocument(temporal, FileAccess.ReadWrite))
                    XpsDocument.CreateXpsDocumentWriter(xps).Write(paginas, ticket);
                return File.ReadAllBytes(temporal);
            }
            finally
            {
                File.Delete(temporal);
            }
        }

        private static void Escribir(IXpsPrintJobStream destino, byte[] datos)
        {
            for (int inicio = 0; inicio < datos.Length; inicio += BloqueBytes)
            {
                byte[] bloque = datos.Skip(inicio).Take(BloqueBytes).ToArray();
                destino.Write(bloque, (uint)bloque.Length, out _);
            }
        }

        // Declaraciones de XpsPrint.dll (Windows)
        private const int TrabajoCompletado = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct EstadoTrabajo
        {
            public uint JobId;
            public int CurrentDocument;
            public int CurrentPage;
            public int CurrentPageTotal;
            public int Completion;
            public int JobStatus;
        }

        [ComImport, Guid("7a77dc5f-45d6-4dff-9307-d8cb846347ca"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IXpsPrintJobStream
        {
            void Read(IntPtr destino, uint cantidad, out uint leidos);
            void Write([MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] byte[] datos, uint cantidad, out uint escritos);
            void Close();
        }

        [ComImport, Guid("5ab89b06-8194-425f-ab3b-d7a96e350161"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IXpsPrintJob
        {
            void Cancel();
            void GetJobStatus(out EstadoTrabajo estado);
        }

        [DllImport("XpsPrint.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int StartXpsPrintJob(string printerName, string jobName, string outputFileName,
            IntPtr progressEvent, IntPtr completionEvent, IntPtr printablePagesOn, uint printablePagesOnCount,
            out IXpsPrintJob xpsPrintJob, out IXpsPrintJobStream documentStream, out IXpsPrintJobStream printTicketStream);
    }
}
