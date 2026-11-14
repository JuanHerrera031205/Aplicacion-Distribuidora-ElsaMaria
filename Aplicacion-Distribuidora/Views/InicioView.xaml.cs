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
        private const double AltoGrafico = 140;

        private static readonly Brush ColorSube = new SolidColorBrush(Color.FromRgb(0xA8, 0xC0, 0x8A));
        private static readonly Brush ColorBaja = new SolidColorBrush(Color.FromRgb(0xCC, 0x8B, 0x7E));
        private static readonly Brush ColorIgual = new SolidColorBrush(Color.FromRgb(0x7A, 0x76, 0x6F));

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
        public event EventHandler VerVentasClick;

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
            TxtVentasMetodos.Text = $"Efectivo {resumen.EfectivoHoy:C} · transf. {resumen.TransferenciaHoy:C}";
            TxtDeudaProveedores.Text = $"{resumen.DeudaProveedores:C}";
            TxtComprasSinPagar.Text = resumen.ComprasSinPagar == 0
                ? "Todas las compras pagadas"
                : $"{resumen.ComprasSinPagar} compra(s) sin pagar";
            TxtPagadoProveedores.Text = $"Pagado este mes: {resumen.PagadoProveedoresMes:C}";
            TxtPedidosPendientes.Text = resumen.PedidosPendientes.ToString();
            TxtPedidosPendientesDetalle.Text =
                $"{resumen.PedidosPorPreparar} por preparar, {resumen.PedidosEnPreparacion} en preparación · {resumen.PedidosNuevosHoy} nuevo(s) hoy";
            TxtEntregasPendientes.Text = resumen.EntregasPendientes.ToString();
            TxtClientesConDeuda.Text = resumen.ClientesConDeuda.ToString();
            TxtDeudaTotal.Text = $"Deben en total: {resumen.DeudaTotal:C}";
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
                return "Todavía no se hizo ninguna copia de seguridad de los datos.";

            int dias = (hoy - ultima.Value.Date).Days;
            return dias >= ServicioCopias.DiasParaAvisar
                ? $"Hace {dias} días que no se hace una copia de seguridad de los datos."
                : null;
        }

        private static Visibility Vacia(int cantidad) => cantidad == 0 ? Visibility.Visible : Visibility.Collapsed;

        // Diferencia con lo vendido ayer: verde si se vendió más, terracota si se vendió menos
        private void MostrarVariacion(decimal hoy, decimal ayer)
        {
            decimal diferencia = hoy - ayer;
            string porcentaje = ayer > 0 ? $" ({diferencia / ayer:+0%;-0%})" : "";

            if (diferencia > 0)
            {
                TxtVariacionVentas.Text = $"▲ {diferencia:C}{porcentaje} vs. ayer";
                TxtVariacionVentas.Foreground = ColorSube;
            }
            else if (diferencia < 0)
            {
                TxtVariacionVentas.Text = $"▼ {-diferencia:C}{porcentaje} vs. ayer";
                TxtVariacionVentas.Foreground = ColorBaja;
            }
            else
            {
                TxtVariacionVentas.Text = "Igual que ayer";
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

            TxtEjeTope.Text = tope > 0 ? $"{tope:C0}" : "";
            TxtEjeMitad.Text = tope > 0 ? $"{tope / 2:C0}" : "";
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
        private void BtnVerVentas_Click(object sender, RoutedEventArgs e) => VerVentasClick?.Invoke(this, EventArgs.Empty);
    }
}
