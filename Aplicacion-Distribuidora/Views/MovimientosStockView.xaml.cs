using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Historial de movimientos de stock. Por defecto muestra los últimos 30 días de todos los productos;
    // desde Stock → "Historial" se abre con un solo producto y todas las fechas.
    public partial class MovimientosStockView : UserControl, IVistaActualizable
    {
        public const int DiasPorDefecto = 30;

        private List<FilaMovimiento> _movimientos = new List<FilaMovimiento>();
        private int? _productoId;
        private bool _cargando;

        public MovimientosStockView()
        {
            InitializeComponent();

            _cargando = true;
            DpDesde.SelectedDate = DateTime.Today.AddDays(-DiasPorDefecto);
            DpHasta.SelectedDate = DateTime.Today;
            _cargando = false;

            CargarMovimientos();
        }

        // Vuelve a leer los movimientos (pudo haber ventas o ajustes nuevos) sin cambiar los filtros
        public void Actualizar() => CargarMovimientos();

        // Muestra todo el historial de un producto (sin límite de fechas)
        public void MostrarProducto(Producto producto)
        {
            _productoId = producto.Id;
            TxtProducto.Text = $"Historial de {producto.Codigo} · {producto.NombreCompleto} (stock actual: {producto.Stock})";
            PanelProducto.Visibility = Visibility.Visible;

            _cargando = true;
            DpDesde.SelectedDate = null;
            DpHasta.SelectedDate = null;
            CmbTipo.SelectedIndex = 0;
            TxtBuscar.Text = "";
            _cargando = false;

            CargarMovimientos();
        }

        private void BtnTodosLosProductos_Click(object sender, RoutedEventArgs e)
        {
            _productoId = null;
            PanelProducto.Visibility = Visibility.Collapsed;

            _cargando = true;
            DpDesde.SelectedDate = DateTime.Today.AddDays(-DiasPorDefecto);
            DpHasta.SelectedDate = DateTime.Today;
            _cargando = false;

            CargarMovimientos();
        }

        private void CargarMovimientos()
        {
            if (_cargando || DgMovimientos == null)
                return;

            string tipo = (CmbTipo.SelectedItem as ComboBoxItem)?.Tag as string;
            try
            {
                using var db = new AppDbContext();
                _movimientos = ServicioStock.Historial(db, DpDesde.SelectedDate, DpHasta.SelectedDate,
                    string.IsNullOrEmpty(tipo) ? null : tipo, _productoId);
            }
            catch (Exception ex)
            {
                _movimientos = new List<FilaMovimiento>();
                Errores.Mostrar(ex, "cargar los movimientos de stock");
            }

            Filtrar();
        }

        // La búsqueda se aplica sobre lo ya leído, mientras se escribe
        private void Filtrar()
        {
            var visibles = _movimientos
                .Where(m => TextoPantalla.Coincide(TxtBuscar.Text, m.Codigo, m.Producto, m.TipoTexto, m.Detalle, m.Usuario,
                    m.PedidoId?.ToString(), m.PedidoId.HasValue ? $"#{m.PedidoId}" : null))
                .ToList();

            DgMovimientos.ItemsSource = visibles;
            TxtListaVacia.Visibility = visibles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            int entradas = visibles.Where(m => m.Cantidad > 0).Sum(m => m.Cantidad);
            int salidas = -visibles.Where(m => m.Cantidad < 0).Sum(m => m.Cantidad);
            TxtResumen.Text = visibles.Count == 0 ? ""
                : $"{visibles.Count} movimiento(s) · Entraron {entradas} unidades · Salieron {salidas} unidades";
        }

        private void Filtro_Cambio(object sender, SelectionChangedEventArgs e) => CargarMovimientos();

        private void Fecha_Cambio(object sender, SelectionChangedEventArgs e) => CargarMovimientos();

        private void TxtBuscar_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (DgMovimientos != null)
                Filtrar();
        }

        private void BtnActualizar_Click(object sender, RoutedEventArgs e) => CargarMovimientos();
    }
}
