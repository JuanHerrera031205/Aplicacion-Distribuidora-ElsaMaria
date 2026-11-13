using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Aplicacion_Distribuidora.Services;
using Microsoft.Win32;

namespace Aplicacion_Distribuidora.Views
{
    // Muestra un documento como va a salir en papel y lo descarga como PDF.
    // crear arma el documento: se llama una vez para la vista previa y otra para el PDF
    // (un mismo documento no puede estar en pantalla y en el PDF a la vez).
    public partial class VistaPreviaWindow : Window
    {
        private readonly string _titulo;
        private readonly Func<FlowDocument> _crear;

        public VistaPreviaWindow(string titulo, Func<FlowDocument> crear)
        {
            InitializeComponent();
            _titulo = titulo;
            _crear = crear;
            Title = titulo;
            TxtTitulo.Text = titulo;
            Visor.Document = crear();
        }

        // Abre la vista previa encima de la ventana de la pantalla desde la que se pidió
        public static void Mostrar(DependencyObject desde, string titulo, Func<FlowDocument> crear)
        {
            var ventana = new VistaPreviaWindow(titulo, crear) { Owner = GetWindow(desde) };
            EscalaPantalla.AjustarDialogo(ventana);
            ventana.ShowDialog();
        }

        // Carpeta Descargas del usuario (si no existe, Documentos)
        private static string CarpetaDescargas()
        {
            string descargas = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            return System.IO.Directory.Exists(descargas) ? descargas : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        // Descarga el documento como PDF: se elige dónde y con qué nombre, y se guarda directamente
        // (sin el cuadro de impresión de Windows)
        private void BtnDescargar_Click(object sender, RoutedEventArgs e)
        {
            var dialogo = new SaveFileDialog
            {
                Title = "Descargar PDF",
                InitialDirectory = CarpetaDescargas(),
                FileName = ExportadorPdf.NombreArchivo(_titulo) + ".pdf",
                Filter = "Documento PDF (*.pdf)|*.pdf",
                DefaultExt = ".pdf"
            };
            if (dialogo.ShowDialog(this) != true)
                return;

            try
            {
                Mouse.OverrideCursor = Cursors.Wait;
                try
                {
                    ExportadorPdf.Descargar(_crear(), _titulo, dialogo.FileName);
                }
                finally
                {
                    Mouse.OverrideCursor = null;
                }
            }
            catch (InvalidOperationException ex)
            {
                // Por ejemplo, el PDF que se quiere reemplazar está abierto en otro programa
                MessageBox.Show(ex.Message, "No se pudo descargar", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "descargar el PDF");
                return;
            }

            var respuesta = MessageBox.Show($"PDF descargado en:\n{dialogo.FileName}\n\n¿Abrirlo ahora?",
                "PDF descargado", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.Yes);
            if (respuesta == MessageBoxResult.Yes)
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dialogo.FileName) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    Errores.Mostrar(ex, "abrir el PDF");
                }
            }
            Close();
        }

        private void BtnCerrar_Click(object sender, RoutedEventArgs e) => Close();
    }
}
