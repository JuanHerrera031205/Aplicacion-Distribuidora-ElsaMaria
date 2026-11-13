using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Ventana para ajustar el stock de un producto a mano (se abre desde Stock → "Ajustar").
    // DialogResult = true si se guardó el ajuste.
    public partial class AjustarStockWindow : Window
    {
        private readonly Producto _producto;
        private readonly int? _vendedorId;

        public AjustarStockWindow(Producto producto, int? vendedorId)
        {
            InitializeComponent();
            _producto = producto;
            _vendedorId = vendedorId;

            TxtProducto.Text = $"{producto.Codigo} · {producto.NombreCompleto}";
            TxtStockActual.Text = $"Stock actual: {producto.Stock}";
            AlCambiarTipo();
        }

        public static bool Mostrar(DependencyObject desde, Producto producto, int? vendedorId)
        {
            var ventana = new AjustarStockWindow(producto, vendedorId) { Owner = GetWindow(desde) };
            EscalaPantalla.AjustarDialogo(ventana);
            return ventana.ShowDialog() == true;
        }

        private TipoAjuste Tipo =>
            Enum.Parse<TipoAjuste>((string)((CmbTipo.SelectedItem as ComboBoxItem)?.Tag ?? nameof(TipoAjuste.Salida)));

        private void CmbTipo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Se dispara también mientras se arma la ventana, antes de que existan los demás controles
            if (CmbMotivo != null)
                AlCambiarTipo();
        }

        private void AlCambiarTipo()
        {
            var tipo = Tipo;
            CmbMotivo.ItemsSource = ServicioStock.Motivos(tipo);
            CmbMotivo.SelectedIndex = tipo == TipoAjuste.Conteo ? 0 : -1;
            CmbMotivo.IsEnabled = tipo != TipoAjuste.Conteo;
            TxtEtiquetaCantidad.Text = tipo == TipoAjuste.Conteo ? "Unidades que contaste" : "Unidades";
            ActualizarResultado();
        }

        private void TxtCantidad_TextChanged(object sender, TextChangedEventArgs e) => ActualizarResultado();

        // Muestra cómo queda el stock antes de confirmar (misma regla que al guardar: ServicioStock.Diferencia)
        private void ActualizarResultado()
        {
            if (TxtResultado == null)
                return;

            if (!int.TryParse(TxtCantidad.Text.Trim(), out int cantidad))
            {
                TxtResultado.Text = $"Stock: {_producto.Stock} → ?";
                TxtResultado.Foreground = Pincel("#A9A59D");
                return;
            }

            int diferencia = ServicioStock.Diferencia(Tipo, cantidad, _producto.Stock);
            int queda = _producto.Stock + diferencia;
            string cambio = diferencia == 0 ? "sin cambios" : diferencia > 0 ? $"+{diferencia}" : diferencia.ToString();

            TxtResultado.Text = queda < 0
                ? $"No alcanza: el stock es {_producto.Stock}."
                : $"Stock: {_producto.Stock} → {queda}   ({cambio})";
            TxtResultado.Foreground = Pincel(queda < 0 ? "#CC8B7E" : diferencia < 0 ? "#D9C27E" : diferencia > 0 ? "#A8C08A" : "#A9A59D");
        }

        private static SolidColorBrush Pincel(string color) =>
            new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            TxtError.Visibility = Visibility.Collapsed;

            if (!int.TryParse(TxtCantidad.Text.Trim(), out int cantidad))
            {
                MostrarError(Tipo == TipoAjuste.Conteo ? "Ingresá cuántas unidades contaste." : "Ingresá la cantidad de unidades.");
                return;
            }

            int diferencia = ServicioStock.Diferencia(Tipo, cantidad, _producto.Stock);
            if (CmbMotivo.SelectedItem is string motivoElegido && diferencia != 0 && _producto.Stock + diferencia >= 0)
            {
                var confirmacion = new Confirmacion("Ajustar stock")
                    .Dato("Producto", $"{_producto.Codigo} · {_producto.NombreCompleto}")
                    .Dato("Motivo", motivoElegido)
                    .Dato("Observación", TxtObservacion.Text.Trim())
                    .Dato("Cambio", diferencia > 0 ? $"+{diferencia} unidades" : $"{diferencia} unidades")
                    .Total($"Stock: {_producto.Stock} → {_producto.Stock + diferencia}")
                    .Boton("✔ Guardar ajuste");
                if (!confirmacion.Pedir(this))
                    return;
            }

            try
            {
                using var db = new AppDbContext();
                ServicioStock.Ajustar(db, _producto.Id, Tipo, cantidad, CmbMotivo.SelectedItem as string,
                    TxtObservacion.Text, _vendedorId);
            }
            catch (InvalidOperationException ex)
            {
                MostrarError(ex.Message);
                return;
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "guardar el ajuste de stock");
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
