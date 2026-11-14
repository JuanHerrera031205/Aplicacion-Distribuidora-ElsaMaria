using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Caja de un día (por defecto hoy): cobros, devoluciones y gastos por método, y el arqueo del efectivo
    public partial class CajaView : UserControl, IVistaActualizable
    {
        private readonly Vendedor _vendedorActual;

        public CajaView(Vendedor vendedorActual = null)
        {
            InitializeComponent();
            _vendedorActual = vendedorActual;
            DtpDia.SelectedDate = DateTime.Today;   // dispara la carga
        }

        // Al volver a esta pantalla se leen otra vez los movimientos del día elegido (pudo haber cobros nuevos)
        public void Actualizar() => Cargar();

        private DateTime Dia => (DtpDia.SelectedDate ?? DateTime.Today).Date;

        private void DtpDia_SelectedDateChanged(object sender, SelectionChangedEventArgs e) => Cargar();

        private void BtnDiaAnterior_Click(object sender, RoutedEventArgs e) => MoverDia(-1);
        private void BtnDiaSiguiente_Click(object sender, RoutedEventArgs e) => MoverDia(1);
        private void BtnHoy_Click(object sender, RoutedEventArgs e) => DtpDia.SelectedDate = DateTime.Today;

        private void MoverDia(int dias) => DtpDia.SelectedDate = Dia.AddDays(dias);

        private static string Plata(decimal importe) => importe.ToString("0.##", CultureInfo.CurrentCulture);

        private void Cargar()
        {
            // Durante InitializeComponent todavía no existen las tarjetas
            if (TxtEfectivo == null || TxtMensajeArqueo == null)
                return;

            TxtMensajeArqueo.Visibility = Visibility.Collapsed;
            try
            {
                using var db = new AppDbContext();
                var caja = CajaDelDia.Armar(db, Dia);

                TxtEfectivo.Text = $"{caja.Neto("Efectivo"):C}";
                TxtEfectivoDetalle.Text = Detalle(caja, "Efectivo");
                TxtTransferencias.Text = $"{caja.Neto("Transferencia"):C}";
                TxtTransferenciasDetalle.Text = Detalle(caja, "Transferencia");
                TxtDevuelto.Text = $"{caja.Devuelto():C}";
                TxtGastos.Text = $"{caja.Gastado():C}";
                TxtGastosDetalle.Text = caja.Gastado() == 0 ? "Sin gastos"
                    : $"Efectivo {caja.Gastado("Efectivo"):C} · transferencia {caja.Gastado("Transferencia"):C}";
                TxtNeto.Text = $"{caja.Saldo():C}";
                int cobros = caja.Movimientos.Count(m => m.Tipo == MovimientoCaja.Cobro);
                int devoluciones = caja.Movimientos.Count(m => m.EsDevolucion);
                int gastos = caja.Movimientos.Count(m => m.EsGasto);
                TxtCantidad.Text = $"{cobros} cobro(s)" + (devoluciones > 0 ? $", {devoluciones} devolución(es)" : "")
                                   + (gastos > 0 ? $", {gastos} gasto(s)" : "");

                DgMovimientos.ItemsSource = caja.Movimientos;
                TxtSinMovimientos.Visibility = caja.Movimientos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                MostrarArqueo(db, caja);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar la caja");
            }
        }

        private void MostrarArqueo(AppDbContext db, CajaDelDia caja)
        {
            bool futuro = Dia > DateTime.Today;
            BtnGasto.IsEnabled = !futuro && !caja.Cerrada;

            if (caja.Cerrada)
            {
                PanelAbierta.Visibility = Visibility.Collapsed;
                PanelCerrada.Visibility = Visibility.Visible;
                decimal diferencia = caja.Diferencia ?? 0;
                string resultado = diferencia == 0 ? "cuadra justo"
                    : diferencia > 0 ? $"sobran {diferencia:C}" : $"faltan {-diferencia:C}";
                TxtCierre.Text = $"Abrió con {caja.EfectivoInicial:C} · tendría que haber {caja.EfectivoEsperado:C} · " +
                                 $"se contaron {caja.Apertura.EfectivoContado:C}: {resultado}." +
                                 (caja.Apertura.Observacion != null ? $"\nObservación: {caja.Apertura.Observacion}" : "");
                TxtEstadoCaja.Text = $"🔒 Cerrada a las {caja.Apertura.FechaCierre:HH:mm}";
                TxtEstadoCaja.Foreground = Pincel(diferencia == 0 ? "#A8C08A" : "#D9C27E");
                return;
            }

            PanelCerrada.Visibility = Visibility.Collapsed;
            PanelAbierta.Visibility = futuro ? Visibility.Collapsed : Visibility.Visible;
            TxtEstadoCaja.Text = futuro ? "Todavía no llegó este día" : caja.Apertura == null ? "Sin abrir" : "Abierta";
            TxtEstadoCaja.Foreground = Pincel("#A9A59D");

            // Sin apertura se propone el efectivo con que se cerró el último día
            decimal inicial = caja.Apertura?.EfectivoInicial ?? ServicioCaja.EfectivoInicialSugerido(db, Dia);
            TxtInicial.Text = Plata(inicial);
            TxtEsperado.Text = $"{inicial + caja.Saldo("Efectivo"):C}";
            TxtContado.Text = "";
            TxtObservacion.Text = "";
        }

        private static SolidColorBrush Pincel(string color) =>
            new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));

        private void MostrarError(string mensaje)
        {
            TxtMensajeArqueo.Text = mensaje;
            TxtMensajeArqueo.Visibility = Visibility.Visible;
        }

        private void BtnAbrir_Click(object sender, RoutedEventArgs e)
        {
            if (!ConversorNumeros.TryParseDecimal(TxtInicial.Text, out decimal inicial) || inicial < 0)
            {
                MostrarError("El efectivo al abrir no es válido.");
                return;
            }
            Ejecutar(db => ServicioCaja.Abrir(db, Dia, inicial, _vendedorActual?.Id));
        }

        private void BtnCerrar_Click(object sender, RoutedEventArgs e)
        {
            if (!ConversorNumeros.TryParseDecimal(TxtInicial.Text, out decimal inicial) || inicial < 0)
            {
                MostrarError("El efectivo al abrir no es válido.");
                return;
            }
            if (!ConversorNumeros.TryParseDecimal(TxtContado.Text, out decimal contado) || contado < 0)
            {
                MostrarError("Escribí cuánto efectivo contaste en la caja.");
                return;
            }

            decimal esperado;
            try
            {
                using var db = new AppDbContext();
                esperado = inicial + CajaDelDia.Armar(db, Dia).Saldo("Efectivo");
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "leer la caja");
                return;
            }
            decimal dif = contado - esperado;
            var confirmacion = new Confirmacion($"Cerrar la caja del {Dia:dd/MM/yyyy}")
                .Dato("Efectivo al abrir", $"{inicial:C}")
                .Dato("Tendría que haber", $"{esperado:C}")
                .Dato("Contaste", $"{contado:C}")
                .Dato("Observación", TxtObservacion.Text.Trim())
                .Total(dif == 0 ? "Cuadra justo" : dif > 0 ? $"Sobran {dif:C}" : $"Faltan {-dif:C}")
                .Aviso(dif < 0 ? "Antes de cerrar, revisá si quedó algún cobro o gasto sin cargar." : null)
                .Boton("🔒 Cerrar caja");
            if (!confirmacion.Pedir(this))
                return;

            CajaDelDia caja = null;
            Ejecutar(db =>
            {
                // Se guarda el efectivo inicial escrito (por si se cambió) y se cierra
                ServicioCaja.Abrir(db, Dia, inicial, _vendedorActual?.Id);
                caja = ServicioCaja.Cerrar(db, Dia, contado, TxtObservacion.Text, _vendedorActual?.Id);
            });

            if (caja?.Diferencia is decimal diferencia && diferencia != 0)
                MessageBox.Show(diferencia > 0
                        ? $"Caja cerrada. Sobran {diferencia:C}: hay más efectivo del que debería."
                        : $"Caja cerrada. Faltan {-diferencia:C}: hay menos efectivo del que debería.\n\n" +
                          "Revisá si quedó algún cobro o gasto sin cargar (podés reabrir la caja para corregirlo).",
                    "Caja cerrada", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnReabrir_Click(object sender, RoutedEventArgs e)
        {
            var respuesta = MessageBox.Show($"¿Reabrir la caja del {Dia:dd/MM/yyyy}? Se borra lo contado y habrá que volver a cerrarla.",
                "Reabrir caja", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (respuesta == MessageBoxResult.Yes)
                Ejecutar(db => ServicioCaja.Reabrir(db, Dia));
        }

        private void BtnGasto_Click(object sender, RoutedEventArgs e)
        {
            if (GastoWindow.Mostrar(this, Dia, _vendedorActual?.Id))
                Cargar();
        }

        private void BtnEliminarGasto_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is not MovimientoCaja { GastoId: int gastoId } movimiento)
                return;
            // El pago de una compra: al borrarlo, la compra vuelve a quedar debiendo al proveedor
            string aviso = movimiento.Cliente.StartsWith($"{ServicioCaja.PagoProveedor}: Compra N°")
                ? "\n\nEs el pago de una compra: la compra vuelve a quedar como \"debe\" en el Historial de compras." : "";
            var respuesta = MessageBox.Show($"¿Eliminar el gasto \"{movimiento.Cliente}\" de {-movimiento.Importe:C}?{aviso}",
                "Eliminar gasto", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (respuesta == MessageBoxResult.Yes)
                Ejecutar(db => ServicioCaja.EliminarGasto(db, gastoId));
        }

        private void Ejecutar(Action<AppDbContext> accion)
        {
            try
            {
                using var db = new AppDbContext();
                accion(db);
            }
            catch (InvalidOperationException ex)
            {
                Cargar();
                MostrarError(ex.Message);
                return;
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "guardar la caja");
            }
            Cargar();
        }

        // Arqueo en papel del día elegido, con lugar para anotar el efectivo contado y firmar
        private void BtnImprimir_Click(object sender, RoutedEventArgs e)
        {
            CajaDelDia caja;
            try
            {
                using (var db = new AppDbContext())
                    caja = CajaDelDia.Armar(db, Dia);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "preparar la caja para imprimir");
                return;
            }

            var negocio = ServicioDocumentos.Negocio();
            VistaPreviaWindow.Mostrar(this, $"Caja del día {Dia:dd/MM/yyyy}", () => DocumentosImpresos.Caja(caja, negocio));
        }

        private static string Detalle(CajaDelDia caja, string metodo) =>
            caja.Devuelto(metodo) > 0
                ? $"Cobrado {caja.Cobrado(metodo):C} − devuelto {caja.Devuelto(metodo):C}"
                : $"Cobrado {caja.Cobrado(metodo):C}";
    }
}
