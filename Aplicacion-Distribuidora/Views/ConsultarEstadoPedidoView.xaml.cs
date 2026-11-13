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
    public partial class ConsultarEstadoPedidoView : UserControl, IVistaActualizable
    {
        private List<FilaPedido> _pedidos;
        private string _filtroEstado = "Pendientes";
        private int? _pedidoMostradoId;

        // Cuenta con la que se inició sesión: queda en el historial de stock al cancelar un pedido
        private readonly Vendedor _vendedorActual;

        // "Modificar pedido": la ventana principal abre el módulo Modificar pedido con este pedido
        public event Action<int> ModificarPedido;

        public ConsultarEstadoPedidoView(Vendedor vendedorActual = null)
        {
            InitializeComponent();
            _vendedorActual = vendedorActual;
            CargarPedidos();
        }

        // "Hoy", "mañana", "martes 18/11" y, si ya pasó sin entregarse, "atrasado"
        public static string TextoFechaEntrega(DateTime fecha, string estado)
        {
            var dia = fecha.Date;
            string texto = dia == DateTime.Today ? $"Hoy ({dia:dd/MM})"
                : dia == DateTime.Today.AddDays(1) ? $"Mañana ({dia:dd/MM})"
                : dia.ToString("dddd dd/MM/yyyy");
            return ServicioPedidos.SinEntregar(estado) && dia < DateTime.Today ? texto + " · atrasado" : texto;
        }

        // Muestra el detalle de un pedido (por ejemplo, al volver de modificarlo)
        public void MostrarPedido(int pedidoId)
        {
            CargarPedidos();
            MostrarDetalle(pedidoId);
            AplicarFiltros();
        }

        // Tonos apagados (baja saturación) para no fatigar la vista
        public static string ColorEstado(string estado) => estado switch
        {
            "Registrado" => "#D9C27E",      // mostaza suave
            "EnPreparacion" => "#D6A274",   // naranja suave
            "EnDistribucion" => "#8FAFC4",  // azul grisáceo
            "Entregado" => "#A8C08A",       // verde oliva
            "Cancelado" => "#CC8B7E",       // terracota
            _ => "#CFCAC1"                  // texto principal
        };

        // Lee todos los pedidos de la base y vuelve a armar contadores, lista y detalle
        private void CargarPedidos()
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    _pedidos = db.Pedidos
                        .OrderByDescending(p => p.Fecha)
                        .Select(p => new FilaPedido
                        {
                            Id = p.Id,
                            Cliente = p.Cliente.Nombre + " " + p.Cliente.Apellido,
                            Fecha = p.Fecha,
                            FechaEntrega = p.FechaEntrega,
                            TipoEntrega = p.TipoEntrega,
                            FormaDePago = p.FormaDePago,
                            Estado = p.Estado,
                            Total = p.Total
                        })
                        .ToList();

                    var cobrado = ServicioPagos.CobradoPorPedido(db, _pedidos.Select(p => p.Id));
                    foreach (var fila in _pedidos)
                        fila.Cobrado = cobrado.GetValueOrDefault(fila.Id);
                }
            }
            catch (Exception ex)
            {
                _pedidos = new List<FilaPedido>();
                Errores.Mostrar(ex, "cargar pedidos");
            }

            ActualizarContadores();
            AplicarFiltros();
        }

        private void ActualizarContadores()
        {
            int Contar(string estado) => _pedidos.Count(p => p.Estado == estado);

            FiltroPendientes.Content = $"Sin entregar ({_pedidos.Count(p => ServicioPedidos.SinEntregar(p.Estado))})";
            FiltroRegistrado.Content = $"Registrado ({Contar("Registrado")})";
            FiltroEnPreparacion.Content = $"En preparación ({Contar("EnPreparacion")})";
            FiltroEnDistribucion.Content = $"En distribución ({Contar("EnDistribucion")})";
            FiltroEntregado.Content = $"Entregado ({Contar("Entregado")})";
            FiltroCancelado.Content = $"Cancelado ({Contar("Cancelado")})";
            FiltroTodos.Content = $"Todos ({_pedidos.Count})";
        }

        // Muestra en la lista solo los pedidos del estado elegido que coinciden con la búsqueda
        private void AplicarFiltros()
        {
            if (_pedidos == null)
                return;

            var visibles = _pedidos
                .Where(p => _filtroEstado == "Todos"
                         || (_filtroEstado == "Pendientes" ? ServicioPedidos.SinEntregar(p.Estado) : p.Estado == _filtroEstado))
                .Where(p => TextoPantalla.CoincidePedido(TxtBuscar.Text, p.Id, p.Cliente))
                .ToList();

            DgPedidos.ItemsSource = visibles;
            TxtListaVacia.Visibility = visibles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            // Si el pedido que se está mostrando sigue en la lista, queda seleccionado
            var mostrado = visibles.FirstOrDefault(p => p.Id == _pedidoMostradoId);
            if (mostrado != null)
            {
                DgPedidos.SelectedItem = mostrado;
                DgPedidos.ScrollIntoView(mostrado);
            }
        }

        private void Filtro_Checked(object sender, RoutedEventArgs e)
        {
            _filtroEstado = (string)((RadioButton)sender).Tag;
            AplicarFiltros();
        }

        private void TxtBuscar_TextChanged(object sender, TextChangedEventArgs e)
        {
            AplicarFiltros();
        }

        private void BtnActualizar_Click(object sender, RoutedEventArgs e)
        {
            Actualizar();
        }

        // Vuelve a leer los pedidos manteniendo el filtro, la búsqueda y el pedido que se estaba mirando
        public void Actualizar()
        {
            CargarPedidos();
            if (_pedidoMostradoId.HasValue)
                MostrarDetalle(_pedidoMostradoId.Value);
        }

        private void DgPedidos_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DgPedidos.SelectedItem is FilaPedido fila && fila.Id != _pedidoMostradoId)
                MostrarDetalle(fila.Id);
        }

        private void MostrarDetalle(int pedidoId)
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    var pedido = db.Pedidos
                        .Include(p => p.Cliente)
                        .Include(p => p.Vendedor)
                        .Include(p => p.Detalles)
                        .ThenInclude(d => d.Producto)
                        .FirstOrDefault(p => p.Id == pedidoId);

                    if (pedido == null)
                    {
                        OcultarDetalle();
                        return;
                    }

                    _pedidoMostradoId = pedido.Id;
                    bool pagado = ServicioPagos.EstaPagado(db, pedido);

                    TxtNroPedido.Text = $"Pedido N° {pedido.Id}";
                    TxtEstado.Text = ServicioPedidos.NombreEstado(pedido.Estado);
                    TxtEstado.Foreground = new SolidColorBrush(
                        (Color)ColorConverter.ConvertFromString(ColorEstado(pedido.Estado)));

                    TxtCliente.Text = $"{pedido.Cliente.Nombre} {pedido.Cliente.Apellido}";
                    TxtTelefono.Text = pedido.Cliente.Telefono;
                    TxtDireccion.Text = pedido.Cliente.Direccion;
                    TxtFecha.Text = pedido.Fecha.ToString("dd/MM/yyyy HH:mm");
                    TxtFechaEntrega.Text = TextoFechaEntrega(pedido.FechaEntrega, pedido.Estado);
                    TxtTipoEntrega.Text = TextoPantalla.Mostrar(pedido.TipoEntrega);
                    TxtFormaPago.Text = TextoPantalla.Mostrar(pedido.FormaDePago);
                    TxtPago.Text = ServicioPagos.TextoPago(ServicioPagos.Cobrado(db, pedido.Id), pedido.Total);
                    TxtPago.Foreground = new SolidColorBrush(
                        (Color)ColorConverter.ConvertFromString(pagado ? "#A8C08A" : "#D9C27E"));
                    TxtVendedor.Text = pedido.Vendedor != null
                        ? $"{pedido.Vendedor.Nombre} {pedido.Vendedor.Apellido}"
                        : "-";

                    DgDetalles.ItemsSource = pedido.Detalles.ToList();
                    TxtTotal.Text = $"Total: {pedido.Total:C}";

                    ActualizarAcciones(pedido.Estado, pedido.TipoEntrega, pedido.FormaDePago, pagado);

                    TxtSinSeleccion.Visibility = Visibility.Collapsed;
                    PanelDetalle.Visibility = Visibility.Visible;
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar el pedido");
            }
        }

        // Muestra solo los botones que tienen sentido para el estado actual del pedido
        private void ActualizarAcciones(string estado, string tipoEntrega, string formaDePago, bool pagado)
        {
            string siguiente = ServicioPedidos.SiguienteEstado(estado, tipoEntrega);
            BtnAvanzar.Visibility = siguiente != null ? Visibility.Visible : Visibility.Collapsed;
            if (siguiente != null)
                BtnAvanzar.Content = $"Pasar a \"{ServicioPedidos.NombreEstado(siguiente)}\"  →";

            // Contado sin pagar: el botón se ve, pero no se puede entregar hasta registrar el pago
            bool faltaPago = siguiente == "Entregado" && ServicioPedidos.FaltaPagoParaEntregar(formaDePago, pagado);
            BtnAvanzar.IsEnabled = !faltaPago;

            BtnModificarPedido.Visibility = ServicioPedidos.SePuedeModificar(estado)
                ? Visibility.Visible
                : Visibility.Collapsed;

            BtnCancelarPedido.Visibility = ServicioPedidos.SePuedeCancelar(estado)
                ? Visibility.Visible
                : Visibility.Collapsed;

            TxtSinAcciones.Text = estado switch
            {
                "Entregado" => "Este pedido ya fue entregado.",
                "Cancelado" => "Este pedido fue cancelado.",
                _ when faltaPago => "Cliente de contado: registrá el pago en \"Registrar pago\" para poder entregarlo.",
                _ => ""
            };
            TxtSinAcciones.Visibility = TxtSinAcciones.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        private void OcultarDetalle()
        {
            _pedidoMostradoId = null;
            PanelDetalle.Visibility = Visibility.Collapsed;
            TxtSinSeleccion.Visibility = Visibility.Visible;
        }

        private void BtnAvanzar_Click(object sender, RoutedEventArgs e)
        {
            if (_pedidoMostradoId is not int pedidoId)
                return;

            EjecutarAccion(pedidoId, db => ServicioPedidos.AvanzarEstado(db, pedidoId));
        }

        private void BtnComprobante_Click(object sender, RoutedEventArgs e)
        {
            if (_pedidoMostradoId is not int pedidoId)
                return;

            ComprobantePedido comprobante;
            try
            {
                using (var db = new AppDbContext())
                    comprobante = ServicioDocumentos.Comprobante(db, pedidoId);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "preparar el comprobante");
                return;
            }

            var negocio = ServicioDocumentos.Negocio();
            VistaPreviaWindow.Mostrar(this, $"Comprobante del pedido N° {pedidoId}",
                () => DocumentosImpresos.Comprobante(comprobante, negocio));
        }

        private void BtnHojaReparto_Click(object sender, RoutedEventArgs e)
        {
            List<ParadaReparto> paradas;
            try
            {
                using (var db = new AppDbContext())
                    paradas = ServicioDocumentos.HojaDeReparto(db);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "preparar la hoja de reparto");
                return;
            }

            if (paradas.Count == 0)
            {
                MessageBox.Show("No hay pedidos \"En distribución\". La hoja de reparto lista los pedidos que salieron a repartir.",
                    "Hoja de reparto", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var ahora = DateTime.Now;
            var negocio = ServicioDocumentos.Negocio();
            VistaPreviaWindow.Mostrar(this, $"Hoja de reparto {ahora:dd/MM/yyyy}",
                () => DocumentosImpresos.HojaDeReparto(paradas, ahora, negocio));
        }

        private void BtnModificarPedido_Click(object sender, RoutedEventArgs e)
        {
            if (_pedidoMostradoId is int pedidoId)
                ModificarPedido?.Invoke(pedidoId);
        }

        private void BtnCancelarPedido_Click(object sender, RoutedEventArgs e)
        {
            if (_pedidoMostradoId is not int pedidoId)
                return;

            decimal aDevolver;
            try
            {
                using var db = new AppDbContext();
                aDevolver = ServicioPedidos.ImporteADevolver(db, pedidoId);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "leer el pedido");
                return;
            }

            // Si ya lo pagó, se avisa que el pago se anula y cuánto hay que devolverle
            string queOcurre = aDevolver > 0
                ? $"El pedido YA ESTÁ PAGADO: se anulará el pago y hay que devolverle {aDevolver:C} al cliente.\n" +
                  "También se devolverá el stock de los productos."
                : "Se devolverá el stock de los productos y, si era en cuenta corriente, " +
                  "se le quitará el importe de la deuda al cliente.";

            var respuesta = MessageBox.Show(
                $"¿Cancelar el pedido N° {pedidoId}?\n\n{queOcurre}\n\nEsta acción no se puede deshacer.",
                "Cancelar pedido", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);

            if (respuesta != MessageBoxResult.Yes)
                return;

            EjecutarAccion(pedidoId, db =>
            {
                decimal devuelto = ServicioPedidos.Cancelar(db, pedidoId, _vendedorActual?.Id);
                if (devuelto > 0)
                    MessageBox.Show($"Pedido cancelado y pago anulado.\nDevolvele {devuelto:C} al cliente.",
                        "Pedido cancelado", MessageBoxButton.OK, MessageBoxImage.Information);
            });
        }

        // Ejecuta un cambio sobre el pedido, avisa si no se pudo y refresca la pantalla
        private void EjecutarAccion(int pedidoId, Action<AppDbContext> accion)
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    accion(db);
                }
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "actualizar el pedido");
            }

            CargarPedidos();
            MostrarDetalle(pedidoId);
        }
    }

    // Una fila de la lista de pedidos
    public class FilaPedido
    {
        public int Id { get; set; }
        public string Cliente { get; set; }
        public DateTime Fecha { get; set; }
        public DateTime FechaEntrega { get; set; }
        public string FechaEntregaTexto => FechaEntrega.Date == DateTime.Today ? "Hoy" : FechaEntrega.ToString("dd/MM/yyyy");
        // Ya pasó el día de entrega y sigue sin entregar
        public bool EntregaAtrasada => ServicioPedidos.SinEntregar(Estado) && FechaEntrega.Date < DateTime.Today;
        public string TipoEntrega { get; set; }
        public string FormaDePago { get; set; }
        public string Estado { get; set; }
        public decimal Total { get; set; }
        public decimal Cobrado { get; set; }
        public bool Pagado => Cobrado >= Total;
        public decimal Restante => Total - Cobrado;

        public string EstadoTexto => ServicioPedidos.NombreEstado(Estado);
        public int OrdenEstado => ServicioPedidos.OrdenEstado(Estado);
        public string ColorEstado => ConsultarEstadoPedidoView.ColorEstado(Estado);
        public string PagoTexto => ServicioPagos.TextoPagoCorto(Cobrado, Total);
    }
}
