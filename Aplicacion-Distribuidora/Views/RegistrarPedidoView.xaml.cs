using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    public partial class RegistrarPedidoView : UserControl, IVistaActualizable
    {
        private Models.Cliente _clienteSeleccionado;
        private List<DetallePedidoTemp> _detalles = new List<DetallePedidoTemp>();
        private readonly Vendedor _vendedorActual;
        private readonly DispatcherTimer _temporizadorBusqueda;
        private bool _ignorarCambioDeTexto;

        public RegistrarPedidoView(Vendedor vendedorActual)
        {
            InitializeComponent();
            _vendedorActual = vendedorActual;

            _temporizadorBusqueda = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _temporizadorBusqueda.Tick += TemporizadorBusqueda_Tick;

            DpFechaEntrega.DisplayDateStart = DateTime.Today;
            DpFechaEntrega.SelectedDate = DateTime.Today;
            CargarProductos();
        }

        private bool ClienteMayorista => ServicioPrecios.EsMayorista(_clienteSeleccionado);

        // Venta a un cliente no registrado (se le crea un cliente anónimo con código al confirmar)
        private bool EsAnonimo => ChkAnonimo.IsChecked == true;

        private void ChkAnonimo_Cambio(object sender, RoutedEventArgs e)
        {
            PopupSugerencias.IsOpen = false;
            _clienteSeleccionado = null;
            _ignorarCambioDeTexto = true;
            TxtBuscarCliente.Text = "";
            _ignorarCambioDeTexto = false;
            TxtBuscarCliente.IsEnabled = !EsAnonimo;
            BtnBuscarCliente.IsEnabled = !EsAnonimo;

            if (EsAnonimo)
            {
                TxtInfoCliente.Text = $"Se registra como \"{ServicioClientes.NombreAnonimo}\" con un código nuevo " +
                                      $"({ServicioClientes.PrefijoAnonimo}…) que queda guardado con la venta. Precio minorista.";
                TxtInfoCliente.Visibility = Visibility.Visible;
                MostrarTipoCliente("Contado");
                TxtListaPrecios.Text = "Lista: minorista";
            }
            else
            {
                TxtInfoCliente.Visibility = Visibility.Collapsed;
                MostrarTipoCliente(null);
            }

            ServicioPrecios.Recalcular(_detalles, false);
            ActualizarListaProductos();
        }

        // Vuelve a leer los productos (el stock pudo cambiar) sin perder el cliente,
        // los productos ya agregados al pedido ni lo elegido
        public void Actualizar() => CargarProductos();

        private void CargarProductos()
        {
            // Al cambiar la lista se pierde la selección: se recuerda el producto elegido y se vuelve a elegir
            int? productoElegido = (CmbProductos.SelectedItem as Producto)?.Id;
            try
            {
                using (var db = new AppDbContext())
                {
                    var productos = db.Productos
                        .Where(p => p.Activo == true && p.Stock > 0)
                        .ToList();
                    CmbProductos.ItemsSource = productos;
                    CmbProductos.DisplayMemberPath = "NombreCompleto";
                    CmbProductos.SelectedItem = productos.FirstOrDefault(p => p.Id == productoElegido);
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar productos");
            }
        }

        private void BtnBuscarCliente_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtBuscarCliente.Text))
            {
                MessageBox.Show("Ingresá el nombre, apellido o DNI del cliente.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var clientes = BuscarClientes(TxtBuscarCliente.Text);
            if (clientes == null)
                return;

            if (clientes.Count == 0)
            {
                PopupSugerencias.IsOpen = false;
                MessageBox.Show("El cliente no está registrado. Registralo en \"Registrar cliente\" antes de continuar.",
                    "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (clientes.Count == 1)
            {
                SeleccionarCliente(clientes[0]);
                return;
            }

            // Varios clientes coinciden: se muestran para que el usuario elija
            MostrarSugerencias(clientes);
            LstSugerencias.SelectedIndex = 0;
            LstSugerencias.Focus();
        }

        // Devuelve null si hubo un error (ya informado al usuario)
        private List<Cliente> BuscarClientes(string texto)
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    return ServicioClientes.Buscar(db, texto);
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "buscar cliente");
                return null;
            }
        }

        private void SeleccionarCliente(Cliente cliente)
        {
            PopupSugerencias.IsOpen = false;

            // Se avisa si el cliente debe algo, sea de contado (pedidos sin pagar) o de cuenta corriente (saldo)
            var (cantidad, deuda) = DeudaDelCliente(cliente.Id);
            if (deuda > 0)
            {
                var resultado = MessageBox.Show(
                    $"{cliente.NombreCompleto} tiene {cantidad} pedido(s) sin pagar por {deuda:C}. ¿Querés continuar?",
                    "Cliente con deuda",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (resultado == MessageBoxResult.No)
                    return;
            }

            // Se escribe el nombre completo sin que vuelva a abrir las sugerencias
            _ignorarCambioDeTexto = true;
            TxtBuscarCliente.Text = $"{cliente.Nombre} {cliente.Apellido}";
            TxtBuscarCliente.CaretIndex = TxtBuscarCliente.Text.Length;
            _ignorarCambioDeTexto = false;

            _clienteSeleccionado = cliente;
            // El tipo de cliente no se repite acá: ya se muestra en su propio campo
            TxtInfoCliente.Text = $"Cliente: {cliente.NombreCompleto} | DNI: {cliente.DNI}";
            TxtInfoCliente.Visibility = Visibility.Visible;
            MostrarTipoCliente(cliente.FormaDePago);

            // Los precios dependen de la lista del cliente: se recalcula lo que ya se agregó
            ServicioPrecios.Recalcular(_detalles, ClienteMayorista);
            ActualizarListaProductos();
        }

        // Pedidos sin pagar del cliente y su total. Si no se puede consultar, no se avisa (no impide seguir).
        private static (int Cantidad, decimal Total) DeudaDelCliente(int clienteId)
        {
            try
            {
                using var db = new AppDbContext();
                return ServicioPagos.DeudaDe(db, clienteId);
            }
            catch
            {
                return (0, 0);
            }
        }

        // El tipo de cliente se muestra pero no se elige: sale del cliente seleccionado.
        // Para los de contado aparece además la opción de cobrar en el momento.
        private void MostrarTipoCliente(string tipo)
        {
            TxtTipoCliente.Text = tipo == null ? "Elegí un cliente" : TextoPantalla.Mostrar(tipo);
            TxtTipoCliente.Foreground = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(tipo == null ? "#7A766F" : "#E6E1D8"));

            PanelCobro.Visibility = tipo == "Contado" ? Visibility.Visible : Visibility.Collapsed;
            // Un cliente no registrado no puede quedar debiendo: tiene que elegir cómo paga
            ItemCobroDespues.Visibility = EsAnonimo ? Visibility.Collapsed : Visibility.Visible;
            CmbCobro.SelectedIndex = EsAnonimo ? 1 : 0;
            MostrarDireccionEntrega();

            // Corto, al lado del título "Tipo de cliente"; la explicación, al pasar el mouse
            TxtListaPrecios.Text = tipo == null ? ""
                : ClienteMayorista ? "Lista: mayorista"
                : "Lista: minorista";
            TxtListaPrecios.ToolTip = tipo == null || ClienteMayorista ? null
                : "Los productos con precio por cantidad bajan solos al llegar a esa cantidad.";
        }

        private void MostrarSugerencias(List<Cliente> clientes)
        {
            LstSugerencias.ItemsSource = clientes;
            PopupSugerencias.IsOpen = clientes.Count > 0;
        }

        // Mientras se escribe, se espera un instante antes de consultar la base
        // para no hacer una consulta por cada tecla
        private void TxtBuscarCliente_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_ignorarCambioDeTexto)
                return;

            // Si se cambia el texto, el cliente elegido antes deja de valer
            if (_clienteSeleccionado != null)
            {
                _clienteSeleccionado = null;
                TxtInfoCliente.Visibility = Visibility.Collapsed;
                MostrarTipoCliente(null);
                ServicioPrecios.Recalcular(_detalles, false);
                ActualizarListaProductos();
            }

            _temporizadorBusqueda.Stop();
            if (string.IsNullOrWhiteSpace(TxtBuscarCliente.Text))
            {
                PopupSugerencias.IsOpen = false;
                return;
            }
            _temporizadorBusqueda.Start();
        }

        private void TemporizadorBusqueda_Tick(object sender, EventArgs e)
        {
            _temporizadorBusqueda.Stop();

            var clientes = BuscarClientes(TxtBuscarCliente.Text);
            if (clientes != null)
                MostrarSugerencias(clientes);
        }

        // Flecha abajo: pasa a la lista de sugerencias. Enter: busca. Escape: cierra la lista.
        private void TxtBuscarCliente_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Down && PopupSugerencias.IsOpen && LstSugerencias.Items.Count > 0)
            {
                LstSugerencias.SelectedIndex = 0;
                if (LstSugerencias.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem primero)
                    primero.Focus();
                else
                    LstSugerencias.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                _temporizadorBusqueda.Stop();
                BtnBuscarCliente_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                PopupSugerencias.IsOpen = false;
                e.Handled = true;
            }
        }

        private void LstSugerencias_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (LstSugerencias.SelectedItem is Cliente cliente)
                SeleccionarCliente(cliente);
        }

        private void LstSugerencias_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && LstSugerencias.SelectedItem is Cliente cliente)
            {
                SeleccionarCliente(cliente);
                TxtBuscarCliente.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                PopupSugerencias.IsOpen = false;
                TxtBuscarCliente.Focus();
                e.Handled = true;
            }
        }

        private void BtnAgregarProducto_Click(object sender, RoutedEventArgs e)
        {
            if (CmbProductos.SelectedItem == null)
            {
                MessageBox.Show("Seleccioná un producto.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(TxtCantidad.Text, out int cantidad) || cantidad <= 0)
            {
                MessageBox.Show("Ingresá una cantidad válida.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var producto = (Producto)CmbProductos.SelectedItem;

            try
            {
                ServicioPedidos.AgregarProducto(_detalles, producto, cantidad, clienteMayorista: ClienteMayorista);
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ActualizarListaProductos();
        }

        private void BtnQuitarProducto_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is DetallePedidoTemp detalle)
            {
                _detalles.Remove(detalle);
                ActualizarListaProductos();
            }
        }

        private void ActualizarListaProductos()
        {
            DgProductosPedido.ItemsSource = null;
            DgProductosPedido.ItemsSource = _detalles;
            TxtTotal.Text = _detalles.Count == 0 ? "" : $"Total: {_detalles.Sum(d => d.Subtotal):C}";
            ActualizarAvisoStock();
        }

        // Avisa qué productos del pedido quedan en su stock mínimo o por debajo si se confirma
        private void ActualizarAvisoStock()
        {
            var productos = (CmbProductos.ItemsSource as IEnumerable<Producto>)?.ToDictionary(p => p.Id)
                            ?? new Dictionary<int, Producto>();

            var bajos = _detalles
                .Where(d => productos.ContainsKey(d.ProductoId))
                .Select(d => (Producto: productos[d.ProductoId], Quedan: productos[d.ProductoId].Stock - d.Cantidad))
                .Where(x => x.Quedan <= x.Producto.StockMinimo)
                .Select(x => $"{x.Producto.NombreCompleto} (quedan {x.Quedan}, mínimo {x.Producto.StockMinimo})")
                .ToList();

            TxtAvisoStock.Text = bajos.Count == 0 ? ""
                : "⚠ Con este pedido se está por acabar: " + string.Join("; ", bajos) + ".";
            TxtAvisoStock.Visibility = bajos.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private bool EsEnvio => (CmbTipoEntrega.SelectedItem as ComboBoxItem)?.Tag as string == "Envio";

        // La dirección de entrega solo se puede escribir en los envíos (es opcional)
        private void CmbTipoEntrega_SelectionChanged(object sender, SelectionChangedEventArgs e) => MostrarDireccionEntrega();

        private void MostrarDireccionEntrega()
        {
            if (TxtDireccionEntrega == null)
                return;
            TxtDireccionEntrega.IsEnabled = EsEnvio;
            if (!EsEnvio)
                TxtDireccionEntrega.Text = "";
            TxtAyudaDireccion.Text = !EsEnvio
                ? "Elegí \"Envío\" para cargar una dirección"
                : !EsAnonimo && !string.IsNullOrWhiteSpace(_clienteSeleccionado?.Direccion)
                    ? $"Si la dejás vacía se lleva a: {_clienteSeleccionado.Direccion}"
                    : "Adónde se lleva el pedido (opcional)";
        }

        private void BtnConfirmar_Click(object sender, RoutedEventArgs e)
        {
            bool anonimo = EsAnonimo;
            if (_clienteSeleccionado == null && !anonimo)
            {
                MessageBox.Show("Buscá y seleccioná un cliente, o marcá \"Cliente no registrado\".", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (_detalles.Count == 0)
            {
                MessageBox.Show("Agregá al menos un producto al pedido.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (CmbTipoEntrega.SelectedItem == null)
            {
                MessageBox.Show("Seleccioná el tipo de entrega.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Solo los clientes de contado pueden pagar en el momento (el combo no se ve para los demás)
            string cobro = PanelCobro.Visibility == Visibility.Visible
                ? (CmbCobro.SelectedItem as ComboBoxItem)?.Tag as string
                : null;
            if (anonimo && string.IsNullOrEmpty(cobro))
            {
                MessageBox.Show("Un cliente no registrado paga en el momento: elegí efectivo o transferencia.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var entrega = DpFechaEntrega.SelectedDate ?? DateTime.Today;
            if (entrega.Date < DateTime.Today)
            {
                MessageBox.Show("La fecha de entrega no puede ser anterior a hoy.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var confirmacion = new Confirmacion("Registrar pedido")
                .Dato("Cliente", anonimo
                    ? $"{ServicioClientes.NombreAnonimo} (no registrado: se le asigna un código nuevo)"
                    : $"{_clienteSeleccionado.NombreCompleto} (DNI {_clienteSeleccionado.DNI})")
                .Dato("Tipo de cliente", TextoPantalla.Mostrar(anonimo ? "Contado" : _clienteSeleccionado.FormaDePago))
                .Dato("Lista de precios", anonimo ? ListasPrecios.Minorista : _clienteSeleccionado.ListaPrecios)
                .Dato("Entrega", $"{(CmbTipoEntrega.SelectedItem as ComboBoxItem)?.Content} · {entrega:dddd dd/MM/yyyy}")
                .Dato("Dirección de entrega", EsEnvio ? TxtDireccionEntrega.Text.Trim() : null)
                .Dato("Productos", $"{_detalles.Count} producto(s), {_detalles.Sum(d => d.Cantidad)} unidades")
                .Dato("Cobro", string.IsNullOrEmpty(cobro)
                    ? (_clienteSeleccionado.FormaDePago == "CuentaCorriente" ? "Se suma a su cuenta corriente" : "Se cobra después")
                    : $"Paga ahora: {cobro}")
                .Lineas(_detalles.Select(d => $"{d.Cantidad} × {d.NombreProducto} — {d.PrecioUnitario:C} c/u = {d.Subtotal:C}" +
                                              (d.EsPrecioMayorista ? " (mayorista)" : "")))
                .Total($"Total: {_detalles.Sum(d => d.Subtotal):C}")
                .Aviso(TxtAvisoStock.Visibility == Visibility.Visible ? TxtAvisoStock.Text.TrimStart('⚠', ' ') : null)
                .Boton("✔ Registrar pedido");
            if (!confirmacion.Pedir(this))
                return;

            try
            {
                using (var db = new AppDbContext())
                {
                    string cobrarCon = cobro;
                    string tipoEntrega = (string)(CmbTipoEntrega.SelectedItem as ComboBoxItem).Tag;
                    string direccion = EsEnvio ? TxtDireccionEntrega.Text : null;

                    var pedido = anonimo
                        ? ServicioPedidos.RegistrarAnonimo(db, _vendedorActual.Id, tipoEntrega, _detalles, cobrarCon,
                            DpFechaEntrega.SelectedDate ?? DateTime.Today, direccion)
                        : ServicioPedidos.Registrar(db,
                            _clienteSeleccionado.Id,
                            _vendedorActual.Id,
                            tipoEntrega,
                            _detalles,
                            string.IsNullOrEmpty(cobrarCon) ? null : cobrarCon,
                            DpFechaEntrega.SelectedDate ?? DateTime.Today,
                            direccion);

                    string codigo = anonimo ? db.Clientes.Find(pedido.ClienteId)?.Codigo : null;
                    MessageBox.Show($"Pedido registrado correctamente. N° de Pedido: {pedido.Id}" +
                                    (codigo == null ? "" : $"\nCliente no registrado: código {codigo}") +
                                    $"\nEntrega: {pedido.FechaEntrega:dddd dd/MM/yyyy}" +
                                    (string.IsNullOrEmpty(cobrarCon) ? "" : $"\nPago registrado: {pedido.Total:C} ({cobrarCon})."),
                        "Éxito", MessageBoxButton.OK, MessageBoxImage.Information);
                    LimpiarFormulario();
                }
            }
            catch (InvalidOperationException ex)
            {
                // Si cambió algún precio, la lista ya viene actualizada: se muestra con los precios nuevos
                ActualizarListaProductos();
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "registrar el pedido");
            }
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e)
        {
            LimpiarFormulario();
        }

        private void LimpiarFormulario()
        {
            _clienteSeleccionado = null;
            _detalles.Clear();

            ChkAnonimo.IsChecked = false;
            TxtBuscarCliente.Text = "";
            TxtInfoCliente.Visibility = Visibility.Collapsed;
            MostrarTipoCliente(null);
            CmbTipoEntrega.SelectedItem = null;
            MostrarDireccionEntrega();
            DpFechaEntrega.SelectedDate = DateTime.Today;
            CmbProductos.SelectedItem = null;
            TxtCantidad.Text = "1";
            DgProductosPedido.ItemsSource = null;
            TxtTotal.Text = "";
            TxtAvisoStock.Visibility = Visibility.Collapsed;

            // Se recargan los productos porque el stock pudo haber cambiado
            CargarProductos();
        }
    }
}