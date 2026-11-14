using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Views
{
    // Modificar un pedido que todavía no salió del depósito. Las reglas (stock, precios, pagos) están en
    // ServicioPedidos.Modificar: la pantalla solo arma la lista nueva y muestra cómo queda antes de guardar.
    public partial class ModificarPedidoView : UserControl, IVistaActualizable
    {
        private readonly Vendedor _vendedorActual;

        private List<FilaPedido> _pedidos = new List<FilaPedido>();

        // Pedido que se está modificando, tal como está guardado
        private Pedido _pedido;
        private Dictionary<int, int> _originales = new Dictionary<int, int>();   // producto → cantidad guardada
        private decimal _cobrado;

        // Cómo va quedando (todavía sin guardar)
        private List<DetallePedidoTemp> _lineas = new List<DetallePedidoTemp>();

        // Todos los productos (también los dados de baja que ya estaban en el pedido), para saber el stock
        private Dictionary<int, Producto> _productos = new Dictionary<int, Producto>();

        // Mientras se elige un pedido en la lista por código, no se pregunta por cambios sin guardar
        private bool _seleccionandoDesdeCodigo;

        // Se guardaron los cambios de un pedido (la ventana principal puede volver a Estado de pedidos)
        public event Action<int> PedidoGuardado;

        public ModificarPedidoView(Vendedor vendedorActual)
        {
            InitializeComponent();
            _vendedorActual = vendedorActual;
            CargarPedidos();
        }

        // Vuelve a leer la lista. Si el pedido que se estaba modificando ya no se puede modificar, se descarta;
        // si se puede, se conservan los cambios que se venían haciendo y solo se actualiza el stock.
        public void Actualizar()
        {
            CargarPedidos();
            if (_pedido == null)
                return;

            if (!_pedidos.Any(p => p.Id == _pedido.Id))
            {
                // Solo se avisa si se pierden cambios sin guardar; si el pedido solo había quedado abierto
                // de una visita anterior, se cierra sin molestar
                if (HayCambios())
                    MessageBox.Show($"El pedido N° {_pedido.Id} ya no se puede modificar (cambió de estado o se canceló). " +
                                    "Los cambios sin guardar se descartaron.",
                        "Modificar pedido", MessageBoxButton.OK, MessageBoxImage.Information);
                OcultarEdicion();
                return;
            }
            CargarProductos();
            ActualizarLineas();
        }

        // Abre directamente un pedido (desde "Estado e historial de pedidos" → "Modificar pedido").
        // Devuelve false si no se abrió (el usuario no quiso descartar otros cambios, o ya no se puede modificar).
        public bool CargarPedido(int pedidoId)
        {
            if (_pedido?.Id == pedidoId)
                return true;
            if (!ConfirmarDescartar())
                return false;

            TxtBuscar.Text = "";
            CargarPedidos();
            AbrirPedido(pedidoId);
            return _pedido?.Id == pedidoId;
        }

        private void CargarPedidos()
        {
            try
            {
                using var db = new AppDbContext();
                _pedidos = db.Pedidos
                    // Condición escrita a mano (no EstadosModificables.Contains): con MySQL, Contains sobre una lista
                    // de textos se traduce a JSON_TABLE, que depende de la versión del servidor
                    .Where(p => p.Estado == "Registrado" || p.Estado == "EnPreparacion")
                    .OrderByDescending(p => p.Fecha)
                    .Select(p => new FilaPedido
                    {
                        Id = p.Id,
                        Cliente = p.Cliente.Nombre + " " + p.Cliente.Apellido,
                        Fecha = p.Fecha,
                        TipoEntrega = p.TipoEntrega,
                        FormaDePago = p.FormaDePago,
                        Estado = p.Estado,
                        Total = p.Total
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                _pedidos = new List<FilaPedido>();
                Errores.Mostrar(ex, "cargar pedidos");
            }

            FiltrarPedidos();
        }

        private void FiltrarPedidos()
        {
            var visibles = _pedidos.Where(p => TextoPantalla.CoincidePedido(TxtBuscar.Text, p.Id, p.Cliente)).ToList();

            _seleccionandoDesdeCodigo = true;
            DgPedidos.ItemsSource = visibles;
            DgPedidos.SelectedItem = visibles.FirstOrDefault(p => p.Id == _pedido?.Id);
            _seleccionandoDesdeCodigo = false;

            TxtListaVacia.Visibility = visibles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void TxtBuscar_TextChanged(object sender, TextChangedEventArgs e) => FiltrarPedidos();

        private void BtnActualizar_Click(object sender, RoutedEventArgs e) => Actualizar();

        private void DgPedidos_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_seleccionandoDesdeCodigo || DgPedidos.SelectedItem is not FilaPedido fila || fila.Id == _pedido?.Id)
                return;

            if (!ConfirmarDescartar())
            {
                // Se vuelve a marcar el pedido que se estaba modificando
                _seleccionandoDesdeCodigo = true;
                DgPedidos.SelectedItem = (DgPedidos.ItemsSource as IEnumerable<FilaPedido>)?.FirstOrDefault(p => p.Id == _pedido?.Id);
                _seleccionandoDesdeCodigo = false;
                return;
            }

            AbrirPedido(fila.Id);
        }

        private void AbrirPedido(int pedidoId)
        {
            try
            {
                using var db = new AppDbContext();
                var pedido = db.Pedidos
                    .Include(p => p.Cliente)
                    .Include(p => p.Detalles).ThenInclude(d => d.Producto)
                    .FirstOrDefault(p => p.Id == pedidoId);

                if (pedido == null || !ServicioPedidos.SePuedeModificar(pedido.Estado))
                {
                    MessageBox.Show(pedido == null
                            ? "El pedido ya no existe."
                            : $"Un pedido en estado \"{ServicioPedidos.NombreEstado(pedido.Estado)}\" ya no se puede modificar.",
                        "Modificar pedido", MessageBoxButton.OK, MessageBoxImage.Information);
                    OcultarEdicion();
                    return;
                }

                _pedido = pedido;
                _cobrado = ServicioPagos.Cobrado(db, pedido.Id);
                _originales = pedido.Detalles.GroupBy(d => d.ProductoId).ToDictionary(g => g.Key, g => g.Sum(d => d.Cantidad));
                _lineas = ServicioPedidos.LineasDelPedido(pedido);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar el pedido");
                return;
            }

            TxtNroPedido.Text = $"Pedido N° {_pedido.Id}";
            TxtEstado.Text = ServicioPedidos.NombreEstado(_pedido.Estado);
            TxtEstado.Foreground = Pincel(ConsultarEstadoPedidoView.ColorEstado(_pedido.Estado));
            TxtCliente.Text = _pedido.Cliente.NombreCompleto;
            TxtFecha.Text = _pedido.Fecha.ToString("dd/MM/yyyy HH:mm");
            TxtTipoCliente.Text = TextoPantalla.Mostrar(_pedido.FormaDePago);
            TxtAvisoPreparacion.Visibility = _pedido.Estado == "EnPreparacion" ? Visibility.Visible : Visibility.Collapsed;
            CmbTipoEntrega.SelectedItem = CmbTipoEntrega.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(i => (string)i.Tag == _pedido.TipoEntrega);
            // Se puede dejar la fecha que tenía aunque ya haya pasado; una fecha nueva, desde hoy
            DpFechaEntrega.DisplayDateStart = _pedido.FechaEntrega.Date < DateTime.Today ? _pedido.FechaEntrega.Date : DateTime.Today;
            DpFechaEntrega.SelectedDate = _pedido.FechaEntrega.Date;
            TxtCantidad.Text = "1";

            CargarProductos();
            ActualizarLineas();
            FiltrarPedidos();

            TxtSinSeleccion.Visibility = Visibility.Collapsed;
            PanelEdicion.Visibility = Visibility.Visible;
        }

        // Productos para agregar: los activos que tienen unidades disponibles para este pedido
        private void CargarProductos()
        {
            int? elegido = (CmbProductos.SelectedItem as Producto)?.Id;
            try
            {
                using var db = new AppDbContext();
                _productos = db.Productos.ToDictionary(p => p.Id);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar productos");
            }

            var opciones = _productos.Values
                .Where(p => p.Activo && Disponible(p.Id) > 0)
                .OrderBy(p => p.Nombre).ThenBy(p => p.Marca)
                .ToList();
            CmbProductos.ItemsSource = opciones;
            CmbProductos.DisplayMemberPath = nameof(Producto.NombreCompleto);
            CmbProductos.SelectedItem = opciones.FirstOrDefault(p => p.Id == elegido);
        }

        // Unidades que este pedido puede usar: el stock libre más lo que el pedido ya tenía reservado
        private int Disponible(int productoId) =>
            (_productos.TryGetValue(productoId, out var producto) ? producto.Stock : 0) + _originales.GetValueOrDefault(productoId);

        private void BtnAgregarProducto_Click(object sender, RoutedEventArgs e)
        {
            if (CmbProductos.SelectedItem is not Producto producto)
            {
                MessageBox.Show("Seleccioná un producto.", "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!int.TryParse(TxtCantidad.Text, out int cantidad) || cantidad <= 0)
            {
                MessageBox.Show("Ingresá una cantidad válida.", "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                ServicioPedidos.AgregarProducto(_lineas, producto, cantidad, Disponible(producto.Id), ClienteMayorista);

                // Un producto que ya tenía el pedido (y se había quitado) vuelve con el precio al que se vendió
                var linea = _lineas.First(l => l.ProductoId == producto.Id);
                var original = _pedido.Detalles.FirstOrDefault(d => d.ProductoId == producto.Id);
                if (original != null && !linea.PrecioFijo)
                {
                    linea.PrecioFijo = true;
                    linea.PrecioUnitario = original.PrecioUnitario;
                    linea.Subtotal = linea.PrecioUnitario * linea.Cantidad;
                }
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            TxtCantidad.Text = "1";
            ActualizarLineas();
        }

        private void BtnQuitarProducto_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is DetallePedidoTemp linea)
            {
                _lineas.Remove(linea);
                ActualizarLineas();
            }
        }

        private void DgLineas_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction != DataGridEditAction.Commit || e.Column != ColumnaCantidad
                || e.Row.Item is not DetallePedidoTemp linea || e.EditingElement is not TextBox campo)
                return;

            if (!int.TryParse(campo.Text.Trim(), out int cantidad))
            {
                MessageBox.Show("La cantidad tiene que ser un número entero.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                e.Cancel = true;
                return;
            }

            try
            {
                ServicioPedidos.CambiarCantidad(_lineas, linea.ProductoId, cantidad, Disponible(linea.ProductoId), ClienteMayorista);
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
                e.Cancel = true;
                return;
            }

            // Se recarga después de que la tabla termine la edición (recargar durante la edición no se permite)
            Dispatcher.BeginInvoke(new Action(ActualizarLineas));
        }

        private void CmbTipoEntrega_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_pedido != null)
                ActualizarLineas();
        }

        private void DpFechaEntrega_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_pedido != null)
                ActualizarLineas();
        }

        private DateTime FechaEntregaElegida => (DpFechaEntrega.SelectedDate ?? _pedido?.FechaEntrega ?? DateTime.Today).Date;

        private bool ClienteMayorista => ServicioPrecios.EsMayorista(_pedido?.Cliente);

        private string TipoEntregaElegido => (CmbTipoEntrega.SelectedItem as ComboBoxItem)?.Tag as string;

        // Hay algo distinto de lo guardado (productos, cantidades o tipo de entrega)
        private bool HayCambios()
        {
            if (_pedido == null)
                return false;
            var actuales = _lineas.ToDictionary(l => l.ProductoId, l => l.Cantidad);
            return TipoEntregaElegido != _pedido.TipoEntrega
                || FechaEntregaElegida != _pedido.FechaEntrega.Date
                || actuales.Count != _originales.Count
                || actuales.Any(a => _originales.GetValueOrDefault(a.Key) != a.Value);
        }

        // Vuelve a mostrar la lista, los totales y qué pasa con lo que ya pagó
        private void ActualizarLineas()
        {
            DgLineas.ItemsSource = null;
            DgLineas.ItemsSource = _lineas;

            decimal nuevo = _lineas.Sum(l => l.Subtotal);
            decimal anterior = _pedido?.Total ?? 0;
            decimal diferencia = nuevo - anterior;

            TxtTotalAnterior.Text = $"Total guardado: {anterior:C}";
            TxtTotalNuevo.Text = diferencia == 0
                ? $"Total: {nuevo:C}"
                : $"Total nuevo: {nuevo:C}  ({(diferencia > 0 ? "+" : "−")}{Math.Abs(diferencia):C})";

            string pago = "";
            if (_cobrado > 0 && _cobrado > nuevo)
                pago = $"El cliente ya pagó {_cobrado:C}. Con el total nuevo, al guardar hay que devolverle {_cobrado - nuevo:C}.";
            else if (_cobrado > 0 && nuevo > _cobrado && diferencia != 0)
                pago = $"El cliente ya pagó {_cobrado:C}. Con el total nuevo le faltará pagar {nuevo - _cobrado:C}.";
            else if (_pedido?.FormaDePago == "CuentaCorriente" && diferencia != 0)
                pago = $"Cuenta corriente: la deuda del cliente {(diferencia > 0 ? "sube" : "baja")} {Math.Abs(diferencia):C}.";
            TxtPago.Text = pago;
            TxtPago.Visibility = pago == "" ? Visibility.Collapsed : Visibility.Visible;

            // Productos que con este cambio quedan en su mínimo o menos (no impide guardar)
            var bajos = _lineas
                .Where(l => _productos.ContainsKey(l.ProductoId))
                .Select(l => (Producto: _productos[l.ProductoId], Quedan: Disponible(l.ProductoId) - l.Cantidad))
                .Where(x => x.Producto.Activo && x.Quedan <= x.Producto.StockMinimo)
                .Select(x => $"{x.Producto.NombreCompleto} (quedan {x.Quedan}, mínimo {x.Producto.StockMinimo})")
                .ToList();
            TxtAvisoStock.Text = bajos.Count == 0 ? "" : "⚠ Con este pedido se está por acabar: " + string.Join("; ", bajos) + ".";
            TxtAvisoStock.Visibility = bajos.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            bool cambios = HayCambios();
            BtnGuardar.IsEnabled = cambios;
            BtnDescartar.IsEnabled = cambios;
        }

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            if (_pedido == null)
                return;

            if (_lineas.Count == 0)
            {
                MessageBox.Show("El pedido tiene que tener al menos un producto. Si el cliente ya no quiere nada, " +
                                "cancelá el pedido desde \"Estado e historial de pedidos\".",
                    "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!ConfirmarModificacion())
                return;

            int pedidoId = _pedido.Id;
            ResultadoModificacion resultado;
            try
            {
                using var db = new AppDbContext();
                resultado = ServicioPedidos.Modificar(db, pedidoId, TipoEntregaElegido, _lineas, _vendedorActual?.Id,
                    FechaEntregaElegida);
            }
            catch (InvalidOperationException ex)
            {
                // Si cambió algún precio, las líneas ya vienen actualizadas: se muestran con los precios nuevos
                ActualizarLineas();
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "guardar los cambios del pedido");
                return;
            }

            string mensaje = $"Pedido N° {pedidoId} modificado.\n\nTotal: {resultado.TotalAnterior:C} → {resultado.TotalNuevo:C}";
            if (resultado.ADevolver > 0)
                mensaje += $"\n\nEl cliente había pagado de más: devolvele {resultado.ADevolver:C}.";
            else if (resultado.FaltaCobrar > 0 && _cobrado > 0)
                mensaje += $"\n\nFalta cobrar {resultado.FaltaCobrar:C} (en \"Registrar pago\").";
            MessageBox.Show(mensaje, "Pedido modificado", MessageBoxButton.OK, MessageBoxImage.Information);

            OcultarEdicion();
            CargarPedidos();
            PedidoGuardado?.Invoke(pedidoId);
        }

        // Resumen de lo que cambia: cantidades, productos agregados y quitados, entrega y total
        private bool ConfirmarModificacion()
        {
            var lineas = new List<string>();
            foreach (var linea in _lineas)
            {
                int antes = _originales.GetValueOrDefault(linea.ProductoId);
                lineas.Add(antes == 0 ? $"➕ {linea.Cantidad} × {linea.NombreProducto} (nuevo) = {linea.Subtotal:C}"
                    : antes != linea.Cantidad ? $"✎ {linea.NombreProducto}: {antes} → {linea.Cantidad} = {linea.Subtotal:C}"
                    : $"   {linea.Cantidad} × {linea.NombreProducto} = {linea.Subtotal:C}");
            }
            foreach (var quitado in _pedido.Detalles.Where(d => !_lineas.Any(l => l.ProductoId == d.ProductoId)))
                lineas.Add($"✖ Se quita: {quitado.Producto?.NombreCompleto ?? "producto"} (tenía {quitado.Cantidad})");

            decimal nuevo = _lineas.Sum(l => l.Subtotal);
            string entrega = $"{(CmbTipoEntrega.SelectedItem as ComboBoxItem)?.Content} · {FechaEntregaElegida:dddd dd/MM/yyyy}";
            string entregaAntes = $"{TextoPantalla.Mostrar(_pedido.TipoEntrega)} · {_pedido.FechaEntrega:dddd dd/MM/yyyy}";

            return new Confirmacion($"Modificar pedido N° {_pedido.Id}")
                .Dato("Cliente", _pedido.Cliente.NombreCompleto)
                .Dato("Entrega", entrega == entregaAntes ? entrega : $"{entregaAntes}  →  {entrega}")
                .Lineas(lineas)
                .Total($"Total: {_pedido.Total:C} → {nuevo:C}")
                .Aviso(_cobrado > nuevo ? $"El cliente ya pagó {_cobrado:C}: al guardar hay que devolverle {_cobrado - nuevo:C}." : null)
                .Aviso(_pedido.Estado == "EnPreparacion" ? "El pedido ya está en preparación: avisale al depósito." : null)
                .Boton("✔ Guardar cambios")
                .Pedir(this);
        }

        private void BtnDescartar_Click(object sender, RoutedEventArgs e)
        {
            if (_pedido == null || !ConfirmarDescartar())
                return;

            // Se vuelve a abrir tal como está guardado
            int pedidoId = _pedido.Id;
            _pedido = null;
            AbrirPedido(pedidoId);
        }

        // true si no hay cambios sin guardar, o si el usuario acepta perderlos
        private bool ConfirmarDescartar()
        {
            if (!HayCambios())
                return true;

            return MessageBox.Show($"Hay cambios sin guardar en el pedido N° {_pedido.Id}. ¿Descartarlos?",
                       "Cambios sin guardar", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                   == MessageBoxResult.Yes;
        }

        private void OcultarEdicion()
        {
            _pedido = null;
            _lineas = new List<DetallePedidoTemp>();
            _originales = new Dictionary<int, int>();
            _cobrado = 0;
            PanelEdicion.Visibility = Visibility.Collapsed;
            TxtSinSeleccion.Visibility = Visibility.Visible;
            DgPedidos.SelectedItem = null;
        }

        private static SolidColorBrush Pincel(string color) =>
            new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }
}
