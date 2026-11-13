using System;
using System.Windows;
using System.Windows.Controls;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Ventana para cargar un gasto del día elegido en Caja. DialogResult = true si se guardó.
    public partial class GastoWindow : Window
    {
        private readonly DateTime _dia;
        private readonly int? _vendedorId;

        public GastoWindow(DateTime dia, int? vendedorId)
        {
            InitializeComponent();
            _dia = dia.Date;
            _vendedorId = vendedorId;
            TxtDia.Text = _dia == DateTime.Today ? "Hoy" : $"Día {_dia:dddd dd/MM/yyyy}";
            CmbCategoria.ItemsSource = ServicioCaja.Categorias;
        }

        public static bool Mostrar(DependencyObject desde, DateTime dia, int? vendedorId)
        {
            var ventana = new GastoWindow(dia, vendedorId) { Owner = GetWindow(desde) };
            EscalaPantalla.AjustarDialogo(ventana);
            return ventana.ShowDialog() == true;
        }

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            TxtError.Visibility = Visibility.Collapsed;
            if (!ConversorNumeros.TryParseDecimal(TxtImporte.Text, out decimal importe) || importe <= 0)
            {
                MostrarError("Ingresá el importe del gasto.");
                return;
            }

            if (CmbCategoria.SelectedItem is string categoria
                && !(categoria == ServicioCaja.Otro && string.IsNullOrWhiteSpace(TxtDescripcion.Text)))
            {
                var confirmacion = new Confirmacion("Registrar gasto")
                    .Dato("Día", TxtDia.Text)
                    .Dato("Categoría", categoria)
                    .Dato("Descripción", TxtDescripcion.Text.Trim())
                    .Dato("Se pagó con", (CmbMetodo.SelectedItem as ComboBoxItem)?.Tag as string)
                    .Total($"Importe: {importe:C}")
                    .Boton("✔ Guardar gasto");
                if (!confirmacion.Pedir(this))
                    return;
            }

            try
            {
                using var db = new AppDbContext();
                ServicioCaja.RegistrarGasto(db, new DatosGasto
                {
                    Dia = _dia,
                    Categoria = CmbCategoria.SelectedItem as string ?? "",
                    Descripcion = TxtDescripcion.Text,
                    Importe = importe,
                    MetodoPago = (CmbMetodo.SelectedItem as ComboBoxItem)?.Tag as string ?? ""
                }, _vendedorId);
            }
            catch (InvalidOperationException ex)
            {
                MostrarError(ex.Message);
                return;
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "guardar el gasto");
                return;
            }

            DialogResult = true;
        }

        private void MostrarError(string mensaje)
        {
            TxtError.Text = mensaje;
            TxtError.Visibility = Visibility.Visible;
        }
    }
}
