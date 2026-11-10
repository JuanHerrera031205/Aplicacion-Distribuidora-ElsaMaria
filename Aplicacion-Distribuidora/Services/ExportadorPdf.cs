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

        public static void Guardar(DocumentPaginator paginas, PrintQueue cola, PrintTicket ticket, string titulo, string ruta)
        {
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
            }
            catch
            {
                // Un trabajo fallido deja un archivo vacío que no sirve para nada
                if (File.Exists(ruta) && new FileInfo(ruta).Length == 0)
                    File.Delete(ruta);
                throw;
            }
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
