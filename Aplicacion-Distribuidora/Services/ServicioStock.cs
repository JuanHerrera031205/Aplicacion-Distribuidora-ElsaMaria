using System;
using System.Collections.Generic;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Services
{
    // Formas de ajustar el stock a mano (desde Stock → "Ajustar")
    public enum TipoAjuste
    {
        Salida,     // descontar unidades: rotura, vencimiento, pérdida...
        Entrada,    // sumar unidades: devolución de un cliente, mercadería que apareció...
        Conteo      // se contó el depósito: el stock pasa a ser lo contado
    }

    // Movimientos e historial de stock. Toda suba o baja de stock pasa por Mover, así nunca cambia
    // el stock sin que quede registrado qué pasó, cuánto y quién lo hizo.
    // Los errores de validación se informan con InvalidOperationException, cuyo mensaje se muestra tal cual al usuario.
    public static class ServicioStock
    {
        public const string MotivoOtro = "Otro";
        public const string MotivoConteo = "Conteo de inventario";

        public static readonly string[] MotivosSalida =
            { "Rotura", "Vencimiento", "Pérdida o robo", "Consumo interno", "Error de carga", MotivoOtro };

        public static readonly string[] MotivosEntrada =
            { "Devolución de cliente", "Mercadería encontrada", "Error de carga", MotivoOtro };

        public static string[] Motivos(TipoAjuste tipo) => tipo switch
        {
            TipoAjuste.Salida => MotivosSalida,
            TipoAjuste.Entrada => MotivosEntrada,
            _ => new[] { MotivoConteo }
        };

        public const int LargoObservacion = 200;

        // Cambia el stock del producto y anota el movimiento. No guarda: lo hace quien llama, junto con el
        // resto de la operación (así el movimiento y el cambio de stock se guardan juntos o no se guarda ninguno).
        // cantidad: positiva si entra mercadería, negativa si sale.
        public static MovimientoStock Mover(AppDbContext db, Producto producto, int cantidad, string tipo,
            int? vendedorId, Pedido pedido = null, string motivo = null, string observacion = null)
        {
            var movimiento = new MovimientoStock
            {
                Fecha = DateTime.Now,
                Producto = producto,
                Tipo = tipo,
                Cantidad = cantidad,
                StockAnterior = producto.Stock,
                StockResultante = producto.Stock + cantidad,
                Motivo = motivo,
                Observacion = string.IsNullOrWhiteSpace(observacion) ? null : TextoPantalla.Normalizar(observacion),
                Pedido = pedido,
                VendedorId = vendedorId
            };

            producto.Stock += cantidad;
            db.MovimientosStock.Add(movimiento);
            return movimiento;
        }

        // Cuánto cambia el stock con el ajuste (positivo suma, negativo resta). Lo usa la pantalla para mostrar
        // "Stock: 50 → 47" antes de confirmar, y Ajustar para guardarlo: la regla es una sola.
        public static int Diferencia(TipoAjuste tipo, int cantidad, int stockActual) => tipo switch
        {
            TipoAjuste.Salida => -cantidad,
            TipoAjuste.Entrada => cantidad,
            _ => cantidad - stockActual     // conteo: cantidad es lo que se contó
        };

        // Ajuste manual de stock. Se controla contra el stock que hay en la base en este momento
        // (pudo cambiar desde que se abrió la ventana). Devuelve el movimiento guardado.
        public static MovimientoStock Ajustar(AppDbContext db, int productoId, TipoAjuste tipo, int cantidad,
            string motivo, string observacion, int? vendedorId)
        {
            var producto = db.Productos.Find(productoId)
                ?? throw new InvalidOperationException("El producto ya no existe.");

            if (tipo == TipoAjuste.Conteo)
            {
                if (cantidad < 0)
                    throw new InvalidOperationException("La cantidad contada no puede ser negativa.");
                motivo = MotivoConteo;
            }
            else if (cantidad <= 0)
                throw new InvalidOperationException("Ingresá una cantidad mayor a cero.");

            if (string.IsNullOrWhiteSpace(motivo) || !Motivos(tipo).Contains(motivo))
                throw new InvalidOperationException("Elegí el motivo del ajuste.");

            observacion = TextoPantalla.Normalizar(observacion);
            if (motivo == MotivoOtro && observacion == "")
                throw new InvalidOperationException("Con el motivo \"Otro\", escribí en la observación qué pasó.");
            if (observacion.Length > LargoObservacion)
                throw new InvalidOperationException($"La observación puede tener hasta {LargoObservacion} caracteres.");

            int diferencia = Diferencia(tipo, cantidad, producto.Stock);

            if (diferencia == 0)
                throw new InvalidOperationException(tipo == TipoAjuste.Conteo
                    ? $"El stock ya es {producto.Stock}: no hay nada que ajustar."
                    : "Ingresá una cantidad mayor a cero.");

            if (producto.Stock + diferencia < 0)
                throw new InvalidOperationException(
                    $"No se pueden descontar {-diferencia} unidades: el stock de \"{producto.NombreCompleto}\" es {producto.Stock}.");

            var movimiento = Mover(db, producto, diferencia, TiposMovimiento.Ajuste, vendedorId,
                motivo: motivo, observacion: observacion);
            db.SaveChanges();
            return movimiento;
        }

        // Movimientos para la pantalla "Movimientos de stock", del más nuevo al más viejo.
        // desde / hasta: días (incluidos); null = sin límite. tipo: null = todos. productoId: null = todos.
        public static List<FilaMovimiento> Historial(AppDbContext db, DateTime? desde, DateTime? hasta,
            string tipo = null, int? productoId = null)
        {
            var consulta = db.MovimientosStock.AsQueryable();

            if (desde.HasValue)
                consulta = consulta.Where(m => m.Fecha >= desde.Value.Date);
            if (hasta.HasValue)
            {
                var fin = hasta.Value.Date.AddDays(1);
                consulta = consulta.Where(m => m.Fecha < fin);
            }
            if (!string.IsNullOrEmpty(tipo))
                consulta = consulta.Where(m => m.Tipo == tipo);
            if (productoId.HasValue)
                consulta = consulta.Where(m => m.ProductoId == productoId.Value);

            return consulta
                .OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Id)
                .Select(m => new FilaMovimiento
                {
                    Id = m.Id,
                    Fecha = m.Fecha,
                    ProductoId = m.ProductoId,
                    Codigo = m.Producto.Codigo,
                    Producto = m.Producto.Nombre + " - " + m.Producto.Marca,
                    Tipo = m.Tipo,
                    Cantidad = m.Cantidad,
                    StockAnterior = m.StockAnterior,
                    StockResultante = m.StockResultante,
                    Motivo = m.Motivo,
                    Observacion = m.Observacion,
                    PedidoId = m.PedidoId,
                    CompraId = m.CompraId,
                    Comprobante = m.Compra != null ? m.Compra.Comprobante : null,
                    Usuario = m.Vendedor != null ? m.Vendedor.Usuario : null
                })
                .ToList();
        }
    }

    // Una fila de la pantalla "Movimientos de stock"
    public class FilaMovimiento
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public int ProductoId { get; set; }
        public string Codigo { get; set; }
        public string Producto { get; set; }
        public string Tipo { get; set; }
        public int Cantidad { get; set; }
        public int StockAnterior { get; set; }
        public int StockResultante { get; set; }
        public string Motivo { get; set; }
        public string Observacion { get; set; }
        public int? PedidoId { get; set; }
        // Ingresos: la compra con que entró la mercadería (su número es el del Historial de compras)
        public int? CompraId { get; set; }
        public string Comprobante { get; set; }
        public string Usuario { get; set; }

        public bool EsEntrada => Cantidad > 0;
        public string TipoTexto => TextoPantalla.Mostrar(Tipo);
        public string CantidadTexto => Cantidad > 0 ? $"+{Cantidad}" : Cantidad.ToString();
        public string StockTexto => $"{StockAnterior} → {StockResultante}";
        public string UsuarioTexto => Usuario ?? "-";

        // Lo que explica el movimiento: el pedido o la compra que lo causó, o el motivo del ajuste con su observación
        public string Detalle
        {
            get
            {
                var partes = new List<string>();
                if (PedidoId.HasValue) partes.Add($"Pedido N° {PedidoId}");
                if (CompraId.HasValue) partes.Add($"Compra N° {CompraId}");
                if (!string.IsNullOrEmpty(Comprobante)) partes.Add($"Comprobante {Comprobante}");
                if (!string.IsNullOrEmpty(Motivo)) partes.Add(Motivo);
                if (!string.IsNullOrEmpty(Observacion)) partes.Add(Observacion);
                return string.Join(" · ", partes);
            }
        }
    }
}
