using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Ventana para actualizar el precio de varios productos a la vez (se abre desde Stock).
    // DialogResult = true si se cambiaron precios.
    public partial class ActualizarPreciosWindow : Window
    {
        private const string Todas = "Todas";

        // Productos activos (los dados de baja no se venden: no hace falta actualizarles el precio)
        private readonly List<Producto> _productos = new List<Producto>();
        private List<FilaPrecio> _visibles = new List<FilaPrecio>();

        // Productos que el usuario desmarcó (empiezan todos marcados). Se recuerdan aunque cambien los filtros.
        private readonly HashSet<int> _desmarcados = new HashSet<int>();

        // Los que se van a cambiar: los que se ven y están marcados
        private List<FilaPrecio> Elegidos => _visibles.Where(f => f.Incluir).ToList();

        public ActualizarPreciosWindow()
        {
            InitializeComponent();

            try
            {
                using var db = new AppDbContext();
                _productos = db.Productos.Where(p => p.Activo).OrderBy(p => p.Nombre).ThenBy(p => p.Marca).ToList();
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar productos");
            }

            CmbCategoria.ItemsSource = Opciones(_productos.Select(p => p.Categoria));
            CmbMarca.ItemsSource = Opciones(_productos.Select(p => p.Marca));
            CmbCategoria.SelectedIndex = 0;
            CmbMarca.SelectedIndex = 0;
            ActualizarVista();
        }

        public static bool Mostrar(DependencyObject desde)
        {
            var ventana = new ActualizarPreciosWindow { Owner = GetWindow(desde) };
            EscalaPantalla.AjustarDialogo(ventana);
            return ventana.ShowDialog() == true;
        }

        private static List<string> Opciones(IEnumerable<string> valores) =>
            new[] { Todas }
                .Concat(valores.Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(v => v))
                .ToList();

        private void Filtro_Cambio(object sender, SelectionChangedEventArgs e) => ActualizarVista();

        private void TxtPorcentaje_TextChanged(object sender, TextChangedEventArgs e) => ActualizarVista();

        private void TxtBuscar_TextChanged(object sender, TextChangedEventArgs e) => ActualizarVista();

        private void BtnMarcarTodos_Click(object sender, RoutedEventArgs e) => MarcarVisibles(true);

        private void BtnDesmarcarTodos_Click(object sender, RoutedEventArgs e) => MarcarVisibles(false);

        // Marca o desmarca solo los que se están viendo (por ejemplo, desmarcar todos y marcar uno solo)
        public void MarcarVisibles(bool incluir)
        {
            foreach (var fila in _visibles)
                fila.Incluir = incluir;
        }

        // Una fila se marcó o desmarcó (con su casilla o con Marcar / Desmarcar todos)
        private void Fila_Cambio(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (sender is not FilaPrecio fila)
                return;
            if (fila.Incluir) _desmarcados.Remove(fila.ProductoId);
            else _desmarcados.Add(fila.ProductoId);
            ActualizarResumen();
        }

        // Porcentaje con signo (negativo si se eligió "Bajar"); null si no se escribió uno válido
        private decimal? Porcentaje()
        {
            if (TxtPorcentaje == null || !ConversorNumeros.TryParseDecimal(TxtPorcentaje.Text, out decimal valor) || valor <= 0)
                return null;
            int sentido = int.Parse((string)((CmbSentido.SelectedItem as ComboBoxItem)?.Tag ?? "1"));
            return valor * sentido;
        }

        private decimal Redondeo() =>
            decimal.Parse((string)((CmbRedondeo?.SelectedItem as ComboBoxItem)?.Tag ?? "0"), CultureInfo.InvariantCulture);

        private void ActualizarVista()
        {
            // Los eventos se disparan también mientras se arma la ventana
            if (DgPrecios == null || CmbMarca == null || TxtResumen == null)
                return;

            string categoria = CmbCategoria.SelectedItem as string ?? Todas;
            string marca = CmbMarca.SelectedItem as string ?? Todas;
            string busqueda = TxtBuscar?.Text ?? "";
            decimal? porcentaje = Porcentaje();
            decimal redondeo = Redondeo();

            _visibles = _productos
                .Where(p => categoria == Todas || ServicioProductos.MismoTexto(p.Categoria, categoria))
                .Where(p => marca == Todas || ServicioProductos.MismoTexto(p.Marca, marca))
                .Where(p => TextoPantalla.Coincide(busqueda, p.Codigo, p.Nombre, p.Marca))
                .Select(p => new FilaPrecio
                {
                    ProductoId = p.Id,
                    Incluir = !_desmarcados.Contains(p.Id),
                    Codigo = p.Codigo,
                    Producto = p.NombreCompleto,
                    Categoria = p.Categoria,
                    PrecioActual = p.Precio,
                    PrecioNuevo = porcentaje.HasValue
                        ? ServicioProductos.PrecioActualizado(p.Precio, porcentaje.Value, redondeo)
                        : (decimal?)null
                })
                .ToList();

            foreach (var fila in _visibles)
                fila.PropertyChanged += Fila_Cambio;
            DgPrecios.ItemsSource = _visibles;
            TxtListaVacia.Visibility = _visibles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ActualizarResumen();
        }

        private void ActualizarResumen()
        {
            decimal? porcentaje = Porcentaje();
            int elegidos = Elegidos.Count;

            BtnAplicar.IsEnabled = porcentaje.HasValue && elegidos > 0;
            TxtResumen.Text = _visibles.Count == 0 ? ""
                : elegidos == 0 ? "No hay productos marcados."
                : !porcentaje.HasValue ? $"{elegidos} producto(s) marcado(s). Escribí el porcentaje para ver los precios nuevos."
                : $"{elegidos} producto(s) marcado(s) · {(porcentaje > 0 ? "aumento" : "rebaja")} del {Math.Abs(porcentaje.Value):0.##} %";
        }

        private void BtnAplicar_Click(object sender, RoutedEventArgs e)
        {
            decimal? porcentaje = Porcentaje();
            var elegidos = Elegidos;
            if (!porcentaje.HasValue || elegidos.Count == 0)
                return;

            string cuales = elegidos.Count == 1
                ? $"\"{elegidos[0].Producto}\" ({elegidos[0].PrecioActual:C} → {elegidos[0].PrecioNuevo:C})"
                : $"{elegidos.Count} productos";
            var respuesta = MessageBox.Show(
                $"¿Cambiar el precio de {cuales}?\n\n" +
                "Los pedidos ya registrados no cambian: el precio nuevo se usa desde ahora.",
                "Actualizar precios", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (respuesta != MessageBoxResult.Yes)
                return;

            try
            {
                using var db = new AppDbContext();
                int cambiados = ServicioProductos.ActualizarPrecios(db, elegidos.Select(f => f.ProductoId),
                    porcentaje.Value, Redondeo());
                MessageBox.Show($"Se actualizó el precio de {cambiados} producto(s).", "Precios actualizados",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "actualizar los precios");
                return;
            }

            DialogResult = true;
        }
    }

    // Una fila de la vista previa de Actualizar precios
    public class FilaPrecio : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

        // Marcado: se le cambia el precio. Avisa a la tabla para que la fila se apague o se encienda.
        private bool _incluir = true;
        public bool Incluir
        {
            get => _incluir;
            set
            {
                if (_incluir == value) return;
                _incluir = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Incluir)));
            }
        }

        public int ProductoId { get; set; }
        public string Codigo { get; set; }
        public string Producto { get; set; }
        public string Categoria { get; set; }
        public decimal PrecioActual { get; set; }
        public decimal? PrecioNuevo { get; set; }      // null hasta que se escribe el porcentaje
    }
}
