using System;
using System.Collections.Generic;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Services
{
    // Un movimiento de dinero del día: un cobro, o la devolución de un cobro al cancelar un pedido
    public class MovimientoCaja
    {
        public DateTime Hora { get; set; }
        public string Tipo { get; set; }        // "Cobro" o "Devolución"
        public int PedidoId { get; set; }
        public string Cliente { get; set; }
        public string Metodo { get; set; }
        public decimal Importe { get; set; }    // las devoluciones van en negativo

        public bool EsDevolucion => Importe < 0;
    }

    // Caja de un día, para el arqueo: lo que entró y salió, separado por método de pago.
    // Un pago cuenta el día en que se cobró; si después se anuló (pedido cancelado), la devolución
    // cuenta el día en que se devolvió el dinero. Así cada día muestra lo que pasó realmente por la caja.
    public class CajaDelDia
    {
        public static readonly string[] Metodos = { "Efectivo", "Transferencia" };

        public DateTime Dia { get; set; }
        public List<MovimientoCaja> Movimientos { get; set; } = new List<MovimientoCaja>();

        public decimal Cobrado(string metodo = null) =>
            Movimientos.Where(m => !m.EsDevolucion && (metodo == null || m.Metodo == metodo)).Sum(m => m.Importe);

        public decimal Devuelto(string metodo = null) =>
            -Movimientos.Where(m => m.EsDevolucion && (metodo == null || m.Metodo == metodo)).Sum(m => m.Importe);

        // Lo que quedó: cobrado menos devuelto. Para "Efectivo" es lo que tendría que haber en la caja.
        public decimal Neto(string metodo = null) => Cobrado(metodo) - Devuelto(metodo);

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
                        Hora = pago.Fecha, Tipo = "Cobro", PedidoId = pago.PedidoId,
                        Cliente = cliente, Metodo = pago.MetodoPago, Importe = pago.Importe
                    });

                if (pago.FechaAnulacion >= desde && pago.FechaAnulacion < hasta)
                    movimientos.Add(new MovimientoCaja
                    {
                        Hora = pago.FechaAnulacion.Value, Tipo = "Devolución", PedidoId = pago.PedidoId,
                        Cliente = cliente, Metodo = pago.MetodoPago, Importe = -pago.Importe
                    });
            }

            return new CajaDelDia { Dia = desde, Movimientos = movimientos.OrderBy(m => m.Hora).ToList() };
        }
    }
}
