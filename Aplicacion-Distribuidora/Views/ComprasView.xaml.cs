using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Historial de compras (en la sección Stock). Por defecto, las de los últimos 30 días.
    public partial class ComprasView : UserControl, IVistaActualizable
    {
        public const int DiasPorDefecto = 30;

        private bool _cargando = true;

        public ComprasView()
        {
            InitializeComponent();
            DpDesde.SelectedDate = DateTime.Today.AddDays(-DiasPorDefecto);
            DpHasta.SelectedDate = DateTime.Today;
            _cargando = false;
            Cargar();
        }

        public void Actualizar() => Cargar();

        private void Filtro_Cambio(object sender, SelectionChangedEventArgs e) => Cargar();

        private void BtnActualizar_Click(object sender, RoutedEventArgs e) => Actualizar();

        private void Cargar()
        {
            if (_cargando || DgCompras == null)
                return;

            List<FilaCompra> compras;
            try
            {
                using var db = new AppDbContext();
                compras = ServicioCompras.Compras(db, DpDesde.SelectedDate, DpHasta.SelectedDate);
            }
            catch (Exception ex)
            {
                compras = new List<FilaCompra>();
                Errores.Mostrar(ex, "cargar las compras");
            }

            DgCompras.ItemsSource = compras;
            TxtListaVacia.Visibility = compras.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtResumen.Text = compras.Count == 0 ? ""
                : $"{compras.Count} compra(s) · {compras.Sum(c => c.Unidades)} unidades · Total: {compras.Sum(c => c.Total):C}";
            PanelDetalle.Visibility = Visibility.Collapsed;
            TxtSinSeleccion.Visibility = Visibility.Visible;
        }

        private void DgCompras_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DgCompras.SelectedItem is not FilaCompra compra)
                return;

            try
            {
                using var db = new AppDbContext();
                DgDetalle.ItemsSource = ServicioCompras.DetalleDe(db, compra.Id);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar la compra");
                return;
            }

            TxtNroCompra.Text = $"Compra N° {compra.Id}";
            TxtDatosCompra.Text = $"{compra.Fecha:dd/MM/yyyy HH:mm}" +
                                  (compra.Comprobante != null ? $" · Comprobante {compra.Comprobante}" : "") +
                                  (compra.Usuario != null ? $" · cargó {compra.Usuario}" : "");
            TxtTotal.Text = $"Total: {compra.Total:C}";
            TxtSinSeleccion.Visibility = Visibility.Collapsed;
            PanelDetalle.Visibility = Visibility.Visible;
        }
    }
}
