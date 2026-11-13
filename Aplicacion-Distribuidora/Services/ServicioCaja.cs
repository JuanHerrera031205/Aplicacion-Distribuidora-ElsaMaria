using System;
using System.Collections.Generic;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Services
{
    // Un movimiento de dinero del día: un cobro, la devolución de un cobro (pedido cancelado o modificado)
    // o un gasto
    public class MovimientoCaja
    {
        public const string Cobro = "Cobro";
        public const string Devolucion = "Devolución";
        public const string Gasto = "Gasto";

        public DateTime Hora { get; set; }
        public string Tipo { get; set; }
        public int? PedidoId { get; set; }      // vacío en los gastos
        public int? GastoId { get; set; }       // vacío en cobros y devoluciones
        public string Cliente { get; set; }     // en los gastos: categoría y descripción
        public string Metodo { get; set; }
        public decimal Importe { get; set; }    // las devoluciones y los gastos van en negativo

        public bool EsDevolucion => Tipo == Devolucion;
        public bool EsGasto => Tipo == Gasto;
        public bool EsSalida => Importe < 0;
    }

    // Caja de un día, para el arqueo: lo que entró y salió, separado por método de pago.
    // Un pago cuenta el día en que se cobró; si después se anuló (pedido cancelado), la devolución
    // cuenta el día en que se devolvió el dinero. Así cada día muestra lo que pasó realmente por la caja.
    public class CajaDelDia
    {
        public static readonly string[] Metodos = { "Efectivo", "Transferencia" };

        public DateTime Dia { get; set; }
        public List<MovimientoCaja> Movimientos { get; set; } = new List<MovimientoCaja>();

        // Apertura y cierre (null si todavía no se abrió)
        public CierreCaja Apertura { get; set; }

        private IEnumerable<MovimientoCaja> De(string tipo, string metodo) =>
            Movimientos.Where(m => m.Tipo == tipo && (metodo == null || m.Metodo == metodo));

        public decimal Cobrado(string metodo = null) => De(MovimientoCaja.Cobro, metodo).Sum(m => m.Importe);

        public decimal Devuelto(string metodo = null) => -De(MovimientoCaja.Devolucion, metodo).Sum(m => m.Importe);

        public decimal Gastado(string metodo = null) => -De(MovimientoCaja.Gasto, metodo).Sum(m => m.Importe);

        // Ventas del día: cobrado menos devuelto (sin contar gastos). Es lo que muestra el gráfico del Inicio.
        public decimal Neto(string metodo = null) => Cobrado(metodo) - Devuelto(metodo);

        // Lo que quedó después de los gastos
        public decimal Saldo(string metodo = null) => Neto(metodo) - Gastado(metodo);

        public decimal EfectivoInicial => Apertura?.EfectivoInicial ?? 0;

        // Lo que tendría que haber en la caja: el efectivo con que se abrió más lo que entró menos lo que salió
        public decimal EfectivoEsperado => EfectivoInicial + Saldo("Efectivo");

        public bool Cerrada => Apertura?.Cerrada == true;

        // Contado − esperado: positivo si sobra, negativo si falta (null si no se cerró)
        public decimal? Diferencia => Apertura?.EfectivoContado - EfectivoEsperado;

        public static CajaDelDia Armar(AppDbContext db, DateTime dia)
        {
            var desde = dia.Date;
            var hasta = desde.AddDays(1);

            var pagos = db.Pagos
                .Include(pg => pg.Pedido).ThenInclude(p => p.Cliente)
                .Where(pg => (pg.Fecha >= desde && pg.Fecha < hasta)
                          || (pg.FechaAnulacion >= desde && pg.FechaAnulacion < hasta))
                .ToList();

            var movimientos = new List<MovimientoCaja>();
            foreach (var pago in pagos)
            {
                string cliente = pago.Pedido.Cliente.NombreCompleto;

                if (pago.Fecha >= desde && pago.Fecha < hasta)
                    movimientos.Add(new MovimientoCaja
                    {
                        Hora = pago.Fecha, Tipo = MovimientoCaja.Cobro, PedidoId = pago.PedidoId,
                        Cliente = cliente, Metodo = pago.MetodoPago, Importe = pago.Importe
                    });

                if (pago.FechaAnulacion >= desde && pago.FechaAnulacion < hasta)
                    movimientos.Add(new MovimientoCaja
                    {
                        Hora = pago.FechaAnulacion.Value, Tipo = MovimientoCaja.Devolucion, PedidoId = pago.PedidoId,
                        Cliente = cliente, Metodo = pago.MetodoPago, Importe = -pago.Importe
                    });
            }

            foreach (var gasto in db.Gastos.Where(g => g.Fecha >= desde && g.Fecha < hasta).ToList())
                movimientos.Add(new MovimientoCaja
                {
                    Hora = gasto.Fecha, Tipo = MovimientoCaja.Gasto, GastoId = gasto.Id,
                    Cliente = string.IsNullOrEmpty(gasto.Descripcion) ? gasto.Categoria : $"{gasto.Categoria}: {gasto.Descripcion}",
                    Metodo = gasto.MetodoPago, Importe = -gasto.Importe
                });

            return new CajaDelDia
            {
                Dia = desde,
                Movimientos = movimientos.OrderBy(m => m.Hora).ToList(),
                Apertura = db.CierresCaja.AsNoTracking().FirstOrDefault(c => c.Dia == desde)
            };
        }
    }

    public class DatosGasto
    {
        public DateTime Dia { get; set; } = DateTime.Today;
        public string Categoria { get; set; } = "";
        public string Descripcion { get; set; } = "";
        public decimal Importe { get; set; }
        public string MetodoPago { get; set; } = "Efectivo";
    }

    // Gastos, apertura y cierre de caja.
    // Los errores de validación se informan con InvalidOperationException, cuyo mensaje se muestra tal cual al usuario.
    public static class ServicioCaja
    {
        public const string PagoProveedor = "Pago a proveedor";
        public const string RetiroDueno = "Retiro del dueño";
        public const string Otro = "Otro";

        public static readonly string[] Categorias =
        {
            PagoProveedor, "Alquiler", "Servicios (luz, agua, internet)", "Impuestos", "Mantenimiento y reparaciones",
            "Bolsas y envases", "Limpieza", RetiroDueno, Otro
        };

        // Lo que no es un gasto del negocio para calcular la ganancia: pagarle al proveedor ya está en el
        // costo de la mercadería, y lo que se lleva el dueño es una ganancia que se retira, no un gasto
        public static readonly string[] NoSonGastosDelNegocio = { PagoProveedor, RetiroDueno };

        private static void ControlarAbierta(AppDbContext db, DateTime dia)
        {
            if (db.CierresCaja.Any(c => c.Dia == dia.Date && c.EfectivoContado != null))
                throw new InvalidOperationException(
                    $"La caja del {dia:dd/MM/yyyy} ya está cerrada. Para cambiar algo, primero reabrila.");
        }

        public static Gasto RegistrarGasto(AppDbContext db, DatosGasto datos, int? vendedorId)
        {
            string categoria = TextoPantalla.Normalizar(datos.Categoria);
            string descripcion = TextoPantalla.Normalizar(datos.Descripcion);

            if (!Categorias.Contains(categoria))
                throw new InvalidOperationException("Elegí la categoría del gasto.");
            if (categoria == Otro && descripcion == "")
                throw new InvalidOperationException("Con la categoría \"Otro\", escribí en qué se gastó.");
            if (descripcion.Length > 200)
                throw new InvalidOperationException("La descripción puede tener hasta 200 caracteres.");
            if (datos.Importe <= 0)
                throw new InvalidOperationException("Ingresá un importe mayor a cero.");
            if (!CajaDelDia.Metodos.Contains(datos.MetodoPago))
                throw new InvalidOperationException("Elegí si se pagó en efectivo o por transferencia.");
            if (datos.Dia.Date > DateTime.Today)
                throw new InvalidOperationException("No se puede cargar un gasto de un día que todavía no llegó.");
            ControlarAbierta(db, datos.Dia);

            // Hoy: con la hora actual. Un día anterior (un gasto que se olvidó cargar): al mediodía de ese día.
            var fecha = datos.Dia.Date == DateTime.Today ? DateTime.Now : datos.Dia.Date.AddHours(12);

            var gasto = new Gasto
            {
                Fecha = fecha,
                Categoria = categoria,
                Descripcion = descripcion == "" ? null : descripcion,
                Importe = datos.Importe,
                MetodoPago = datos.MetodoPago,
                VendedorId = vendedorId
            };
            db.Gastos.Add(gasto);
            db.SaveChanges();
            return gasto;
        }

        // Un gasto cargado por error se borra (no tiene nada que dependa de él)
        public static void EliminarGasto(AppDbContext db, int gastoId)
        {
            var gasto = db.Gastos.Find(gastoId) ?? throw new InvalidOperationException("El gasto ya no existe.");
            ControlarAbierta(db, gasto.Fecha);
            db.Gastos.Remove(gasto);
            db.SaveChanges();
        }

        // Con cuánto efectivo se propone abrir: lo que se contó al cerrar el último día cerrado antes de este
        public static decimal EfectivoInicialSugerido(AppDbContext db, DateTime dia) =>
            db.CierresCaja
                .Where(c => c.Dia < dia.Date && c.EfectivoContado != null)
                .OrderByDescending(c => c.Dia)
                .Select(c => c.EfectivoContado)
                .FirstOrDefault() ?? 0;

        // Abre la caja del día con el efectivo inicial (o lo corrige, mientras no esté cerrada)
        public static CierreCaja Abrir(AppDbContext db, DateTime dia, decimal efectivoInicial, int? vendedorId)
        {
            if (efectivoInicial < 0)
                throw new InvalidOperationException("El efectivo inicial no puede ser negativo.");
            if (dia.Date > DateTime.Today)
                throw new InvalidOperationException("No se puede abrir la caja de un día que todavía no llegó.");
            ControlarAbierta(db, dia);

            var caja = db.CierresCaja.FirstOrDefault(c => c.Dia == dia.Date);
            if (caja == null)
            {
                caja = new CierreCaja { Dia = dia.Date, VendedorId = vendedorId };
                db.CierresCaja.Add(caja);
            }
            caja.EfectivoInicial = efectivoInicial;
            db.SaveChanges();
            return caja;
        }

        // Cierra la caja con el efectivo contado. Devuelve la caja con la diferencia calculada.
        // Si no se había abierto, se abre con el efectivo sugerido.
        public static CajaDelDia Cerrar(AppDbContext db, DateTime dia, decimal efectivoContado, string observacion, int? vendedorId)
        {
            if (efectivoContado < 0)
                throw new InvalidOperationException("El efectivo contado no puede ser negativo.");
            observacion = TextoPantalla.Normalizar(observacion);
            if (observacion.Length > 200)
                throw new InvalidOperationException("La observación puede tener hasta 200 caracteres.");
            if (dia.Date > DateTime.Today)
                throw new InvalidOperationException("No se puede cerrar la caja de un día que todavía no llegó.");

            var caja = db.CierresCaja.FirstOrDefault(c => c.Dia == dia.Date);
            if (caja?.EfectivoContado != null)
                throw new InvalidOperationException("La caja de ese día ya está cerrada.");
            if (caja == null)
            {
                caja = new CierreCaja { Dia = dia.Date, EfectivoInicial = EfectivoInicialSugerido(db, dia), VendedorId = vendedorId };
                db.CierresCaja.Add(caja);
            }

            caja.EfectivoContado = efectivoContado;
            caja.FechaCierre = DateTime.Now;
            caja.Observacion = observacion == "" ? null : observacion;
            caja.VendedorId = vendedorId ?? caja.VendedorId;
            db.SaveChanges();

            return CajaDelDia.Armar(db, dia);
        }

        // Vuelve a abrir una caja cerrada (por ejemplo, para cargar un gasto que faltaba). Se borra lo contado.
        public static void Reabrir(AppDbContext db, DateTime dia)
        {
            var caja = db.CierresCaja.FirstOrDefault(c => c.Dia == dia.Date && c.EfectivoContado != null)
                ?? throw new InvalidOperationException("La caja de ese día no está cerrada.");
            caja.EfectivoContado = null;
            caja.FechaCierre = null;
            db.SaveChanges();
        }

        // Gastos de un período (días incluidos), para la ganancia. Sin contar pagos a proveedores ni retiros.
        public static decimal GastosDelNegocio(AppDbContext db, DateTime desde, DateTime hasta)
        {
            var inicio = desde.Date;
            var fin = hasta.Date.AddDays(1);
            var excluidas = NoSonGastosDelNegocio.ToList();
            return db.Gastos
                .Where(g => g.Fecha >= inicio && g.Fecha < fin && !excluidas.Contains(g.Categoria))
                .Sum(g => (decimal?)g.Importe) ?? 0;
        }
    }
}
