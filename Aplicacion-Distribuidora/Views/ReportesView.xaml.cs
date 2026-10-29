using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using System.Windows;
using System.Windows.Controls;

namespace Aplicacion_Distribuidora.Views
{
    public partial class ReportesView : UserControl, IVistaActualizable
    {
        public ReportesView()
        {
            InitializeComponent();
            _listo = true;
            Generar();
        }

        // Durante InitializeComponent los filtros avisan su primera selección antes de que exista la tabla
        private readonly bool _listo;

        // Arma las filas de la tabla a partir de los pedidos filtrados, agregando cuánto se cobró de cada uno
        // y con qué (los pagos están en la tabla Pagos, no en el pedido; puede haber varios por pedido)
        public static List<FilaReporte> ArmarFilas(AppDbContext db, IQueryable<Pedido> pedidos)
        {
            var filas = pedidos
                .OrderByDescending(p => p.Fecha)
                .Select(p => new FilaReporte
                {
                    Id = p.Id,
                    Cliente = p.Cliente,
                    Fecha = p.Fecha,
                    Estado = p.Estado,
                    FormaDePago = p.FormaDePago,
                    Total = p.Total
                })
                .ToList();

            var ids = filas.Select(f => f.Id).ToList();
            var pagos = db.Pagos.Where(pg => ids.Contains(pg.PedidoId)).ToList().ToLookup(pg => pg.PedidoId);

            foreach (var fila in filas)
            {
                var vigentes = pagos[fila.Id].Where(pg => !pg.Anulado).ToList();
                fila.Cobrado = vigentes.Sum(pg => pg.Importe);

                var metodos = string.Join(" + ", vigentes.Select(pg => pg.MetodoPago).Distinct());
                fila.MetodoPago =
                    fila.Estado == "Cancelado" ? (pagos[fila.Id].Any(pg => pg.Anulado) ? "Devuelto" : "-")
                    : fila.Cobrado == 0 ? "Sin pagar"
                    : fila.Pagado ? metodos
                    : $"{metodos} (parcial)";
            }

            return filas;
        }

        // Aplica los filtros de la pantalla. "hasta" incluye ese día completo, pero no el día siguiente.
        // estado: valor guardado en la base o "Todos". pago: "Pagados", "SinPagar" o "Todos".
        public static IQueryable<Pedido> Filtrar(AppDbContext db, IQueryable<Pedido> query,
            DateTime? desde, DateTime? hasta, string estado, string pago)
        {
            if (desde.HasValue)
            {
                var inicio = desde.Value.Date;
                query = query.Where(p => p.Fecha >= inicio);
            }

            if (hasta.HasValue)
            {
                var diaSiguiente = hasta.Value.Date.AddDays(1);
                query = query.Where(p => p.Fecha < diaSiguiente);
            }

            if (!string.IsNullOrEmpty(estado) && estado != "Todos")
                query = query.Where(p => p.Estado == estado);

            if (pago == "Pagados")
                query = query.Where(ServicioPagos.Pagados(db));
            else if (pago == "SinPagar")
                query = query.Where(p => p.Estado != "Cancelado").Where(ServicioPagos.NoPagados(db));

            return query;
        }

        // Una venta se confirma recién cuando se termina de cobrar: solo suman los pedidos pagados del todo.
        // Lo que falta cobrar de los demás (descontando lo que ya pagaron a cuenta) va en SinCobrar.
        // Los cancelados no suman en ninguno de los dos (al cancelarlos, sus pagos se anulan).
        public static decimal TotalVentas(IEnumerable<FilaReporte> filas) =>
            filas.Where(f => f.Pagado && f.Estado != "Cancelado").Sum(f => f.Total);

        public static decimal SinCobrar(IEnumerable<FilaReporte> filas) =>
            filas.Where(f => !f.Pagado && f.Estado != "Cancelado").Sum(f => f.Total - f.Cobrado);

