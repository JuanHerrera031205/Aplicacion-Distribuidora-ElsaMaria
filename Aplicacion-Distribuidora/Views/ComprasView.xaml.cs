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
    // Historial de compras. Por defecto, las de los últimos 30 días de todos los proveedores.
    public partial class ComprasView : UserControl, IVistaActualizable
    {
        public const int DiasPorDefecto = 30;
        private static readonly Proveedor Todos = new Proveedor { Id = 0, Nombre = "Todos los proveedores" };

        private bool _cargando = true;

        public ComprasView()
        {
            InitializeComponent();
            DpDesde.SelectedDate = DateTime.Today.AddDays(-DiasPorDefecto);
            DpHasta.SelectedDate = DateTime.Today;
            CargarProveedores();
            _cargando = false;
            Cargar();
        }

        public void Actualizar()
        {
            _cargando = true;
            CargarProveedores();
            _cargando = false;
            Cargar();
        }

        // Muestra las compras de un proveedor (desde Proveedores → "Compras"), de todas las fechas
        public void MostrarProveedor(int proveedorId)
        {
            _cargando = true;
            CargarProveedores();
            CmbProveedor.SelectedItem = (CmbProveedor.ItemsSource as List<Proveedor>)?.FirstOrDefault(p => p.Id == proveedorId);
            DpDesde.SelectedDate = null;
            DpHasta.SelectedDate = null;
            _cargando = false;
            Cargar();
        }

        private void CargarProveedores()
        {
            int elegido = (CmbProveedor.SelectedItem as Proveedor)?.Id ?? 0;
            var lista = new List<Proveedor> { Todos };
            try
            {
                using var db = new AppDbContext();
                lista.AddRange(db.Proveedores.OrderBy(p => p.Nombre).ToList());
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar los proveedores");
            }
            CmbProveedor.ItemsSource = lista;
            CmbProveedor.SelectedItem = lista.FirstOrDefault(p => p.Id == elegido) ?? Todos;
        }

        private void Filtro_Cambio(object sender, SelectionChangedEventArgs e) => Cargar();

        private void BtnActualizar_Click(object sender, RoutedEventArgs e) => Actualizar();

        private void Cargar()
        {
            if (_cargando || DgCompras == null)
                return;

            int? proveedorId = (CmbProveedor.SelectedItem as Proveedor)?.Id is int id && id > 0 ? id : null;
            List<FilaCompra> compras;
            try
            {
                using var db = new AppDbContext();
                compras = ServicioProveedores.Compras(db, DpDesde.SelectedDate, DpHasta.SelectedDate, proveedorId);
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
                DgDetalle.ItemsSource = ServicioProveedores.DetalleDe(db, compra.Id);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar la compra");
                return;
            }

            TxtNroCompra.Text = $"Compra N° {compra.Id}";
            TxtDatosCompra.Text = $"{compra.Fecha:dd/MM/yyyy HH:mm} · {compra.ProveedorTexto}" +
                                  (compra.Comprobante != null ? $" · Comprobante {compra.Comprobante}" : "") +
                                  (compra.Usuario != null ? $" · cargó {compra.Usuario}" : "");
            TxtTotal.Text = $"Total: {compra.Total:C}";
            TxtSinSeleccion.Visibility = Visibility.Collapsed;
            PanelDetalle.Visibility = Visibility.Visible;
        }
    }
}
