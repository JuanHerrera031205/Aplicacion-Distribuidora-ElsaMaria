using System;
using System.Windows;
using System.Windows.Controls;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Caja de un día (por defecto hoy): cobros y devoluciones por método, para hacer el arqueo
    public partial class CajaView : UserControl, IVistaActualizable
    {
        public CajaView()
        {
            InitializeComponent();
            DtpDia.SelectedDate = DateTime.Today;   // dispara la carga
        }

        // Al volver a esta pantalla se leen otra vez los movimientos del día elegido (pudo haber cobros nuevos)
        public void Actualizar() => Cargar();

        private void DtpDia_SelectedDateChanged(object sender, SelectionChangedEventArgs e) => Cargar();

        private void BtnDiaAnterior_Click(object sender, RoutedEventArgs e) => MoverDia(-1);
        private void BtnDiaSiguiente_Click(object sender, RoutedEventArgs e) => MoverDia(1);
        private void BtnHoy_Click(object sender, RoutedEventArgs e) => DtpDia.SelectedDate = DateTime.Today;

        private void MoverDia(int dias) =>
            DtpDia.SelectedDate = (DtpDia.SelectedDate ?? DateTime.Today).AddDays(dias);

        private void Cargar()
        {
            // Durante InitializeComponent todavía no existen las tarjetas
            if (TxtEfectivo == null)
                return;

            var dia = DtpDia.SelectedDate ?? DateTime.Today;
            try
            {
                using (var db = new AppDbContext())
                {
                    var caja = CajaDelDia.Armar(db, dia);

                    TxtEfectivo.Text = $"{caja.Neto("Efectivo"):C}";
                    TxtEfectivoDetalle.Text = Detalle(caja, "Efectivo");
                    TxtTransferencias.Text = $"{caja.Neto("Transferencia"):C}";
                    TxtTransferenciasDetalle.Text = Detalle(caja, "Transferencia");
                    TxtDevuelto.Text = $"{caja.Devuelto():C}";
                    TxtNeto.Text = $"{caja.Neto():C}";
                    int cobros = caja.Movimientos.Count(m => !m.EsDevolucion);
                    int devoluciones = caja.Movimientos.Count - cobros;
                    TxtCantidad.Text = $"{cobros} cobro(s)" + (devoluciones > 0 ? $", {devoluciones} devolución(es)" : "");

                    DgMovimientos.ItemsSource = caja.Movimientos;
                    TxtSinMovimientos.Visibility = caja.Movimientos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar la caja");
            }
        }

        // Arqueo en papel del día elegido, con lugar para anotar el efectivo contado y firmar
        private void BtnImprimir_Click(object sender, RoutedEventArgs e)
        {
            var dia = DtpDia.SelectedDate ?? DateTime.Today;
            CajaDelDia caja;
            try
            {
                using (var db = new AppDbContext())
                    caja = CajaDelDia.Armar(db, dia);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "preparar la caja para imprimir");
                return;
            }

            var negocio = ServicioDocumentos.Negocio();
            VistaPreviaWindow.Mostrar(this, $"Caja del día {dia:dd/MM/yyyy}", () => DocumentosImpresos.Caja(caja, negocio));
        }

        private static string Detalle(CajaDelDia caja, string metodo) =>
            caja.Devuelto(metodo) > 0
                ? $"Cobrado {caja.Cobrado(metodo):C} − devuelto {caja.Devuelto(metodo):C}"
                : $"Cobrado {caja.Cobrado(metodo):C}";
    }
}
