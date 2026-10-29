using System;
using System.Collections.Generic;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Services
{
    // Reglas de negocio para armar y registrar pedidos.
    // Los errores de validación se informan con InvalidOperationException, cuyo mensaje se muestra tal cual al usuario.
    public static class ServicioPedidos
    {
        // Agrega un producto a la lista del pedido que se está armando.
        // Si el producto ya estaba en la lista, suma la cantidad en la misma línea,
        // y controla el stock contra la cantidad total (no línea por línea).
        public static void AgregarProducto(List<DetallePedidoTemp> detalles, Producto producto, int cantidad)
        {
            if (cantidad <= 0)
                throw new InvalidOperationException("Ingresá una cantidad válida.");

            var existente = detalles.FirstOrDefault(d => d.ProductoId == producto.Id);
            int cantidadTotal = cantidad + (existente?.Cantidad ?? 0);

            if (cantidadTotal > producto.Stock)
            {
                string mensaje = $"No hay suficiente stock. Stock disponible: {producto.Stock}";
                if (existente != null)
                    mensaje += $" (ya agregaste {existente.Cantidad} al pedido)";
                throw new InvalidOperationException(mensaje);
            }

            if (existente != null)
            {
                existente.Cantidad = cantidadTotal;
                existente.Subtotal = existente.PrecioUnitario * cantidadTotal;
                return;
            }

            detalles.Add(new DetallePedidoTemp
            {
                ProductoId = producto.Id,
                NombreProducto = producto.NombreCompleto,
                Cantidad = cantidad,
                PrecioUnitario = producto.Precio,
                Subtotal = producto.Precio * cantidad
            });
        }

        // Guarda el pedido, sus productos, el descuento de stock y la deuda del cliente.
        // Todo va en una transacción: o se guarda todo o no se guarda nada.
        // El tipo de cliente (Contado / CuentaCorriente) no se elige: se toma siempre del cliente,
        // así un cliente de cuenta corriente no puede registrarse como contado ni al revés.
        // cobrarCon: si el cliente paga en el momento ("Efectivo", "Transferencia"), el pago se registra junto
        // con el pedido; null si se cobra después en "Registrar pago".
        public static Pedido Registrar(AppDbContext db, int clienteId, int vendedorId,
            string tipoEntrega, List<DetallePedidoTemp> detalles, string cobrarCon = null)
        {
            if (detalles == null || detalles.Count == 0)
                throw new InvalidOperationException("Agregá al menos un producto al pedido.");

            var cliente = db.Clientes.Find(clienteId);
            if (cliente == null || !cliente.Activo)
                throw new InvalidOperationException("El cliente seleccionado ya no existe o fue dado de baja.");

            // Se vuelven a leer stock y precio de la base: pudieron cambiar desde que se armó el pedido
            var productos = new Dictionary<int, Producto>();
            var preciosCambiados = new List<string>();
            foreach (var detalle in detalles)
            {
                var producto = db.Productos.Find(detalle.ProductoId);
                if (producto == null || !producto.Activo)
                    throw new InvalidOperationException($"El producto \"{detalle.NombreProducto}\" ya no está disponible.");

                if (producto.Stock < detalle.Cantidad)
                    throw new InvalidOperationException(
                        $"No hay suficiente stock de \"{producto.NombreCompleto}\". Stock disponible: {producto.Stock}");

                if (producto.Precio != detalle.PrecioUnitario)
                {
                    preciosCambiados.Add($"{producto.NombreCompleto}: {detalle.PrecioUnitario:C} → {producto.Precio:C}");
                    detalle.PrecioUnitario = producto.Precio;
                    detalle.Subtotal = producto.Precio * detalle.Cantidad;
                }
                productos[detalle.ProductoId] = producto;
            }

            // No se cobra un precio distinto sin avisar: la lista ya queda con los precios nuevos para confirmar otra vez
            if (preciosCambiados.Count > 0)
                throw new InvalidOperationException(
                    "Cambió el precio de algunos productos mientras se armaba el pedido:\n\n" +
                    string.Join("\n", preciosCambiados) +
                    "\n\nEl pedido ya se actualizó con los precios nuevos. Revisá el total y confirmá de nuevo.");

            var pedido = new Pedido
            {
                Fecha = DateTime.Now,
                ClienteId = clienteId,
                VendedorId = vendedorId,
                FormaDePago = cliente.FormaDePago,
                TipoEntrega = tipoEntrega,
                Estado = "Registrado",
                Total = detalles.Sum(d => d.Subtotal),
                Detalles = new List<DetallePedido>()
            };

            foreach (var detalle in detalles)
            {
                var producto = productos[detalle.ProductoId];
                producto.Stock -= detalle.Cantidad;

                pedido.Detalles.Add(new DetallePedido
                {
                    ProductoId = detalle.ProductoId,
                    Cantidad = detalle.Cantidad,
                    PrecioUnitario = detalle.PrecioUnitario
                });
            }

            using var transaccion = db.Database.BeginTransaction();

            db.Pedidos.Add(pedido);
            if (!string.IsNullOrEmpty(cobrarCon))
                db.Pagos.Add(ServicioPagos.NuevoPago(pedido, cobrarCon, pedido.Total));
            db.SaveChanges();

            ServicioPagos.RecalcularSaldo(db, cliente);
            transaccion.Commit();

            return pedido;
        }

        // Nombre de cada estado tal como se muestra en pantalla (en la base se guardan sin espacios)
        public static string NombreEstado(string estado) => TextoPantalla.Mostrar(estado);

        // Recorrido de un pedido: Registrado → En preparación → En distribución → Entregado.
        // Los pedidos de "Retiro" no pasan por distribución: los retira el cliente.
        // Devuelve null si el pedido ya no puede avanzar.
        public static string SiguienteEstado(string estado, string tipoEntrega) => estado switch
        {
            "Registrado" => "EnPreparacion",
            "EnPreparacion" => tipoEntrega == "Retiro" ? "Entregado" : "EnDistribucion",
            "EnDistribucion" => "Entregado",
            _ => null
        };

        // Posición del estado en el recorrido, para ordenar las tablas por estado
        // en el orden real (Registrado → ... → Entregado) y no alfabéticamente
        public static int OrdenEstado(string estado) => estado switch
        {
            "Registrado" => 0,
            "EnPreparacion" => 1,
            "EnDistribucion" => 2,
            "Entregado" => 3,
            "Cancelado" => 4,
            _ => 5
        };

        // Estados de un pedido que todavía no se entregó (ni se canceló). Son los únicos que se pueden cancelar.
        public static readonly string[] EstadosSinEntregar = { "Registrado", "EnPreparacion", "EnDistribucion" };

        public static bool SinEntregar(string estado) => EstadosSinEntregar.Contains(estado);

        public static bool SePuedeCancelar(string estado) => SinEntregar(estado);

        // Un pedido de contado se entrega recién cuando está pagado. Los de cuenta corriente se pueden
        // entregar antes: el importe ya quedó cargado como deuda del cliente.
        public static bool FaltaPagoParaEntregar(string formaDePago, bool pagado) =>
            formaDePago == "Contado" && !pagado;

        // Pasa el pedido al siguiente estado del recorrido
        public static string AvanzarEstado(AppDbContext db, int pedidoId)
        {
            var pedido = db.Pedidos.Find(pedidoId)
                ?? throw new InvalidOperationException("El pedido ya no existe.");

            string siguiente = SiguienteEstado(pedido.Estado, pedido.TipoEntrega)
                ?? throw new InvalidOperationException(
                    $"Un pedido en estado \"{NombreEstado(pedido.Estado)}\" no puede avanzar.");

            if (siguiente == "Entregado" && FaltaPagoParaEntregar(pedido.FormaDePago, ServicioPagos.EstaPagado(db, pedido)))
                throw new InvalidOperationException(
                    "El pedido es de un cliente de contado y todavía no está pagado. " +
                    "Registrá el pago en \"Registrar pago\" antes de marcarlo como entregado.");

            pedido.Estado = siguiente;
            db.SaveChanges();
            return siguiente;
        }

        // Lo que hay que devolverle al cliente si se cancela el pedido: lo que pagó (0 si no pagó nada)
        public static decimal ImporteADevolver(AppDbContext db, int pedidoId) => ServicioPagos.Cobrado(db, pedidoId);

        // Cancela un pedido que todavía no se entregó: devuelve el stock y le quita la deuda al cliente.
        // Si ya había pagado algo, sus pagos quedan anulados (registrados, con la fecha en que se devolvió el dinero).
        // Todo va en una transacción. Devuelve el importe que hay que reintegrar.
        public static decimal Cancelar(AppDbContext db, int pedidoId)
        {
            var pedido = db.Pedidos
                .Include(p => p.Cliente)
                .Include(p => p.Detalles)
                .FirstOrDefault(p => p.Id == pedidoId)
                ?? throw new InvalidOperationException("El pedido ya no existe.");

            if (!SePuedeCancelar(pedido.Estado))
                throw new InvalidOperationException(
                    $"Un pedido en estado \"{NombreEstado(pedido.Estado)}\" no se puede cancelar.");

            using var transaccion = db.Database.BeginTransaction();

            decimal aDevolver = ServicioPagos.Anular(db, pedido.Id);

            foreach (var detalle in pedido.Detalles)
            {
                var producto = db.Productos.Find(detalle.ProductoId);
                if (producto != null)
                    producto.Stock += detalle.Cantidad;
            }

            pedido.Estado = "Cancelado";
            db.SaveChanges();

            ServicioPagos.RecalcularSaldo(db, pedido.Cliente);
            transaccion.Commit();

            return aDevolver;
        }
    }

    // Línea del pedido mientras se está armando (todavía no guardada en la base)
    public class DetallePedidoTemp
    {
        public int ProductoId { get; set; }
        public string NombreProducto { get; set; }
        public int Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public decimal Subtotal { get; set; }
    }
}