        // Lo que ya se cobró a cuenta de pedidos que todavía no están pagados del todo
        public static decimal ACuenta(IEnumerable<FilaReporte> filas) =>
            filas.Where(f => !f.Pagado && f.Estado != "Cancelado").Sum(f => f.Cobrado);

        // Pedidos que cuentan como venta (los cancelados se ven en la tabla, pero no cuentan)
        public static int PedidosValidos(IEnumerable<FilaReporte> filas) =>
            filas.Count(f => f.Estado != "Cancelado");

        // Al volver a esta pantalla se repite el reporte con los filtros elegidos y los datos actuales
        public void Actualizar() => Generar();

        // Cambió una fecha o un filtro: el reporte se vuelve a generar enseguida, sin botón
        private void Filtro_Cambio(object sender, RoutedEventArgs e)
        {
            if (_listo)
                Generar();
        }

        private void Generar()
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    // Con las fechas al revés no hay ningún pedido posible: se explica en lugar de mostrar la tabla vacía
                    bool fechasAlReves = DtpDesde.SelectedDate > DtpHasta.SelectedDate;

                    var query = db.Pedidos.AsQueryable();

                    query = Filtrar(db, query, DtpDesde.SelectedDate, DtpHasta.SelectedDate,
                        (CmbEstado.SelectedItem as ComboBoxItem)?.Tag as string,
                        (CmbPago.SelectedItem as ComboBoxItem)?.Tag as string);

                    var pedidos = ArmarFilas(db, query);

                    DgReporte.ItemsSource = pedidos;
                    OrdenadorTabla.Aplicar(DgReporte, CmbOrdenarPor, CmbDireccion);

                    // Tarjetas que usan los filtros: solo los pedidos de la tabla
                    int cancelados = pedidos.Count - PedidosValidos(pedidos);
                    TxtTotalPedidos.Text = PedidosValidos(pedidos).ToString();
                    TxtCancelados.Text = cancelados > 0 ? $"+ {cancelados} cancelado(s), que no cuentan" : "Sin cancelados";
                    TxtTotalVentas.Text = $"{TotalVentas(pedidos):C}";
                    decimal sinCobrar = SinCobrar(pedidos), aCuenta = ACuenta(pedidos);
                    TxtPendienteCobro.Text = sinCobrar == 0 ? "Todo cobrado"
                        : aCuenta > 0 ? $"Sin cobrar: {sinCobrar:C} (ya entregaron {aCuenta:C} a cuenta)"
                        : $"Sin cobrar: {sinCobrar:C}";

                    // Tarjetas de deuda: lo que se debe hoy, sin filtros. Las dos con la misma regla.
                    TxtTotalDeuda.Text = $"{ServicioPagos.Deuda(db, "CuentaCorriente"):C}";
                    TxtDeudaContado.Text = $"{ServicioPagos.Deuda(db, "Contado"):C}";

                    TxtListaVacia.Text = fechasAlReves
                        ? "La fecha \"Desde\" es posterior a la fecha \"Hasta\". Revisá las fechas."
                        : "No hay pedidos con esos filtros.";
                    TxtListaVacia.Visibility = pedidos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "generar reporte");
            }
        }

        private void CmbOrden_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            OrdenadorTabla.Aplicar(DgReporte, CmbOrdenarPor, CmbDireccion);
        }
    }

    // Una fila del reporte. Los nombres coinciden con los de Pedido para que la tabla y el
    // ordenamiento ("Cliente.Nombre", "FormaDePago", etc.) sigan funcionando igual.
    public class FilaReporte
    {
        public int Id { get; set; }
        public Cliente Cliente { get; set; }
        public DateTime Fecha { get; set; }
        public string Estado { get; set; }
        public string FormaDePago { get; set; }
        public decimal Total { get; set; }
        public string MetodoPago { get; set; }
        public decimal Cobrado { get; set; }
        public bool Pagado => Cobrado >= Total;

        public int OrdenEstado => ServicioPedidos.OrdenEstado(Estado);
    }
}
