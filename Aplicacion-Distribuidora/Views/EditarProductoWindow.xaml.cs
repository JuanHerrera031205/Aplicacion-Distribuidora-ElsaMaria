using System;
using System.Globalization;
using System.Windows;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Ventana para corregir los datos de un producto (se abre desde Stock → "Editar").
    // DialogResult = true si se guardaron cambios.
    public partial class EditarProductoWindow : Window
    {
        private readonly Producto _producto;

        public EditarProductoWindow(Producto producto)
        {
            InitializeComponent();
            _producto = producto;

            TxtCodigo.Text = $"Código {producto.Codigo}" + (producto.Activo ? "" : " · dado de baja");
            TxtStock.Text = $"Stock actual: {producto.Stock} unidades";

            try
            {
                using var db = new AppDbContext();
                CmbNombre.ItemsSource = ServicioProductos.NombresRegistrados(db);
                CmbMarca.ItemsSource = ServicioProductos.MarcasRegistradas(db);
                CmbCategoria.ItemsSource = ServicioProductos.Categorias(db);
            }
            catch (Exception ex)
            {
                // Sin sugerencias se puede editar igual
                Errores.Registrar(ex, "Error al cargar las sugerencias de Editar producto");
            }

            CmbNombre.Text = producto.Nombre;
            CmbMarca.Text = producto.Marca;
            CmbCategoria.Text = producto.Categoria;
            TxtPrecio.Text = producto.Precio.ToString("0.##", CultureInfo.CurrentCulture);
            TxtMinimo.Text = producto.StockMinimo.ToString();
            TxtCosto.Text = producto.Costo > 0 ? producto.Costo.ToString("0.##", CultureInfo.CurrentCulture) : "";
            TxtPrecioMayorista.Text = producto.PrecioMayorista?.ToString("0.##", CultureInfo.CurrentCulture) ?? "";
            TxtCantidadMayorista.Text = producto.CantidadMayorista?.ToString() ?? "";
            ActualizarMargen();
        }

        // Ganancia por unidad con el precio y el costo escritos
        private void ActualizarMargen()
        {
            if (TxtMargen == null)
                return;
            bool hayPrecio = ConversorNumeros.TryParseDecimal(TxtPrecio.Text, out decimal precio) && precio > 0;
            bool hayCosto = ConversorNumeros.TryParseDecimal(TxtCosto.Text, out decimal costo) && costo > 0;
            if (!hayPrecio || !hayCosto)
            {
                TxtMargen.Text = hayPrecio ? "Sin costo cargado: no se puede calcular la ganancia." : "";
                TxtMargen.Foreground = new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#A9A59D"));
                return;
            }
            decimal ganancia = precio - costo;
            TxtMargen.Text = $"Ganancia por unidad: {ganancia:C} ({ganancia / precio * 100:0.#} % del precio)" +
                             (ConversorNumeros.TryParseDecimal(TxtPrecioMayorista.Text, out decimal mayorista) && mayorista > 0
                                 ? $" · al mayorista: {mayorista - costo:C}" : "");
            TxtMargen.Foreground = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(ganancia > 0 ? "#A8C08A" : "#CC8B7E"));
        }

        // Abre la ventana encima de la pantalla desde la que se pidió. Devuelve true si se guardó.
        public static bool Mostrar(DependencyObject desde, Producto producto)
        {
            var ventana = new EditarProductoWindow(producto) { Owner = GetWindow(desde) };
            EscalaPantalla.AjustarDialogo(ventana);
            return ventana.ShowDialog() == true;
        }

        private void TxtPrecio_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_producto == null)
                return;
            bool cambio = ConversorNumeros.TryParseDecimal(TxtPrecio.Text, out decimal precio) && precio != _producto.Precio;
            if (TxtAvisoPrecio != null)
                TxtAvisoPrecio.Visibility = cambio ? Visibility.Visible : Visibility.Collapsed;
            ActualizarMargen();
        }

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            TxtError.Visibility = Visibility.Collapsed;

            if (!ConversorNumeros.TryParseDecimal(TxtPrecio.Text, out decimal precio) || precio <= 0)
            {
                MostrarError("El precio no es válido.");
                return;
            }
            if (!int.TryParse(TxtMinimo.Text.Trim(), out int minimo) || minimo < 0)
            {
                MostrarError("El stock mínimo tiene que ser un número entero, 0 o mayor.");
                return;
            }

            // Costo y precios mayoristas son opcionales: vacío = sin costo / sin precio mayorista
            decimal costo = 0;
            if (TxtCosto.Text.Trim() != "" && (!ConversorNumeros.TryParseDecimal(TxtCosto.Text, out costo) || costo < 0))
            {
                MostrarError("El costo no es válido.");
                return;
            }
            decimal? mayorista = null;
            if (TxtPrecioMayorista.Text.Trim() != "")
            {
                if (!ConversorNumeros.TryParseDecimal(TxtPrecioMayorista.Text, out decimal valor) || valor <= 0)
                {
                    MostrarError("El precio mayorista no es válido.");
                    return;
                }
                mayorista = valor;
            }
            int? desde = null;
            if (TxtCantidadMayorista.Text.Trim() != "")
            {
                if (!int.TryParse(TxtCantidadMayorista.Text.Trim(), out int valor))
                {
                    MostrarError("La cantidad para precio mayorista no es válida.");
                    return;
                }
                desde = valor;
            }

            // Solo se muestra lo que cambia
            string Cambio(string antes, string despues) => antes == despues ? null : $"{antes}  →  {despues}";
            string Plata(decimal? valor) => valor.HasValue && valor > 0 ? $"{valor:C}" : "(sin cargar)";
            var confirmacion = new Confirmacion($"Guardar cambios de {_producto.Codigo}")
                .Dato("Nombre", Cambio(_producto.Nombre, TextoPantalla.Normalizar(CmbNombre.Text)))
                .Dato("Marca", Cambio(_producto.Marca, TextoPantalla.Normalizar(CmbMarca.Text)))
                .Dato("Categoría", Cambio(_producto.Categoria, TextoPantalla.Normalizar(CmbCategoria.Text)))
                .Dato("Precio", Cambio(Plata(_producto.Precio), Plata(precio)))
                .Dato("Precio mayorista", Cambio(Plata(_producto.PrecioMayorista), Plata(mayorista)))
                .Dato("Mayorista desde", Cambio(_producto.CantidadMayorista?.ToString() ?? "-", desde?.ToString() ?? "-"))
                .Dato("Costo", Cambio(Plata(_producto.Costo), Plata(costo)))
                .Dato("Stock mínimo", Cambio(_producto.StockMinimo.ToString(), minimo.ToString()))
                .Aviso(precio != _producto.Precio ? "Los pedidos ya registrados conservan su precio." : null)
                .Boton("✔ Guardar cambios");
            if (confirmacion.Datos.Count == 0)
            {
                DialogResult = false;   // no cambió nada
                return;
            }
            if (!confirmacion.Pedir(this))
                return;

            try
            {
                using var db = new AppDbContext();
                ServicioProductos.Editar(db, _producto.Id, new DatosProducto
                {
                    Nombre = CmbNombre.Text,
                    Marca = CmbMarca.Text,
                    Categoria = CmbCategoria.Text,
                    Precio = precio,
                    StockMinimo = minimo,
                    Costo = costo,
                    PrecioMayorista = mayorista,
                    CantidadMayorista = desde
                });
            }
            catch (InvalidOperationException ex)
            {
                MostrarError(ex.Message);
                return;
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "guardar el producto");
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
