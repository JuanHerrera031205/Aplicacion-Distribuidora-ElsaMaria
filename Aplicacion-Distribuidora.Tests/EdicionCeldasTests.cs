using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Aplicacion_Distribuidora.Views;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Columnas editables de las tablas (Cantidad en Modificar pedido, Mínimo en Stock).
    // Antes no se podían editar: el enlace era de solo lectura (Mode=OneWay) y la tabla bloqueaba la celda.
    [Collection("BaseDeDatos")]
    public class EdicionCeldasTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public EdicionCeldasTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private static readonly object Candado = new object();

        private static void EnHiloWpf(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    lock (Candado)
                    {
                        ProteccionDatosReales.CrearApp();
                    }
                    accion();
                }
                catch (Exception ex) { error = ex; }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null) throw new Exception(error.ToString(), error);
        }

        private static void Esperar() =>
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static Window Abrir(UserControl vista)
        {
            var ventana = new Window { Content = vista, Width = 1300, Height = 900, Left = -20000, Top = -20000, ShowInTaskbar = false };
            ventana.Show();
            ventana.UpdateLayout();
            Esperar();
            return ventana;
        }

        // Un clic en la celda (como el mouse), escribir el número y Enter.
        // Devuelve el campo de edición para revisar cómo se ve.
        private static TextBox EditarConUnClic(DataGrid tabla, DataGridColumn columna, string valor)
        {
            Window.GetWindow(tabla).Activate();
            tabla.UpdateLayout();
            var contenido = columna.GetCellContent(tabla.Items[0]);
            Assert.NotNull(contenido);

            var clic = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                // Como el mouse real: WPF lo convierte en PreviewMouseLeftButtonDown en cada elemento del camino
                RoutedEvent = UIElement.PreviewMouseDownEvent,
                Source = contenido
            };
            contenido.RaiseEvent(clic);
            Esperar();

            var campo = Assert.IsType<TextBox>(columna.GetCellContent(tabla.Items[0]));
            Assert.Equal(campo.Text, campo.SelectedText);   // el número queda seleccionado para reemplazarlo
            campo.Text = valor;
            Assert.True(tabla.CommitEdit(DataGridEditingUnit.Row, true));
            Esperar();
            return campo;
        }

        private static void ControlarAspecto(TextBox campo)
        {
            // Oscuro como el resto de la pantalla, no el blanco de Windows
            Assert.NotEqual(Colors.Black, Assert.IsType<SolidColorBrush>(campo.Foreground).Color);
            Assert.NotEqual(Colors.White, Assert.IsType<SolidColorBrush>(campo.Background).Color);
        }

        [Fact]
        public void ModificarPedido_CantidadSeEditaConUnClic()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 2);
            int pedidoId;
            using (var db = _bd.NuevoContexto())
                pedidoId = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Envio", detalles).Id;

            EnHiloWpf(() =>
            {
                var vista = new ModificarPedidoView(vendedor);
                var ventana = Abrir(vista);
                Assert.True(vista.CargarPedido(pedidoId));
                Esperar();

                var tabla = (DataGrid)vista.FindName("DgLineas");
                var campo = EditarConUnClic(tabla, (DataGridColumn)vista.FindName("ColumnaCantidad"), "5");
                ControlarAspecto(campo);

                Assert.Equal(5, ((DetallePedidoTemp)tabla.Items[0]).Cantidad);
                Assert.Contains("500", ((TextBlock)vista.FindName("TxtTotalNuevo")).Text);
                Assert.True(((Button)vista.FindName("BtnGuardar")).IsEnabled);
                ventana.Close();
            });
        }

        [Fact]
        public void Stock_MinimoSeEditaConUnClicYSeGuarda()
        {
            var producto = _bd.CrearProducto("A1", 100, 10);

            EnHiloWpf(() =>
            {
                var vista = new StockView();
                var ventana = Abrir(vista);
                var campo = EditarConUnClic((DataGrid)vista.FindName("DgProductos"), (DataGridColumn)vista.FindName("ColumnaMinimo"), "7");
                ControlarAspecto(campo);
                ventana.Close();
            });

            using var db = _bd.NuevoContexto();
            Assert.Equal(7, db.Productos.Find(producto.Id).StockMinimo);
        }
    }
}
