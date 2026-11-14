using System;
using System.Windows;
using System.Windows.Controls;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Registro de ventas (las cuentas están en ServicioVentas). Por defecto, el mes actual.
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

        private void Elegir(DateTime desde, DateTime hasta)
        {
            _cargando = true;
            DpDesde.SelectedDate = desde;
            DpHasta.SelectedDate = hasta;
            _cargando = false;
            Cargar();
        }

        private void Cargar()
        {
            if (_cargando || DgVentas == null || DgProductos == null)
                return;

            var desde = DpDesde.SelectedDate ?? DateTime.Today;
            var hasta = DpHasta.SelectedDate ?? DateTime.Today;
            string clientes = (CmbClientes.SelectedItem as ComboBoxItem)?.Tag as string ?? ServicioVentas.TodosLosClientes;

            RegistroVentas registro;
            try
            {
                using var db = new AppDbContext();
                registro = ServicioVentas.Armar(db, desde, hasta, clientes, TxtBuscar.Text);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar el registro de ventas");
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
            DgProductos.ItemsSource = registro.Productos;
            TxtListaVacia.Text = desde > hasta
                ? "La fecha \"Desde\" es posterior a la fecha \"Hasta\"."
                : "No hay ventas con estos filtros.";
            TxtListaVacia.Visibility = registro.Ventas.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
