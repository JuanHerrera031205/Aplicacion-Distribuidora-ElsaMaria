using System;
using System.Collections.Generic;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Services
{
    // Datos de la pantalla de Inicio: un método por bloque. Las reglas (qué es una venta del día, una deuda,
    // un pedido sin pagar) son las mismas de Reportes de ventas y Clientes, así los números coinciden.
    public static class ServicioInicio
    {
        // Filas que muestra cada lista del Inicio (el resto se ve con "Ver todos")
        public const int FilasPorLista = 5;
        public const int DiasDelGrafico = 7;

        public static ResumenInicio Armar(AppDbContext db, DateTime hoy)
        {
            hoy = hoy.Date;
            var deudores = ClientesConDeuda(db);
            var stockBajo = ProductosConStockBajo(db);
            var ventas = VentasUltimosDias(db, hoy);

            var resumen = new ResumenInicio
            {
                VentasHoy = ventas[^1].Importe,
                VentasAyer = ventas[^2].Importe,
                ClientesConDeuda = deudores.Count,
                DeudaTotal = deudores.Sum(d => d.Debe),
                ProductosStockBajo = stockBajo.Count,
                ProductosSinStock = stockBajo.Count(p => p.Stock <= 0),
                PedidosRecientes = PedidosRecientes(db),
                EntregasProximas = EntregasProximas(db, hoy),
                Ventas = ventas,
                StockBajo = stockBajo.Take(FilasPorLista).ToList(),
                MayoresDeudores = deudores.Take(FilasPorLista).ToList()
            };
            ContarPedidos(db, hoy, resumen);

            // Lo que entró hoy en plata (pagos de hoy, aunque sean de pedidos de otros días, menos devoluciones)
            resumen.EfectivoHoy = CobradoDelDia(db, hoy, "Efectivo");
            resumen.TransferenciaHoy = CobradoDelDia(db, hoy, "Transferencia");

            resumen.Tareas = TareasPendientes(db, resumen);
            return resumen;
        }

        // Cantidades de pedidos por estado para las tarjetas
        public static void ContarPedidos(AppDbContext db, DateTime hoy, ResumenInicio resumen)
        {
            var porEstado = db.Pedidos
                .GroupBy(p => p.Estado)
                .Select(g => new { Estado = g.Key, Cantidad = g.Count() })
                .ToDictionary(x => x.Estado, x => x.Cantidad);

            resumen.PedidosPorPreparar = porEstado.GetValueOrDefault("Registrado");
            resumen.PedidosEnPreparacion = porEstado.GetValueOrDefault("EnPreparacion");
            resumen.EntregasPendientes = porEstado.GetValueOrDefault("EnDistribucion");

            var manana = hoy.AddDays(1);
            resumen.PedidosNuevosHoy = db.Pedidos.Count(p => p.Fecha >= hoy && p.Fecha < manana && p.Estado != "Cancelado");
        }

        public static List<PedidoReciente> PedidosRecientes(AppDbContext db) =>
            db.Pedidos
                .Include(p => p.Cliente)
                .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.Id)
                .Take(FilasPorLista)
                .ToList()
                .Select(p => new PedidoReciente
                {
                    Id = p.Id,
                    Cliente = p.Cliente.NombreCompleto,
                    Fecha = p.Fecha,
                    Total = p.Total,
                    Estado = p.Estado
                })
                .ToList();

        // Pedidos sin entregar ni cancelar, por día de entrega (los atrasados primero)
        public static List<EntregaProxima> EntregasProximas(AppDbContext db, DateTime hoy)
        {
            // Como lista: con C# 14 el Contains de un arreglo no se puede traducir a SQL
            var sinEntregar = ServicioPedidos.EstadosSinEntregar.ToList();
            return db.Pedidos
                .Include(p => p.Cliente)
                .Where(p => sinEntregar.Contains(p.Estado))
                .OrderBy(p => p.FechaEntrega).ThenBy(p => p.Fecha).ThenBy(p => p.Id)
                .Take(FilasPorLista)
                .ToList()
                .Select(p => new EntregaProxima
                {
                    PedidoId = p.Id,
                    Cliente = p.Cliente.NombreCompleto,
                    Direccion = p.TipoEntrega == "Retiro" ? "Retira en el local" : p.DireccionDeEnvio,
                    Fecha = p.FechaEntrega,
                    Estado = p.Estado,
                    EsHoy = p.FechaEntrega.Date == hoy,
                    Atrasada = p.FechaEntrega.Date < hoy
                })
                .ToList();
        }

        public static List<TareaPendiente> TareasPendientes(AppDbContext db, ResumenInicio resumen) =>
            new List<TareaPendiente>
            {
                new TareaPendiente { Nombre = "Pedidos por preparar", Cantidad = resumen.PedidosPorPreparar },
                new TareaPendiente { Nombre = "Pedidos en distribución", Cantidad = resumen.EntregasPendientes },
                new TareaPendiente { Nombre = "Pedidos sin pagar", Cantidad = ServicioPagos.PendientesDePago(db).Count() },
                new TareaPendiente { Nombre = "Clientes con deuda", Cantidad = resumen.ClientesConDeuda },
                new TareaPendiente { Nombre = "Productos con stock bajo", Cantidad = resumen.ProductosStockBajo }
            };

        // Lo vendido cada uno de los últimos días (hoy incluido, el último de la lista), con la misma regla que
        // "Vendido" en Reportes de ventas: los pedidos registrados ese día que no se cancelaron, cobrados o no
        public static List<VentaDia> VentasUltimosDias(AppDbContext db, DateTime hoy)
        {
            var desde = hoy.AddDays(1 - DiasDelGrafico);
            var hasta = hoy.AddDays(1);
            var porDia = db.Pedidos
                .Where(p => p.Fecha >= desde && p.Fecha < hasta && p.Estado != "Cancelado")
                .Select(p => new { p.Fecha, p.Total })
                .ToList()
                .GroupBy(p => p.Fecha.Date)
                .ToDictionary(g => g.Key, g => g.Sum(p => p.Total));

            return Enumerable.Range(0, DiasDelGrafico)
                .Select(i => desde.AddDays(i))
                .Select(dia => new VentaDia
                {
                    Dia = dia,
                    Importe = porDia.GetValueOrDefault(dia),
                    EsHoy = dia == hoy
                })
                .ToList();
        }

        // Lo que entró un día: los pagos cobrados ese día menos los devueltos ese día (un pago anulado
        // cuenta el día en que se cobró y se descuenta el día en que se devolvió). metodo: null = todos.
        public static decimal CobradoDelDia(AppDbContext db, DateTime dia, string metodo = null)
        {
            var desde = dia.Date;
            var hasta = desde.AddDays(1);
            var pagos = db.Pagos.Where(pg => metodo == null || pg.MetodoPago == metodo);
            decimal cobrado = pagos.Where(pg => pg.Fecha >= desde && pg.Fecha < hasta).Sum(pg => (decimal?)pg.Importe) ?? 0;
            decimal devuelto = pagos.Where(pg => pg.FechaAnulacion >= desde && pg.FechaAnulacion < hasta).Sum(pg => (decimal?)pg.Importe) ?? 0;
            return cobrado - devuelto;
        }

        // Todos los productos activos en el mínimo o por debajo, los de menos stock primero
        public static List<ProductoStockBajo> ProductosConStockBajo(AppDbContext db) =>
            db.Productos
                .Where(p => p.Activo && (p.Stock <= 0 || p.Stock <= p.StockMinimo))
                .OrderBy(p => p.Stock).ThenBy(p => p.Nombre)
                .ToList()
                .Select(p => new ProductoStockBajo { Nombre = p.NombreCompleto, Stock = p.Stock, StockMinimo = p.StockMinimo })
                .ToList();

        // Clientes activos que deben algo (de contado o de cuenta corriente, como la columna "Debe" de Clientes),
        // los que más deben primero
        public static List<ClienteDeudor> ClientesConDeuda(AppDbContext db)
        {
            var deudas = ServicioPagos.DeudaPorCliente(db);
            var ids = deudas.Where(d => d.Value > 0).Select(d => d.Key).ToList();

            return db.Clientes
                .Where(c => c.Activo && ids.Contains(c.Id))
                .ToList()
                .Select(c => new ClienteDeudor { Id = c.Id, Nombre = c.NombreCompleto, Debe = deudas[c.Id] })
                .OrderByDescending(c => c.Debe).ThenBy(c => c.Nombre)
                .ToList();
        }
    }
}
