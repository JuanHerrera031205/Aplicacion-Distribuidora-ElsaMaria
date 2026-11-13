using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Ganancias de un período (por defecto, el mes actual). Las cuentas están en ServicioRentabilidad.
    public partial class RentabilidadView : UserControl, IVistaActualizable
    {
        private const string Todas = "Todas";
        private bool _cargando = true;

        public RentabilidadView()
        {
            InitializeComponent();
            var hoy = DateTime.Today;
            DpDesde.SelectedDate = new DateTime(hoy.Year, hoy.Month, 1);
            DpHasta.SelectedDate = hoy;
            CargarCategorias();
            _cargando = false;
            Calcular();
        }

        public void Actualizar() => Calcular();

        private void CargarCategorias()
        {
            try
            {
                using var db = new AppDbContext();
                CmbCategoria.ItemsSource = new[] { Todas }.Concat(ServicioProductos.Categorias(db)).ToList();
            }
            catch (Exception ex)
            {
                CmbCategoria.ItemsSource = new[] { Todas };
                Errores.Registrar(ex, "Error al cargar las categorías de Ganancias");
            }
            CmbCategoria.SelectedIndex = 0;
        }

        private void Filtro_Cambio(object sender, SelectionChangedEventArgs e) => Calcular();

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
            Calcular();
        }

        private void Calcular()
        {
            if (_cargando || DgProductos == null)
                return;

            var desde = DpDesde.SelectedDate ?? DateTime.Today;
            var hasta = DpHasta.SelectedDate ?? DateTime.Today;
            string categoria = CmbCategoria.SelectedItem as string;
            if (categoria == Todas) categoria = null;

            Rentabilidad r;
            try
            {
                using var db = new AppDbContext();
                r = ServicioRentabilidad.Calcular(db, desde, hasta, categoria);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "calcular las ganancias");
                return;
            }

            TxtVentas.Text = $"{r.Ventas:C}";
            TxtCosto.Text = $"{r.Costo:C}";
            TxtGanancia.Text = $"{r.Ganancia:C}";
            TxtMargen.Text = r.Margen.HasValue ? $"{r.Margen:0.#} % de lo vendido" : "";
            TxtGastos.Text = categoria == null ? $"{r.Gastos:C}" : "-";
            TxtGastosNota.Text = categoria == null
                ? "Sin pagos a proveedores ni retiros del dueño"
                : "Con una categoría elegida no se restan gastos";
            TxtResultado.Text = categoria == null ? $"{r.Resultado:C}" : "-";
            TxtResultado.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                categoria != null ? "#A9A59D" : r.Resultado >= 0 ? "#A8C08A" : "#CC8B7E"));

            TxtAvisoCosto.Text = r.ProductosSinCosto == 0 ? ""
                : $"⚠ {r.ProductosSinCosto} producto(s) se vendieron sin costo cargado (en amarillo): su ganancia aparece más alta " +
                  "de lo real. Cargá el costo en Stock → Editar o en la próxima compra.";
            TxtAvisoCosto.Visibility = r.ProductosSinCosto == 0 ? Visibility.Collapsed : Visibility.Visible;

            DgProductos.ItemsSource = r.Productos;
            TxtListaVacia.Text = desde > hasta ? "La fecha \"Desde\" es posterior a la fecha \"Hasta\"." : "No hubo ventas en estas fechas.";
            TxtListaVacia.Visibility = r.Productos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
