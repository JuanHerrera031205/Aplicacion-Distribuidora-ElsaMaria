using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Views
{
    public partial class RegistrarPagoView : UserControl, IVistaActualizable
    {
        private Pedido _pedidoSeleccionado;
        private List<FilaPedido> _pendientes = new List<FilaPedido>();

        public RegistrarPagoView()
        {
            InitializeComponent();
            CargarPendientes();
        }

        private void CargarPendientes()
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    _pendientes = ServicioPagos.PendientesDePago(db)
                        .OrderBy(p => p.Fecha)
                        .Select(p => new FilaPedido
                        {
                            Id = p.Id,
                            Cliente = p.Cliente.Nombre + " " + p.Cliente.Apellido,
                            Fecha = p.Fecha,
                            FormaDePago = p.FormaDePago,
                            Estado = p.Estado,
                            Total = p.Total,
                            Cobrado = db.Pagos.Where(pg => pg.PedidoId == p.Id && !pg.Anulado).Sum(pg => pg.Importe)
                        })
                        .ToList();
                }
            }
            catch (Exception ex)
            {
                _pendientes = new List<FilaPedido>();
                Errores.Mostrar(ex, "cargar pedidos");
            }

            TxtTotalPendiente.Text = _pendientes.Count == 0
                ? ""
                : $"{_pendientes.Count} pedido(s) · {_pendientes.Sum(p => p.Restante):C} por cobrar";
            FiltrarPendientes();
        }

        // Una palabra coincide si es el N° de pedido o si aparece en el nombre del cliente (sin importar tildes)
        private void FiltrarPendientes()
        {
            var visibles = _pendientes
                .Where(p => TextoPantalla.CoincidePedido(TxtBuscar.Text, p.Id, p.Cliente))
                .ToList();

            DgPedidos.ItemsSource = visibles;
            TxtListaVacia.Visibility = visibles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            var seleccionado = visibles.FirstOrDefault(p => p.Id == _pedidoSeleccionado?.Id);
            if (seleccionado != null)
                DgPedidos.SelectedItem = seleccionado;
        }

        // Vuelve a leer los pedidos pendientes. Si el pedido elegido se pagó o canceló mientras tanto,
        // se descarta; si no, queda elegido con el método de pago que se había seleccionado.
        public void Actualizar()
        {
            CargarPendientes();
            if (_pedidoSeleccionado != null && !_pendientes.Any(p => p.Id == _pedidoSeleccionado.Id))
                LimpiarFormulario();
        }

        private void TxtBuscar_TextChanged(object sender, TextChangedEventArgs e)
        {
            FiltrarPendientes();
        }

        private void BtnActualizar_Click(object sender, RoutedEventArgs e)
        {
            LimpiarFormulario();
            CargarPendientes();
        }

        private void DgPedidos_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DgPedidos.SelectedItem is FilaPedido fila && fila.Id != _pedidoSeleccionado?.Id)
                MostrarPedido(fila.Id);
        }

        private void MostrarPedido(int pedidoId)
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    var pedido = db.Pedidos
                        .Include(p => p.Cliente)
                        .FirstOrDefault(p => p.Id == pedidoId);

                    if (pedido == null)
                    {
                        LimpiarFormulario();
                        return;
                    }

                    _pedidoSeleccionado = pedido;
                    TxtNroPedido.Text = $"Pedido N° {pedido.Id}";
                    TxtInfoCliente.Text = $"{pedido.Cliente.Nombre} {pedido.Cliente.Apellido}";
                    TxtFecha.Text = pedido.Fecha.ToString("dd/MM/yyyy HH:mm");
                    TxtEstado.Text = ServicioPedidos.NombreEstado(pedido.Estado);
                    TxtFormaPago.Text = TextoPantalla.Mostrar(pedido.FormaDePago);

                    // Si ya pagó una parte, se cobra lo que falta (y se puede cobrar menos: otro pago parcial)
                    decimal cobrado = ServicioPagos.Cobrado(db, pedido.Id);
                    decimal falta = pedido.Total - cobrado;
                    TxtInfoTotal.Text = $"{falta:C}";
                    TxtYaPagado.Text = cobrado > 0
                        ? $"Total del pedido: {pedido.Total:C}. Ya pagó {cobrado:C} a cuenta."
                        : "";
                    TxtYaPagado.Visibility = cobrado > 0 ? Visibility.Visible : Visibility.Collapsed;
                    TxtImporte.Text = falta.ToString("0.##", CultureInfo.CurrentCulture);

                    if (pedido.FormaDePago == "CuentaCorriente")
                    {
                        TxtDeuda.Text = $"Deuda actual del cliente en cuenta corriente: {pedido.Cliente.Saldo:C}. " +
                                        "Lo que pague ahora se descuenta de esa deuda.";
                        TxtDeuda.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        TxtDeuda.Visibility = Visibility.Collapsed;
                    }

                    CmbMetodoPago.SelectedItem = null;
                    TxtSinSeleccion.Visibility = Visibility.Collapsed;
                    PanelInfo.Visibility = Visibility.Visible;
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar el pedido");
            }
        }

        private void BtnRegistrar_Click(object sender, RoutedEventArgs e)
        {
            if (_pedidoSeleccionado == null)
            {
                MessageBox.Show("Elegí un pedido de la lista.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!ConversorNumeros.TryParseDecimal(TxtImporte.Text, out decimal importe) || importe <= 0)
            {
                MessageBox.Show("Ingresá un importe válido.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (CmbMetodoPago.SelectedItem == null)
            {
                MessageBox.Show("Seleccioná el método de pago.", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string metodo = (CmbMetodoPago.SelectedItem as ComboBoxItem).Content.ToString();
            decimal falta;
            try
            {
                using var db = new AppDbContext();
                falta = _pedidoSeleccionado.Total - ServicioPagos.Cobrado(db, _pedidoSeleccionado.Id);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "leer el pedido");
                return;
            }
            if (importe > falta)
            {
                MessageBox.Show($"El importe es mayor a lo que falta pagar ({falta:C}).", "Atención",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var confirmacion = new Confirmacion("Registrar pago")
                .Dato("Pedido", $"N° {_pedidoSeleccionado.Id} · {_pedidoSeleccionado.Fecha:dd/MM/yyyy}")
                .Dato("Cliente", $"{_pedidoSeleccionado.Cliente.Nombre} {_pedidoSeleccionado.Cliente.Apellido}")
                .Dato("Total del pedido", $"{_pedidoSeleccionado.Total:C}")
                .Dato("Faltaba pagar", $"{falta:C}")
                .Dato("Método", metodo)
                .Dato("Después de este pago", importe >= falta ? "El pedido queda pagado" : $"Queda debiendo {falta - importe:C}")
                .Total($"Paga ahora: {importe:C}")
                .Boton("✔ Registrar pago");
            if (!confirmacion.Pedir(this))
                return;

            try
            {
                using (var db = new AppDbContext())
                {
                    var pago = ServicioPagos.Registrar(db, _pedidoSeleccionado.Id,
                        (CmbMetodoPago.SelectedItem as ComboBoxItem).Content.ToString(), importe);

                    decimal queda = _pedidoSeleccionado.Total - ServicioPagos.Cobrado(db, _pedidoSeleccionado.Id);
                    MessageBox.Show($"Pago registrado correctamente.\nMonto: {pago.Importe:C}\nMétodo: {pago.MetodoPago}" +
                                    (queda > 0 ? $"\n\nPago parcial: todavía falta pagar {queda:C}." : "\n\nEl pedido quedó pagado."),
                        "Éxito", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "registrar el pago");
            }

            // Pagado o no (por ejemplo, si otro usuario ya lo había cobrado), la lista se actualiza
            LimpiarFormulario();
            CargarPendientes();
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e)
        {
            LimpiarFormulario();
        }

        private void LimpiarFormulario()
        {
            _pedidoSeleccionado = null;
            DgPedidos.SelectedItem = null;
            CmbMetodoPago.SelectedItem = null;
            TxtImporte.Text = "";
            PanelInfo.Visibility = Visibility.Collapsed;
            TxtSinSeleccion.Visibility = Visibility.Visible;
        }
    }
}
