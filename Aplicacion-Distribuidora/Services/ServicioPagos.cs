using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Services
{
    // Reglas de negocio para registrar pagos.
    // Un pedido puede pagarse en varias partes: queda pagado cuando la suma de sus pagos (sin contar los
    // anulados) llega al total. Así el campo Estado queda libre para el estado de entrega.
    public static class ServicioPagos
    {
        // Única definición de "pedido pagado", para usar dentro de las consultas a la base
        public static Expression<Func<Pedido, bool>> Pagados(AppDbContext db) =>
            p => db.Pagos.Where(pg => pg.PedidoId == p.Id && !pg.Anulado).Sum(pg => pg.Importe) >= p.Total;

        public static Expression<Func<Pedido, bool>> NoPagados(AppDbContext db) =>
            p => db.Pagos.Where(pg => pg.PedidoId == p.Id && !pg.Anulado).Sum(pg => pg.Importe) < p.Total;

        // Lo cobrado de un pedido (sin contar pagos anulados)
        public static decimal Cobrado(AppDbContext db, int pedidoId) =>
            db.Pagos.Where(pg => pg.PedidoId == pedidoId && !pg.Anulado).Sum(pg => pg.Importe);

        // Lo cobrado de varios pedidos a la vez: pedido → importe (los que no tienen pagos no aparecen)
        public static Dictionary<int, decimal> CobradoPorPedido(AppDbContext db, IEnumerable<int> pedidoIds)
        {
            var ids = pedidoIds.ToList();
            return db.Pagos
                .Where(pg => ids.Contains(pg.PedidoId) && !pg.Anulado)
                .GroupBy(pg => pg.PedidoId)
                .Select(g => new { PedidoId = g.Key, Importe = g.Sum(pg => pg.Importe) })
                .ToDictionary(x => x.PedidoId, x => x.Importe);
        }

        // Cómo se muestra el pago de un pedido en todas las pantallas.
        // Corto (para columnas angostas): "Pagado", "Parcial" o "Sin pagar". Completo: con los importes.
        public static string TextoPagoCorto(decimal cobrado, decimal total) =>
            cobrado >= total ? "Pagado" : cobrado > 0 ? "Parcial" : "Sin pagar";

        public static string TextoPago(decimal cobrado, decimal total) =>
            cobrado > 0 && cobrado < total
                ? $"Parcial: pagó {cobrado:C} de {total:C}"
                : TextoPagoCorto(cobrado, total);

        public static bool EstaPagado(AppDbContext db, Pedido pedido) =>
            db.Pedidos.Where(p => p.Id == pedido.Id).Any(Pagados(db));

        // Pedidos que todavía se pueden cobrar: ni pagados del todo ni cancelados
        public static IQueryable<Pedido> PendientesDePago(AppDbContext db) =>
            db.Pedidos.Where(p => p.Estado != "Cancelado").Where(NoPagados(db));

        // Lo que falta cobrar de cada pedido pendiente
        private static List<decimal> Restantes(IQueryable<Pedido> pedidos, AppDbContext db) =>
            pedidos
                .Select(p => p.Total - db.Pagos.Where(pg => pg.PedidoId == p.Id && !pg.Anulado).Sum(pg => pg.Importe))
                .ToList();

        // Única definición de deuda: lo que falta cobrar de los pedidos sin pagar ni cancelar, del tipo de
        // cliente indicado ("Contado" o "CuentaCorriente") y, si se indica, de un solo cliente.
        // Reportes la usa para las dos tarjetas de deuda, y el saldo de cuenta corriente se calcula con ella.
        public static decimal Deuda(AppDbContext db, string formaDePago, int? clienteId = null) =>
            Restantes(PendientesDePago(db)
                .Where(p => p.FormaDePago == formaDePago && (clienteId == null || p.ClienteId == clienteId)), db)
                .Sum();

        // Lo que debe cada cliente (de contado o de cuenta corriente): cliente → importe. Los que no deben no aparecen.
        public static Dictionary<int, decimal> DeudaPorCliente(AppDbContext db) =>
            PendientesDePago(db)
                .Select(p => new
                {
                    p.ClienteId,
                    Falta = p.Total - db.Pagos.Where(pg => pg.PedidoId == p.Id && !pg.Anulado).Sum(pg => pg.Importe)
                })
                .ToList()
                .GroupBy(x => x.ClienteId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Falta));

        // Pedidos sin pagar de un cliente (de contado o de cuenta corriente) y lo que falta cobrar de ellos
        public static (int Pedidos, decimal Importe) DeudaDe(AppDbContext db, int clienteId)
        {
            var restantes = Restantes(PendientesDePago(db).Where(p => p.ClienteId == clienteId), db);
            return (restantes.Count, restantes.Sum());
        }

        // El saldo de cuenta corriente no se suma ni se resta a mano: se vuelve a calcular a partir de los
        // pedidos, con la misma regla que la deuda de contado, así nunca puede quedar desincronizado.
        // Se llama después de guardar los cambios del pedido o del pago.
        public static void RecalcularSaldo(AppDbContext db, Cliente cliente)
        {
            cliente.Saldo = Deuda(db, "CuentaCorriente", cliente.Id);
            db.SaveChanges();
        }

        // Registra un pago del pedido. importe: lo que paga ahora; null = todo lo que falta.
        // Se puede pagar en partes; nunca más de lo que falta.
        public static Pago Registrar(AppDbContext db, int pedidoId, string metodoPago, decimal? importe = null)
        {
            var pedido = db.Pedidos
                .Include(p => p.Cliente)
                .FirstOrDefault(p => p.Id == pedidoId)
                ?? throw new InvalidOperationException("No hay ningún pedido asociado. Verificá que el número sea correcto.");

            if (pedido.Estado == "Cancelado")
                throw new InvalidOperationException("El pedido está cancelado. No se puede registrar un pago.");

            decimal falta = pedido.Total - Cobrado(db, pedido.Id);
            if (falta <= 0)
                throw new InvalidOperationException("El pedido ya está pagado. No hay nada que cobrar.");

            decimal monto = importe ?? falta;
            if (monto <= 0)
                throw new InvalidOperationException("Ingresá un importe mayor a cero.");
            // Pagar lo que se ve en pantalla salda el pedido, aunque un total viejo tenga más de 2 decimales
            if (decimal.Round(monto, 2) == decimal.Round(falta, 2))
                monto = falta;
            else
                Importes.ControlarCentavos(monto, "El importe");
            if (monto > falta)
                throw new InvalidOperationException($"El importe es mayor a lo que falta pagar ({falta:C}).");

            using var transaccion = db.Database.BeginTransaction();

            var pago = NuevoPago(pedido, metodoPago, monto);
            db.Pagos.Add(pago);
            db.SaveChanges();

            RecalcularSaldo(db, pedido.Cliente);
            transaccion.Commit();

            return pago;
        }

        public static Pago NuevoPago(Pedido pedido, string metodoPago, decimal importe) => new Pago
        {
            Importe = importe,
            Fecha = DateTime.Now,
            MetodoPago = metodoPago,
            Pedido = pedido
        };

        // Al modificar un pedido que ya se había pagado: si con el total nuevo el cliente pagó de más,
        // se le devuelve la diferencia. Los pagos no se tocan ni se borran (lo cobrado los días anteriores
        // no cambia): se anulan los más recientes hasta cubrir lo que sobra y, si se anuló de más, se vuelve
        // a registrar hoy lo que sí corresponde, con el mismo método. Así lo de hoy muestra la devolución.
        // Devuelve el importe a reintegrarle al cliente (0 si no pagó de más). No guarda: lo hace quien llama.
        public static decimal AjustarAlTotal(AppDbContext db, Pedido pedido)
        {
            var pagos = db.Pagos
                .Where(pg => pg.PedidoId == pedido.Id && !pg.Anulado)
                .OrderByDescending(pg => pg.Fecha).ThenByDescending(pg => pg.Id)
                .ToList();

            decimal sobra = pagos.Sum(pg => pg.Importe) - pedido.Total;
            if (sobra <= 0)
                return 0;

            decimal aDevolver = sobra;
            var ahora = DateTime.Now;
            foreach (var pago in pagos)
            {
                pago.Anulado = true;
                pago.FechaAnulacion = ahora;
                sobra -= pago.Importe;

                if (sobra <= 0)
                {
                    // Se anuló más de lo que sobraba: lo que sí pagó de este pago se registra de nuevo
                    if (sobra < 0)
                        db.Pagos.Add(new Pago
                        {
                            Importe = -sobra, Fecha = ahora, MetodoPago = pago.MetodoPago, PedidoId = pedido.Id
                        });
                    break;
                }
            }
            return aDevolver;
        }

        // Al cancelar un pedido: los pagos no se borran, se marcan anulados (el dinero se devuelve).
        // Devuelve el importe que hay que reintegrarle al cliente. No guarda: lo hace quien cancela.
        public static decimal Anular(AppDbContext db, int pedidoId)
        {
            var pagos = db.Pagos.Where(pg => pg.PedidoId == pedidoId && !pg.Anulado).ToList();
            foreach (var pago in pagos)
            {
                pago.Anulado = true;
                pago.FechaAnulacion = DateTime.Now;
            }
            return pagos.Sum(pg => pg.Importe);
        }
    }
}
