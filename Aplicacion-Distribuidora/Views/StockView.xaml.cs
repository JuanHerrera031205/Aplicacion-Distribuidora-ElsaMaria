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
    // Lista de productos con su stock. Reemplaza a "Consultar stock" y a la lista que había en Registrar productos.
    public partial class StockView : UserControl, IVistaActualizable
    {
        // Todos los productos, incluidos los dados de baja (se muestran solo si se marca "Mostrar dados de baja")
        private List<Producto> _productos = new List<Producto>();

        public StockView()
        {
            InitializeComponent();
            CargarProductos();
        }

        // Al volver a esta pantalla se leen otra vez los productos (el stock pudo cambiar), sin borrar la búsqueda
        public void Actualizar() => CargarProductos();

        private void CargarProductos()
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    _productos = db.Productos.OrderBy(p => p.Nombre).ThenBy(p => p.Marca).ToList();
                }
            }
            catch (Exception ex)
            {
                _productos = new List<Producto>();
                Errores.Mostrar(ex, "cargar productos");
            }

            Filtrar();
        }

        private void Filtro_Cambio(object sender, RoutedEventArgs e)
        {
            Filtrar();
        }

        // Con el buscador vacío muestra todos los productos
        private void Filtrar()
        {
            bool verBajas = ChkVerBajas.IsChecked == true;
            bool soloBajos = ChkSoloBajos.IsChecked == true;
            var visibles = _productos
                .Where(p => p.Activo || verBajas)
                .Where(p => !soloBajos || p.StockBajo)
                .Where(p => TextoPantalla.Coincide(TxtBuscar.Text, p.Codigo, p.Nombre, p.Marca))
                .ToList();

            DgProductos.ItemsSource = visibles;
            TxtListaVacia.Visibility = visibles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            // El aviso cuenta todos los productos activos, no solo los de la búsqueda
            int sinStock = _productos.Count(p => p.Activo && p.Stock <= 0);
            int bajos = _productos.Count(p => p.StockBajo) - sinStock;
            var partes = new List<string>();
            if (sinStock > 0) partes.Add($"{sinStock} sin stock");
            if (bajos > 0) partes.Add($"{bajos} con stock bajo");
            TxtAvisoStock.Text = partes.Count == 0 ? "" : "⚠ " + string.Join(" y ", partes) + ".";
            TxtAvisoStock.Visibility = partes.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        // Se terminó de editar el mínimo de un producto (doble clic en la columna Mínimo)
        private void DgProductos_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction != DataGridEditAction.Commit || e.Column != ColumnaMinimo
                || e.Row.Item is not Producto producto || e.EditingElement is not TextBox campo)
                return;

            if (!int.TryParse(campo.Text.Trim(), out int minimo) || minimo < 0)
            {
                MessageBox.Show("El mínimo tiene que ser un número entero, 0 o mayor.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                e.Cancel = true;
                return;
            }

            try
            {
                using (var db = new AppDbContext())
                {
                    ServicioProductos.CambiarStockMinimo(db, producto.Id, minimo);
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "guardar el mínimo");
            }

            // Se recarga después de que la tabla termine la edición (recargar durante la edición no se permite)
            Dispatcher.BeginInvoke(new Action(CargarProductos));
        }

        private void BtnReactivar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is not Producto producto)
                return;

            try
            {
                using (var db = new AppDbContext())
                {
                    ServicioProductos.Reactivar(db, producto.Id);
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "reactivar");
            }

            CargarProductos();
        }

        private void BtnEliminar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is not Producto producto)
                return;

            try
            {
                using (var db = new AppDbContext())
                {
                    if (ServicioProductos.TieneVentas(db, producto.Id))
                    {
                        // Borrarlo eliminaría también las líneas de los pedidos donde se vendió
                        var respuesta = MessageBox.Show(
                            $"\"{producto.NombreCompleto}\" ({producto.Codigo}) figura en pedidos ya registrados, " +
                            "así que no se puede borrar sin perder el historial de esos pedidos.\n\n" +
                            "¿Querés darlo de baja? Dejará de aparecer en el stock y al registrar pedidos.",
                            "Dar de baja producto", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);

                        if (respuesta != MessageBoxResult.Yes)
                            return;

                        ServicioProductos.DarDeBaja(db, producto.Id);
                    }
                    else
                    {
                        var respuesta = MessageBox.Show(
                            $"¿Eliminar definitivamente \"{producto.NombreCompleto}\", código {producto.Codigo}?\n\n" +
                            "Se borrará el producto y su código de la base de datos. Esta acción no se puede deshacer.",
                            "Eliminar producto", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);

                        if (respuesta != MessageBoxResult.Yes)
                            return;

                        ServicioProductos.Eliminar(db, producto.Id);
                    }
                }
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "eliminar");
            }

            CargarProductos();
        }
    }
}
