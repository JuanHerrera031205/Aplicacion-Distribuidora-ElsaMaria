using System;
using System.Collections.Generic;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Services
{
    // Reportes de ventas: todas las ventas (pedidos) de un período, de clientes registrados y no registrados:
    // a quién, cuánto, cómo pagó (efectivo / transferencia) y qué productos se llevó.
    // Los pedidos cancelados se muestran, pero no suman en los totales (sus pagos quedaron anulados).
    // "Vendido" es todo lo que no se canceló, esté cobrado o no (igual que en Ganancias); lo que falta cobrar va aparte.
    public static class ServicioVentas
    {
        public const string Todos = "Todos";

        // Filtro de clientes
        public const string TodosLosClientes = Todos;
        public const string Registrados = "Registrados";
        public const string NoRegistrados = "NoRegistrados";

        // Filtro de pago (va aparte del estado: un pedido puede estar entregado y sin pagar)
        public const string Pagados = "Pagados";
        public const string SinPagar = "SinPagar";

        // "hasta" incluye ese día completo, pero no el día siguiente.
        // estado: el valor guardado en la base ("Registrado", "Entregado"...) o "Todos".
        public static RegistroVentas Armar(AppDbContext db, DateTime desde, DateTime hasta,
            string clientes = TodosLosClientes, string busqueda = null, string estado = Todos, string pago = Todos)
        {
            var inicio = desde.Date;
            var fin = hasta.Date.AddDays(1);

            var query = db.Pedidos
                .AsNoTracking()
                .Include(p => p.Cliente)
                .Include(p => p.Detalles).ThenInclude(d => d.Producto)
                .Include(p => p.Pagos)
                .Where(p => p.Fecha >= inicio && p.Fecha < fin);

            if (clientes == Registrados)
                query = query.Where(p => !p.Cliente.Anonimo);
            else if (clientes == NoRegistrados)
                query = query.Where(p => p.Cliente.Anonimo);

            if (!string.IsNullOrEmpty(estado) && estado != Todos)
                query = query.Where(p => p.Estado == estado);

            var ventas = query
                .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.Id)
                .AsSplitQuery()
                .ToList()
                .Select(p =>
                {
                    var pagos = p.Pagos.Where(pg => !pg.Anulado).ToList();
                    return new FilaVenta
                    {
                        Id = p.Id,
                        Fecha = p.Fecha,
                        Cliente = p.Cliente.Anonimo ? ServicioClientes.NombreAnonimo : p.Cliente.NombreCompleto,
                        Codigo = p.Cliente.Anonimo ? p.Cliente.Codigo : p.Cliente.DNI,
                        Anonimo = p.Cliente.Anonimo,
                        FormaDePago = p.FormaDePago,
                        Estado = p.Estado,
                        Total = p.Total,
                        Efectivo = pagos.Where(pg => pg.MetodoPago == "Efectivo").Sum(pg => pg.Importe),
                        Transferencia = pagos.Where(pg => pg.MetodoPago == "Transferencia").Sum(pg => pg.Importe),
                        Devuelto = p.Pagos.Any(pg => pg.Anulado),
                        Productos = p.Detalles
                            .Select(d => new ProductoVendido
                            {
                                ProductoId = d.ProductoId,
                                Codigo = d.Producto.Codigo,
                                Producto = d.Producto.NombreCompleto,
                                Unidades = d.Cantidad,
                                PrecioUnitario = d.PrecioUnitario,
                                Importe = d.Cantidad * d.PrecioUnitario
                            })
                            .ToList()
                    };
                })
                .Where(v => pago == Pagados ? v.Pagada : pago == SinPagar ? v.Falta > 0 : true)
                .Where(v => TextoPantalla.CoincidePedido(busqueda, v.Id, v.Cliente, v.Codigo))
                .ToList();

            return new RegistroVentas { Ventas = ventas };
        }
    }

    public class RegistroVentas
    {
        public List<FilaVenta> Ventas { get; set; } = new List<FilaVenta>();

        // Solo las que cuentan (las canceladas se ven en la tabla, pero no suman)
        private IEnumerable<FilaVenta> Validas => Ventas.Where(v => !v.Cancelada);

        public int Cantidad => Validas.Count();
        public int Canceladas => Ventas.Count - Cantidad;
        public decimal Total => Validas.Sum(v => v.Total);
        public decimal Efectivo => Validas.Sum(v => v.Efectivo);
        public decimal Transferencia => Validas.Sum(v => v.Transferencia);
        public decimal SinCobrar => Validas.Sum(v => v.Falta);
        public int Unidades => Validas.Sum(v => v.Unidades);
        public int VentasAnonimas => Validas.Count(v => v.Anonimo);
    }

    public class FilaVenta
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public string Cliente { get; set; }
        // Clientes no registrados: su código (ANON-...). Registrados: su DNI.
        public string Codigo { get; set; }
        public bool Anonimo { get; set; }
        public string FormaDePago { get; set; }     // "Contado" o "CuentaCorriente"
        public string Estado { get; set; }
        public decimal Total { get; set; }
        public decimal Efectivo { get; set; }
        public decimal Transferencia { get; set; }
        // Tuvo algún pago anulado (al cancelar el pedido se le devolvió el dinero)
        public bool Devuelto { get; set; }
        public List<ProductoVendido> Productos { get; set; } = new List<ProductoVendido>();

        public bool Cancelada => Estado == "Cancelado";
        public decimal Cobrado => Efectivo + Transferencia;
        public decimal Falta => Cancelada ? 0 : Math.Max(0, Total - Cobrado);
        public bool Pagada => !Cancelada && Falta == 0;
        public int Unidades => Productos.Sum(p => p.Unidades);
        public int OrdenEstado => ServicioPedidos.OrdenEstado(Estado);

        public string TipoCliente => Anonimo ? "No registrado" : TextoPantalla.Mostrar(FormaDePago);
        // En la tabla: a los no registrados se los distingue por su código
        public string ClienteTexto => Anonimo ? $"{Cliente} ({Codigo})" : Cliente;
        public string EstadoTexto => TextoPantalla.Mostrar(Estado);
        public string PagoTexto =>
            Cancelada ? (Devuelto ? "Devuelto" : "-")
            : Cobrado == 0 ? "Sin pagar"
            : string.Join(" + ", new[] { Efectivo > 0 ? "Efectivo" : null, Transferencia > 0 ? "Transferencia" : null }
                  .Where(m => m != null))
              + (Falta > 0 ? " (parcial)" : "");
        public string ProductosTexto => string.Join(", ", Productos.Select(p => $"{p.Unidades} × {p.Producto}"));

        // Para la columna de la tabla: el primer producto y cuántos más hay (el detalle completo se ve al elegir la venta)
        public string ProductosResumen => Productos.Count switch
        {
            0 => "-",
            1 => $"{Productos[0].Unidades} × {Productos[0].Producto}",
            _ => $"{Productos[0].Unidades} × {Productos[0].Producto} y {Productos.Count - 1} más ▾"
        };
    }

    public class ProductoVendido
    {
        public int ProductoId { get; set; }
        public string Codigo { get; set; }
        public string Producto { get; set; }
        public int Unidades { get; set; }
        public decimal PrecioUnitario { get; set; }
        public decimal Importe { get; set; }
    }
}
