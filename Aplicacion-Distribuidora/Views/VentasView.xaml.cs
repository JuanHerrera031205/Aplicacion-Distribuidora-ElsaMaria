using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Reportes de ventas (las cuentas están en ServicioVentas). Por defecto, el mes actual.
    public partial class VentasView : UserControl, IVistaActualizable
    {
        private bool _cargando = true;

        public VentasView()
        {
            InitializeComponent();
            var hoy = DateTime.Today;
            DpDesde.SelectedDate = new DateTime(hoy.Year, hoy.Month, 1);
            DpHasta.SelectedDate = hoy;
            _cargando = false;
            Cargar();
        }

        public void Actualizar() => Cargar();

        private void Filtro_Cambio(object sender, SelectionChangedEventArgs e) => Cargar();

        private void TxtBuscar_TextChanged(object sender, TextChangedEventArgs e) => Cargar();

        private void BtnActualizar_Click(object sender, RoutedEventArgs e) => Cargar();

        private void BtnHoy_Click(object sender, RoutedEventArgs e) => Elegir(DateTime.Today, DateTime.Today);

        private void BtnEsteMes_Click(object sender, RoutedEventArgs e)
        {
            var hoy = DateTime.Today;
            Elegir(new DateTime(hoy.Year, hoy.Month, 1), hoy);
        }

        private void BtnMesPasado_Click(object sender, RoutedEventArgs e)
        {
            var primero = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-1);
            Elegir(primero, primero.AddMonths(1).AddDays(-1));
        }

        private void Elegir(DateTime desde, DateTime hasta)
        {
            _cargando = true;
            DpDesde.SelectedDate = desde;
            DpHasta.SelectedDate = hasta;
            _cargando = false;
            Cargar();
        }

        // Tocar la venta que ya está abierta la cierra (tocar sus productos, abajo, no la cierra)
        private void DgVentas_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (CerrarSiEstaAbierta(e.OriginalSource as DependencyObject))
                e.Handled = true;
        }

        // Devuelve true si el clic fue en la fila de la venta abierta y la cerró
        public bool CerrarSiEstaAbierta(DependencyObject tocado)
        {
            for (var actual = tocado; actual != null && actual != DgVentas; actual = Padre(actual))
            {
                if (actual is DataGridDetailsPresenter)
                    return false;
                if (actual is DataGridRow fila)
                {
                    if (!fila.IsSelected)
                        return false;
                    DgVentas.SelectedItem = null;
                    return true;
                }
            }
            return false;
        }

        // Los textos de una celda (Run) no son visuales: se sube por el árbol lógico
        private static DependencyObject Padre(DependencyObject hijo) =>
            hijo is Visual || hijo is System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(hijo)
                : LogicalTreeHelper.GetParent(hijo);

        private void Cargar()
        {
            if (_cargando || DgVentas == null || CmbPago == null)
                return;

            var desde = DpDesde.SelectedDate ?? DateTime.Today;
            var hasta = DpHasta.SelectedDate ?? DateTime.Today;
            string clientes = (CmbClientes.SelectedItem as ComboBoxItem)?.Tag as string ?? ServicioVentas.TodosLosClientes;
            string estado = (CmbEstado.SelectedItem as ComboBoxItem)?.Tag as string ?? ServicioVentas.Todos;
            string pago = (CmbPago.SelectedItem as ComboBoxItem)?.Tag as string ?? ServicioVentas.Todos;

            RegistroVentas registro;
            try
            {
                using var db = new AppDbContext();
                registro = ServicioVentas.Armar(db, desde, hasta, clientes, TxtBuscar.Text, estado, pago);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar los reportes de ventas");
                return;
            }

            TxtCantidad.Text = registro.Cantidad.ToString();
            TxtCantidadNota.Text = $"{registro.VentasAnonimas} a clientes no registrados" +
                                   (registro.Canceladas > 0 ? $" · {registro.Canceladas} cancelada(s), no cuentan" : "");
            TxtTotal.Text = $"{registro.Total:C}";
            TxtSinCobrar.Text = registro.SinCobrar > 0 ? $"Falta cobrar: {registro.SinCobrar:C}" : "Todo cobrado";
            TxtEfectivo.Text = $"{registro.Efectivo:C}";
            TxtTransferencia.Text = $"{registro.Transferencia:C}";
            TxtUnidades.Text = registro.Unidades.ToString();

            DgVentas.ItemsSource = registro.Ventas;
            TxtListaVacia.Text = desde > hasta
                ? "La fecha \"Desde\" es posterior a la fecha \"Hasta\"."
                : "No hay ventas con estos filtros.";
            TxtListaVacia.Visibility = registro.Ventas.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
