using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Aplicacion_Distribuidora.Services;
using Microsoft.Win32;

namespace Aplicacion_Distribuidora.Views
{
    // Muestra un documento como va a salir en papel y lo imprime.
    // crear arma el documento: se llama una vez para la vista previa y otra para la impresora
    // (un mismo documento no puede estar en pantalla y en la impresora a la vez).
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

        private void BtnImprimir_Click(object sender, RoutedEventArgs e)
        {
            var dialogo = new PrintDialog();
            if (dialogo.ShowDialog() != true)
                return;

            try
            {
                string rutaPdf = null;
                if (ExportadorPdf.EsImpresoraPdf(dialogo.PrintQueue))
                {
                    rutaPdf = PedirRutaPdf();
                    if (rutaPdf == null)
                        return;
                }

                // El documento se ajusta al papel de la impresora elegida
                var documento = _crear();
                documento.PageWidth = dialogo.PrintableAreaWidth;
                documento.PageHeight = dialogo.PrintableAreaHeight;
                documento.ColumnWidth = dialogo.PrintableAreaWidth;
                var paginas = ((IDocumentPaginatorSource)documento).DocumentPaginator;

                if (rutaPdf != null)
                    ExportadorPdf.Guardar(paginas, dialogo.PrintQueue, dialogo.PrintTicket, _titulo, rutaPdf);
                else
                    dialogo.PrintDocument(paginas, ExportadorPdf.NombreArchivo(_titulo));
                Close();
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "imprimir");
            }
        }

        private string PedirRutaPdf()
        {
            var dialogo = new SaveFileDialog
            {
                Title = "Guardar como PDF",
                FileName = ExportadorPdf.NombreArchivo(_titulo) + ".pdf",
                Filter = "Documento PDF (*.pdf)|*.pdf",
                DefaultExt = ".pdf"
            };
            return dialogo.ShowDialog(this) == true ? dialogo.FileName : null;
        }

        private void BtnCerrar_Click(object sender, RoutedEventArgs e) => Close();
    }
}
