using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Pantalla de Inicio: resumen del negocio. Los botones no navegan solos: avisan con un evento
    // y la ventana principal decide qué pantalla abrir.
    public partial class InicioView : UserControl, IVistaActualizable
    {
        // Alto máximo de una barra del gráfico (tiene que coincidir con las líneas guía del XAML)
        private const double AltoGrafico = 110;

        // Congelados: así se pueden usar desde cualquier ventana (si no, la segunda vez que se abre el Inicio
        // en otro hilo, WPF no deja usarlos)
        private static readonly Brush ColorSube = Congelado(Color.FromRgb(0xA8, 0xC0, 0x8A));
        private static readonly Brush ColorBaja = Congelado(Color.FromRgb(0xCC, 0x8B, 0x7E));
        private static readonly Brush ColorIgual = Congelado(Color.FromRgb(0xA9, 0xA5, 0x9D));

        private static Brush Congelado(Color color)
        {
            var pincel = new SolidColorBrush(color);
            pincel.Freeze();
            return pincel;
        }

        // Para descartar el resultado de una carga si mientras tanto empezó otra más nueva
        private int _cargaActual;

        public event EventHandler VerPedidosClick;
        public event EventHandler IrAPedidosClick;
        public event EventHandler VerEntregasClick;
        public event EventHandler RegistrarPedidoClick;
        public event EventHandler RegistrarClienteClick;
        public event EventHandler RegistrarPagoClick;
        public event EventHandler RegistrarProductosClick;
        public event EventHandler VerReportesClick;
        public event EventHandler VerStockBajoClick;
        public event EventHandler VerClientesConDeudaClick;
        public event EventHandler CopiasSeguridadClick;
        public event EventHandler VerGananciasClick;

        public InicioView(Vendedor vendedor)
        {
            InitializeComponent();

            _ = CargarAsync();
        }

        // Al volver al Inicio se leen otra vez los datos, sin borrar lo que ya se ve mientras tanto
        public void Actualizar() => _ = CargarAsync();

        private async Task CargarAsync()
        {
            int carga = ++_cargaActual;
            var hoy = DateTime.Today;
            try
            {
                // Las consultas se hacen fuera de la pantalla para que no se congele mientras tanto
                string avisoCopia = null;
                var resumen = await Task.Run(() =>
                {
                    avisoCopia = AvisoCopia(hoy);
                    using (var db = new AppDbContext())
                        return ServicioInicio.Armar(db, hoy);
                });
                if (carga != _cargaActual)
                    return;

                Mostrar(resumen);
                TxtAvisoCopia.Text = avisoCopia;
                PanelAvisoCopia.Visibility = avisoCopia != null ? Visibility.Visible : Visibility.Collapsed;
                PanelError.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                if (carga != _cargaActual)
                    return;

                Errores.Registrar(ex, "Error al cargar el Inicio");
                TxtError.Text = Errores.Causa(ex) is string causa
                    ? $"No se pudo cargar el resumen: {causa}"
                    : $"No se pudo cargar el resumen: {ex.GetBaseException().Message}. Tocá Reintentar.";
                PanelError.Visibility = Visibility.Visible;
                TxtCargando.Visibility = Visibility.Collapsed;
            }
        }

        private void Mostrar(ResumenInicio resumen)
        {
            // Tarjetas
            TxtVentasHoy.Text = $"{resumen.VentasHoy:C}";
            MostrarVariacion(resumen.VentasHoy, resumen.VentasAyer);
            // En las tarjetas, sin centavos para que entren en un renglón (el importe exacto está en Reportes de ventas)
            // Lo que entró hoy en plata: puede ser distinto de lo vendido (pagos de pedidos de otros días,
            // ventas en cuenta corriente que todavía no se pagaron, devoluciones)
            TxtCobradoHoy.Text = $"Cobrado hoy: {resumen.CobradoHoy:C0}";
            TxtCobradoEfectivo.Text = $"En efectivo: {resumen.EfectivoHoy:C0}";
            TxtCobradoHoy.ToolTip = TxtCobradoEfectivo.ToolTip =
                $"Cobrado hoy: {resumen.CobradoHoy:C} ({resumen.EfectivoHoy:C} en efectivo y " +
                $"{resumen.TransferenciaHoy:C} por transferencia). Incluye pagos de pedidos de otros días " +
                "y descuenta lo devuelto hoy.";
            TxtPedidosPendientes.Text = resumen.PedidosPendientes.ToString();
            TxtPedidosPendientesDetalle.Text = $"{resumen.PedidosPorPreparar} por preparar · {resumen.PedidosEnPreparacion} en prep.";
            TxtPedidosNuevosHoy.Text = $"{resumen.PedidosNuevosHoy} nuevo(s) hoy";
            TxtEntregasPendientes.Text = resumen.EntregasPendientes.ToString();
            TxtClientesConDeuda.Text = resumen.ClientesConDeuda.ToString();
            TxtDeudaTotal.Text = $"Deben {resumen.DeudaTotal:C0} en total";
            TxtStockBajo.Text = resumen.ProductosStockBajo.ToString();
            TxtSinStock.Text = resumen.ProductosSinStock > 0
                ? $"{resumen.ProductosSinStock} sin stock"
                : "En el mínimo o por debajo";

            // Listas
            foreach (var pedido in resumen.PedidosRecientes)
                pedido.ColorEstado = ConsultarEstadoPedidoView.ColorEstado(pedido.Estado);
            foreach (var entrega in resumen.EntregasProximas)
                entrega.ColorEstado = ConsultarEstadoPedidoView.ColorEstado(entrega.Estado);

            LstPedidosRecientes.ItemsSource = resumen.PedidosRecientes;
            TxtSinPedidos.Visibility = Vacia(resumen.PedidosRecientes.Count);
            LstEntregas.ItemsSource = resumen.EntregasProximas;
            TxtSinEntregas.Visibility = Vacia(resumen.EntregasProximas.Count);
            LstStockBajo.ItemsSource = resumen.StockBajo;
            TxtSinStockBajo.Visibility = Vacia(resumen.StockBajo.Count);
            LstDeudores.ItemsSource = resumen.MayoresDeudores;
            TxtSinDeudores.Visibility = Vacia(resumen.MayoresDeudores.Count);

            LstTareas.ItemsSource = resumen.Tareas;
            TxtContadorTareas.Text = resumen.Tareas.Count(t => t.HayPendientes).ToString();

            MostrarGrafico(resumen);

            TxtCargando.Visibility = Visibility.Collapsed;
            PanelContenido.Visibility = Visibility.Visible;
        }

        // Texto del aviso si la última copia de seguridad es vieja (o si nunca se hizo); null si está al día.
        // Si no se puede leer la carpeta de copias, no se avisa: no es motivo para que falle el Inicio.
        private static string AvisoCopia(DateTime hoy)
        {
            DateTime? ultima;
            try { ultima = ServicioCopias.UltimaCopia(); }
            catch (Exception ex)
            {
                Errores.Registrar(ex, "Error al revisar las copias de seguridad");
                return null;
            }

            if (ultima == null)
                return "⚠ Todavía no hay copias de seguridad.";

            int dias = (hoy - ultima.Value.Date).Days;
            return dias >= ServicioCopias.DiasParaAvisar
                ? $"⚠ Hace {dias} días sin copia de seguridad."
                : null;
        }

        private static Visibility Vacia(int cantidad) => cantidad == 0 ? Visibility.Visible : Visibility.Collapsed;

        // Diferencia con lo vendido ayer: verde si se vendió más, terracota si se vendió menos
        private void MostrarVariacion(decimal hoy, decimal ayer)
        {
            decimal diferencia = hoy - ayer;
            string porcentaje = ayer > 0 ? $"{Math.Abs(diferencia / ayer):0%}" : "";

            if (diferencia > 0)
            {
                TxtVariacionVentas.Text = ayer > 0 ? $"▲ {porcentaje}" : "▲";
                TxtVariacionVentas.ToolTip = $"{diferencia:C} más que ayer ({ayer:C})";
                TxtVariacionVentas.Foreground = ColorSube;
            }
            else if (diferencia < 0)
            {
                TxtVariacionVentas.Text = $"▼ {porcentaje}";
                TxtVariacionVentas.ToolTip = $"{-diferencia:C} menos que ayer ({ayer:C})";
                TxtVariacionVentas.Foreground = ColorBaja;
            }
            else
            {
                TxtVariacionVentas.Text = "= ayer";
                TxtVariacionVentas.ToolTip = "Igual que ayer";
                TxtVariacionVentas.Foreground = ColorIgual;
            }
        }

        // Las barras se escalan contra un tope "redondo" (por ejemplo $ 50.000) que se muestra en el eje
        private void MostrarGrafico(ResumenInicio resumen)
        {
            decimal maximo = resumen.Ventas.Count > 0 ? resumen.Ventas.Max(v => v.Importe) : 0;
            decimal tope = TopeRedondo(maximo);

            foreach (var venta in resumen.Ventas)
                venta.AltoBarra = tope > 0 && venta.Importe > 0
                    ? Math.Max(2, (double)(venta.Importe / tope) * AltoGrafico)
                    : 0;

            TxtEjeTope.Text = tope > 0 ? VentaDia.Corto(tope) : "";
            TxtEjeMitad.Text = tope > 0 ? VentaDia.Corto(tope / 2) : "";
            LstVentas.ItemsSource = resumen.Ventas;
        }

        // El número "redondo" más chico que no es menor que el máximo: 1, 2, 2,5, 5 o 10 por una potencia de 10
        private static decimal TopeRedondo(decimal maximo)
        {
            if (maximo <= 0)
                return 0;

            decimal potencia = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)maximo)));
            foreach (var paso in new[] { 1m, 2m, 2.5m, 5m, 10m })
                if (paso * potencia >= maximo)
                    return paso * potencia;
            return 10 * potencia;
        }

        private void BtnReintentar_Click(object sender, RoutedEventArgs e)
        {
            TxtError.Text = "Reintentando…";
            _ = CargarAsync();
        }

        private void BtnVerPedidos_Click(object sender, RoutedEventArgs e) => VerPedidosClick?.Invoke(this, EventArgs.Empty);
        private void BtnIrAPedidos_Click(object sender, RoutedEventArgs e) => IrAPedidosClick?.Invoke(this, EventArgs.Empty);
        private void BtnVerEntregas_Click(object sender, RoutedEventArgs e) => VerEntregasClick?.Invoke(this, EventArgs.Empty);
        private void BtnRegistrarPedido_Click(object sender, RoutedEventArgs e) => RegistrarPedidoClick?.Invoke(this, EventArgs.Empty);
        private void BtnRegistrarCliente_Click(object sender, RoutedEventArgs e) => RegistrarClienteClick?.Invoke(this, EventArgs.Empty);
        private void BtnRegistrarPago_Click(object sender, RoutedEventArgs e) => RegistrarPagoClick?.Invoke(this, EventArgs.Empty);
        private void BtnRegistrarProductos_Click(object sender, RoutedEventArgs e) => RegistrarProductosClick?.Invoke(this, EventArgs.Empty);
        private void BtnVerReportes_Click(object sender, RoutedEventArgs e) => VerReportesClick?.Invoke(this, EventArgs.Empty);
        private void BtnVerStockBajo_Click(object sender, RoutedEventArgs e) => VerStockBajoClick?.Invoke(this, EventArgs.Empty);
        private void BtnVerClientesConDeuda_Click(object sender, RoutedEventArgs e) => VerClientesConDeudaClick?.Invoke(this, EventArgs.Empty);
        private void BtnCopiasSeguridad_Click(object sender, RoutedEventArgs e) => CopiasSeguridadClick?.Invoke(this, EventArgs.Empty);
        private void BtnVerGanancias_Click(object sender, RoutedEventArgs e) => VerGananciasClick?.Invoke(this, EventArgs.Empty);
    }
}
