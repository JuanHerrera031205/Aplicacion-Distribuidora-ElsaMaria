using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    public partial class RegistrarProductoView : UserControl, IVistaActualizable
    {
        private readonly List<IngresoProductoTemp> _ingreso = new List<IngresoProductoTemp>();

        // Todos los productos de la base (incluidos los dados de baja), para detectar si uno ya existe.
        // La lista de productos registrados está en la pantalla Stock.
        private List<Producto> _productos = new List<Producto>();

        // Cuenta con la que se inició sesión: queda en el historial de stock de cada ingreso
        private readonly Vendedor _vendedorActual;

        public RegistrarProductoView(Vendedor vendedorActual = null)
        {
            InitializeComponent();
            _vendedorActual = vendedorActual;
            CargarDatos();
            ActualizarListaIngreso();
        }

        // Vuelve a leer los productos y proveedores sin borrar lo escrito ni la lista de la compra
        public void Actualizar() => CargarDatos();

        // Opción para comprar sin elegir proveedor
        private static readonly Proveedor SinProveedor = new Proveedor { Id = 0, Nombre = "(Sin proveedor)" };

        private void CargarDatos()
        {
            // Cambiar las opciones de un ComboBox editable puede borrar lo escrito: se guarda y se repone
            string nombre = CmbNombre.Text, marca = CmbMarca.Text, categoria = CmbCategoria.Text;
            int proveedorElegido = (CmbProveedor.SelectedItem as Proveedor)?.Id ?? 0;
            try
            {
                using (var db = new AppDbContext())
                {
                    var proveedores = new List<Proveedor> { SinProveedor };
                    proveedores.AddRange(ServicioProveedores.Activos(db));
                    CmbProveedor.ItemsSource = proveedores;
                    CmbProveedor.SelectedItem = proveedores.FirstOrDefault(p => p.Id == proveedorElegido) ?? SinProveedor;

                    _productos = db.Productos.OrderBy(p => p.Nombre).ToList();
                    CmbNombre.ItemsSource = ServicioProductos.NombresRegistrados(db);
                    CmbMarca.ItemsSource = ServicioProductos.MarcasRegistradas(db);
                    CmbCategoria.ItemsSource = ServicioProductos.Categorias(db);
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar productos");
            }

            CmbNombre.Text = nombre;
            CmbMarca.Text = marca;
            CmbCategoria.Text = categoria;
        }

        private Producto BuscarExistente(string nombre, string marca) =>
            _productos.FirstOrDefault(p => ServicioProductos.MismoProducto(p.Nombre, p.Marca, nombre, marca));

        // Al escribir nombre y marca se avisa si el producto ya existe o si es nuevo
        private void NombreOMarca_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(CmbNombre.Text) || string.IsNullOrWhiteSpace(CmbMarca.Text))
            {
                TxtInfoProducto.Visibility = Visibility.Collapsed;
                return;
            }

            var existente = BuscarExistente(CmbNombre.Text, CmbMarca.Text);
            if (existente != null)
            {
                string info = $"✔ Este producto ya existe (código {existente.Codigo}, stock {existente.Stock}). " +
                              "La cantidad que ingreses se sumará a su stock.";
                if (!existente.Activo)
                    info += " Estaba dado de baja: se volverá a activar.";

                MostrarInfo(info, "#A8C08A");

                // La categoría es la del producto; el precio se propone, pero se puede cambiar
                CmbCategoria.Text = existente.Categoria;
                if (string.IsNullOrWhiteSpace(TxtStockMinimo.Text))
                    TxtStockMinimo.Text = existente.StockMinimo.ToString();
                if (string.IsNullOrWhiteSpace(TxtPrecio.Text))
                    TxtPrecio.Text = existente.Precio.ToString("0.##", CultureInfo.CurrentCulture);
                if (string.IsNullOrWhiteSpace(TxtCosto.Text) && existente.Costo > 0)
                    TxtCosto.Text = existente.Costo.ToString("0.##", CultureInfo.CurrentCulture);
            }
            else
            {
                MostrarInfo("✚ Producto nuevo: al guardar se le asignará un código automático.", "#8FAFC4");
            }
        }

        private void MostrarInfo(string texto, string color)
        {
            TxtInfoProducto.Text = texto;
            TxtInfoProducto.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            TxtInfoProducto.Visibility = Visibility.Visible;
        }

        private void Campo_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                BtnAgregar_Click(sender, e);
                e.Handled = true;
            }
        }

        private void BtnAgregar_Click(object sender, RoutedEventArgs e)
        {
            if (!ConversorNumeros.TryParseDecimal(TxtCosto.Text, out decimal costo) || costo <= 0)
            {
                MessageBox.Show("Ingresá el costo por unidad (lo que le pagaste al proveedor).", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!ConversorNumeros.TryParseDecimal(TxtPrecio.Text, out decimal precio) || precio <= 0)
            {
                MessageBox.Show("El precio ingresado no es válido.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(TxtCantidad.Text.Trim(), out int cantidad) || cantidad <= 0)
            {
                MessageBox.Show("La cantidad ingresada no es válida.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            int? stockMinimo = null;
            if (!string.IsNullOrWhiteSpace(TxtStockMinimo.Text))
            {
                if (!int.TryParse(TxtStockMinimo.Text.Trim(), out int minimo) || minimo < 0)
                {
                    MessageBox.Show("El stock mínimo no es válido.", "Atención",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                stockMinimo = minimo;
            }

            // Vender por debajo del costo casi siempre es un error de tipeo: se pregunta
            if (costo >= precio)
            {
                var respuesta = MessageBox.Show(
                    $"El costo ({costo:C}) es igual o mayor que el precio de venta ({precio:C}): se vendería sin ganancia.\n\n¿Agregarlo igual?",
                    "Revisá los precios", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                if (respuesta != MessageBoxResult.Yes)
                    return;
            }

            var existente = BuscarExistente(CmbNombre.Text, CmbMarca.Text);
            var ingreso = new IngresoProductoTemp
            {
                StockMinimo = stockMinimo,
                // Si ya existe se usan el nombre y la marca tal como están guardados
                Nombre = existente?.Nombre ?? CmbNombre.Text,
                Marca = existente?.Marca ?? CmbMarca.Text,
                Categoria = CmbCategoria.Text,
                Precio = precio,
                Costo = costo,
                Cantidad = cantidad,
                CodigoExistente = existente?.Codigo,
                StockActual = existente?.Stock
            };

            try
            {
                ServicioProductos.AgregarALista(_ingreso, ingreso);
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ActualizarListaIngreso();

            // Se dejan marca y categoría, porque suelen ingresar varios productos de la misma marca
            CmbNombre.Text = "";
            TxtPrecio.Text = "";
            TxtCosto.Text = "";
            TxtCantidad.Text = "";
            TxtStockMinimo.Text = "";
            TxtInfoProducto.Visibility = Visibility.Collapsed;
            CmbNombre.Focus();
        }

        private void ActualizarListaIngreso()
        {
            DgIngreso.ItemsSource = null;
            DgIngreso.ItemsSource = _ingreso;
            TxtListaVacia.Visibility = _ingreso.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            int nuevos = _ingreso.Count(i => i.CodigoExistente == null);
            int reposiciones = _ingreso.Count - nuevos;
            TxtResumen.Text = _ingreso.Count == 0
                ? ""
                : $"{_ingreso.Count} producto(s): {nuevos} nuevo(s), {reposiciones} reposición(es) · " +
                  $"{_ingreso.Sum(i => i.Cantidad)} unidades · Total de la compra: {_ingreso.Sum(i => i.Subtotal):C}";
        }

        private void BtnQuitar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is IngresoProductoTemp ingreso)
            {
                _ingreso.Remove(ingreso);
                ActualizarListaIngreso();
            }
        }

        private void BtnVaciar_Click(object sender, RoutedEventArgs e)
        {
            if (_ingreso.Count == 0)
                return;

            var respuesta = MessageBox.Show("¿Quitar todos los productos de la lista? No se guardará nada.",
                "Vaciar lista", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (respuesta != MessageBoxResult.Yes)
                return;

            _ingreso.Clear();
            ActualizarListaIngreso();
        }

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            if (_ingreso.Count == 0)
            {
                MessageBox.Show("Agregá al menos un producto a la lista.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var elegido = CmbProveedor.SelectedItem as Proveedor;
            string pagoCon = (CmbPagoProveedor.SelectedItem as ComboBoxItem)?.Tag as string;
            if (string.IsNullOrEmpty(pagoCon)) pagoCon = null;
            var confirmacion = new Confirmacion("Registrar compra")
                .Dato("Proveedor", elegido?.Nombre ?? SinProveedor.Nombre)
                .Dato("Comprobante", TxtComprobante.Text.Trim())
                .Dato("Pago al proveedor", pagoCon == null
                    ? "Queda debiendo (se paga después en Historial de compras)"
                    : $"{pagoCon}: sale de la caja de hoy")
                .Dato("Productos", $"{_ingreso.Count} producto(s), {_ingreso.Sum(i => i.Cantidad)} unidades " +
                                   $"({_ingreso.Count(i => i.CodigoExistente == null)} nuevo(s))")
                .Lineas(_ingreso.Select(i => $"{i.Cantidad} × {i.Nombre} - {i.Marca} — costo {i.Costo:C} = {i.Subtotal:C} · venta {i.Precio:C}"))
                .Total($"Total de la compra: {_ingreso.Sum(i => i.Subtotal):C}")
                .Aviso(_ingreso.Any(i => i.Costo >= i.Precio) ? "Hay productos con un costo igual o mayor que su precio de venta." : null)
                .Boton("✔ Guardar compra");
            if (!confirmacion.Pedir(this))
                return;

            try
            {
                using (var db = new AppDbContext())
                {
                    var proveedor = CmbProveedor.SelectedItem as Proveedor;
                    int? proveedorId = proveedor == null || proveedor.Id == 0 ? null : proveedor.Id;
                    var guardados = ServicioProductos.RegistrarIngreso(db, _ingreso, _vendedorActual?.Id,
                        proveedorId, TxtComprobante.Text, pagoCon);

                    var lineas = guardados.Select(p => $"  {p.Codigo}  {p.NombreCompleto} — stock: {p.Stock}");
                    MessageBox.Show("Compra guardada correctamente.\n" +
                                    (pagoCon == null ? "Quedó debiendo al proveedor.\n\n" : $"Pago al proveedor registrado en la caja ({pagoCon.ToLower()}).\n\n") +
                                    string.Join("\n", lineas),
                        "Éxito", MessageBoxButton.OK, MessageBoxImage.Information);
                }

                TxtComprobante.Text = "";
                _ingreso.Clear();
                ActualizarListaIngreso();
                CargarDatos();
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "guardar la compra");
            }
        }
    }
}
