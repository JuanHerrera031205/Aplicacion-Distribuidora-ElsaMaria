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
        // disponible: unidades que se pueden usar. Al registrar es el stock; al modificar un pedido es el stock
        // más lo que ese mismo pedido ya tenía reservado (null = el stock del producto).
        // clienteMayorista: el precio sale de la lista del cliente y de la cantidad (ver ServicioPrecios).
        public static void AgregarProducto(List<DetallePedidoTemp> detalles, Producto producto, int cantidad,
            int? disponible = null, bool clienteMayorista = false)
        {
            if (cantidad <= 0)
                throw new InvalidOperationException("Ingresá una cantidad válida.");

            int stock = disponible ?? producto.Stock;
            var existente = detalles.FirstOrDefault(d => d.ProductoId == producto.Id);
            int cantidadTotal = cantidad + (existente?.Cantidad ?? 0);

            if (cantidadTotal > stock)
            {
                string mensaje = $"No hay suficiente stock. Stock disponible: {stock}";
                if (existente != null)
                    mensaje += $" (ya agregaste {existente.Cantidad} al pedido)";
                throw new InvalidOperationException(mensaje);
            }

            if (existente != null)
            {
                // Al llevar más unidades puede pasar a precio mayorista
                existente.Cantidad = cantidadTotal;
                ServicioPrecios.Aplicar(existente, clienteMayorista);
                return;
            }

            var linea = new DetallePedidoTemp
            {
                ProductoId = producto.Id,
                NombreProducto = producto.NombreCompleto,
                Cantidad = cantidad,
                PrecioLista = producto.Precio,
                PrecioMayorista = producto.PrecioMayorista,
                CantidadMayorista = producto.CantidadMayorista
            };
            ServicioPrecios.Aplicar(linea, clienteMayorista);
            detalles.Add(linea);
        }

        // Guarda el pedido, sus productos, el descuento de stock y la deuda del cliente.
        // Todo va en una transacción: o se guarda todo o no se guarda nada.
        // El tipo de cliente (Contado / CuentaCorriente) no se elige: se toma siempre del cliente,
        // así un cliente de cuenta corriente no puede registrarse como contado ni al revés.
        // cobrarCon: si el cliente paga en el momento ("Efectivo", "Transferencia"), el pago se registra junto
        // con el pedido; null si se cobra después en "Registrar pago".
        // fechaEntrega: día en que se entrega o lo retira (null = hoy). No puede ser anterior a hoy.
        // direccionEntrega: opcional y solo para envíos (vacía: se lleva a la dirección del cliente)
        public static Pedido Registrar(AppDbContext db, int clienteId, int vendedorId,
            string tipoEntrega, List<DetallePedidoTemp> detalles, string cobrarCon = null, DateTime? fechaEntrega = null,
            string direccionEntrega = null)
        {
            if (detalles == null || detalles.Count == 0)
                throw new InvalidOperationException("Agregá al menos un producto al pedido.");
            string direccion = DireccionDeEntrega(tipoEntrega, direccionEntrega);

            var entrega = (fechaEntrega ?? DateTime.Today).Date;
            ControlarFechaEntrega(entrega);

            var cliente = db.Clientes.Find(clienteId);
            if (cliente == null || !cliente.Activo)
                throw new InvalidOperationException("El cliente seleccionado ya no existe o fue dado de baja.");
            bool mayorista = ServicioPrecios.EsMayorista(cliente);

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

                // Precio que corresponde hoy, con la lista del cliente y la cantidad
                decimal precio = ServicioPrecios.Precio(producto, mayorista, detalle.Cantidad);
                if (precio != detalle.PrecioUnitario)
                {
                    preciosCambiados.Add($"{producto.NombreCompleto}: {detalle.PrecioUnitario:C} → {precio:C}");
                    detalle.PrecioLista = producto.Precio;
                    detalle.PrecioMayorista = producto.PrecioMayorista;
                    detalle.CantidadMayorista = producto.CantidadMayorista;
                    detalle.PrecioUnitario = precio;
                    detalle.Subtotal = precio * detalle.Cantidad;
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
                FechaEntrega = entrega,
                ClienteId = clienteId,
                VendedorId = vendedorId,
                FormaDePago = cliente.FormaDePago,
                TipoEntrega = tipoEntrega,
                DireccionEntrega = direccion,
                Estado = "Registrado",
                // Siempre cantidad × precio de cada línea (no el subtotal que trae la pantalla)
                Total = detalles.Sum(d => d.Cantidad * d.PrecioUnitario),
                Detalles = new List<DetallePedido>()
            };

            foreach (var detalle in detalles)
            {
                var producto = productos[detalle.ProductoId];
                ServicioStock.Mover(db, producto, -detalle.Cantidad, TiposMovimiento.Venta, vendedorId, pedido);

                pedido.Detalles.Add(new DetallePedido
                {
                    ProductoId = detalle.ProductoId,
                    Cantidad = detalle.Cantidad,
                    PrecioUnitario = detalle.PrecioUnitario,
                    CostoUnitario = producto.Costo
                });
            }

            // Si ya hay una transacción abierta (venta anónima: se acaba de crear el cliente), se usa esa
            using var transaccion = db.Database.CurrentTransaction == null ? db.Database.BeginTransaction() : null;

            db.Pedidos.Add(pedido);
            if (!string.IsNullOrEmpty(cobrarCon))
                db.Pagos.Add(ServicioPagos.NuevoPago(pedido, cobrarCon, pedido.Total));
            db.SaveChanges();

            ServicioPagos.RecalcularSaldo(db, cliente);
            transaccion?.Commit();

            return pedido;
        }

        // Venta a alguien que no está registrado: se le crea un cliente anónimo con su código y se registra
        // el pedido a su nombre. Paga en el momento (efectivo o transferencia): no se le puede fiar.
        // Si algo falla (stock, precios), no queda guardado ni el cliente ni el pedido.
        public static Pedido RegistrarAnonimo(AppDbContext db, int vendedorId, string tipoEntrega,
            List<DetallePedidoTemp> detalles, string cobrarCon, DateTime? fechaEntrega = null, string direccionEntrega = null)
        {
            if (cobrarCon != "Efectivo" && cobrarCon != "Transferencia")
                throw new InvalidOperationException(
                    "Un cliente no registrado paga en el momento: elegí si paga en efectivo o por transferencia.");
            if (detalles == null || detalles.Count == 0)
                throw new InvalidOperationException("Agregá al menos un producto al pedido.");

            using var transaccion = db.Database.BeginTransaction();
            var cliente = ServicioClientes.CrearAnonimo(db);
            var pedido = Registrar(db, cliente.Id, vendedorId, tipoEntrega, detalles, cobrarCon, fechaEntrega, direccionEntrega);
            transaccion.Commit();
            return pedido;
        }

        // La dirección de entrega que se guarda: solo en los envíos, y vacía (null) si no se escribió nada
        public static string DireccionDeEntrega(string tipoEntrega, string direccionEntrega)
        {
            string direccion = TextoPantalla.Normalizar(direccionEntrega);
            if (tipoEntrega != "Envio" || direccion == "")
                return null;
            if (direccion.Length > 200)
                throw new InvalidOperationException("La dirección de entrega puede tener hasta 200 caracteres.");
            return direccion;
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
        // vendedorId: cuenta que lo cancela (queda en el historial de stock)
        public static decimal Cancelar(AppDbContext db, int pedidoId, int? vendedorId = null)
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
                    ServicioStock.Mover(db, producto, detalle.Cantidad, TiposMovimiento.Cancelacion, vendedorId, pedido);
            }

            pedido.Estado = "Cancelado";
            db.SaveChanges();

            ServicioPagos.RecalcularSaldo(db, pedido.Cliente);
            transaccion.Commit();

            return aDevolver;
        }

        // Un pedido se puede modificar mientras no salió del depósito: Registrado o En preparación.
        // En distribución ya está en camino; entregado o cancelado ya terminó.
        public static readonly string[] EstadosModificables = { "Registrado", "EnPreparacion" };

        public static bool SePuedeModificar(string estado) => EstadosModificables.Contains(estado);

        // Líneas del pedido guardado, para empezar a modificarlo (con los precios a los que se vendió)
        public static List<DetallePedidoTemp> LineasDelPedido(Pedido pedido) =>
            pedido.Detalles
                .Select(d => new DetallePedidoTemp
                {
                    ProductoId = d.ProductoId,
                    NombreProducto = d.Producto?.NombreCompleto ?? $"Producto {d.ProductoId}",
                    Cantidad = d.Cantidad,
                    PrecioUnitario = d.PrecioUnitario,
                    Subtotal = d.Subtotal,
                    PrecioFijo = true
                })
                .ToList();

        // Cambia la cantidad de una línea del pedido que se está armando o modificando.
        // disponible: lo mismo que en AgregarProducto.
        public static void CambiarCantidad(List<DetallePedidoTemp> detalles, int productoId, int cantidad, int disponible,
            bool clienteMayorista = false)
        {
            var linea = detalles.FirstOrDefault(d => d.ProductoId == productoId)
                ?? throw new InvalidOperationException("El producto ya no está en el pedido.");

            if (cantidad <= 0)
                throw new InvalidOperationException("Ingresá una cantidad válida. Para sacar el producto del pedido, usá \"Quitar\".");
            if (cantidad > linea.Cantidad && cantidad > disponible)
                throw new InvalidOperationException($"No hay suficiente stock. Stock disponible: {disponible}");

            linea.Cantidad = cantidad;
            ServicioPrecios.Aplicar(linea, clienteMayorista);
        }

        public static void ControlarFechaEntrega(DateTime fechaEntrega)
        {
            if (fechaEntrega.Date < DateTime.Today)
                throw new InvalidOperationException("La fecha de entrega no puede ser anterior a hoy.");
        }

        // Guarda los cambios de un pedido que todavía no salió: productos, cantidades, tipo y fecha de entrega.
        // - Los productos que ya tenía conservan el precio al que se vendieron; los que se agregan, el precio de hoy.
        // - El stock se ajusta solo con la diferencia (y queda en el historial como "Modificación de pedido").
        // - Si con el total nuevo el cliente pagó de más, se le devuelve la diferencia (ver ServicioPagos.AjustarAlTotal).
        // El cliente no se cambia: para eso se cancela el pedido y se registra otro.
        // Todo va en una transacción: o se guarda todo o no se guarda nada.
        // fechaEntrega: null = no se cambia.
        public static ResultadoModificacion Modificar(AppDbContext db, int pedidoId, string tipoEntrega,
            List<DetallePedidoTemp> detalles, int? vendedorId = null, DateTime? fechaEntrega = null)
        {
            if (detalles == null || detalles.Count == 0)
                throw new InvalidOperationException(
                    "El pedido tiene que tener al menos un producto. Si el cliente ya no quiere nada, " +
                    "cancelá el pedido desde \"Estado e historial de pedidos\".");

            if (tipoEntrega != "Envio" && tipoEntrega != "Retiro")
                throw new InvalidOperationException("Seleccioná el tipo de entrega.");

            if (detalles.Any(d => d.Cantidad <= 0))
                throw new InvalidOperationException("Hay productos con una cantidad que no es válida.");

            if (detalles.GroupBy(d => d.ProductoId).Any(g => g.Count() > 1))
                throw new InvalidOperationException("Un mismo producto figura dos veces en el pedido.");

            // Se lee el pedido otra vez: pudo avanzar o cancelarse desde que se abrió para modificar
            var pedido = db.Pedidos
                .Include(p => p.Cliente)
                .Include(p => p.Detalles)
                .FirstOrDefault(p => p.Id == pedidoId)
                ?? throw new InvalidOperationException("El pedido ya no existe.");

            if (!SePuedeModificar(pedido.Estado))
                throw new InvalidOperationException(
                    $"Un pedido en estado \"{NombreEstado(pedido.Estado)}\" ya no se puede modificar.");

            var entrega = (fechaEntrega ?? pedido.FechaEntrega).Date;
            if (entrega != pedido.FechaEntrega.Date)
                ControlarFechaEntrega(entrega);
            bool mayorista = ServicioPrecios.EsMayorista(pedido.Cliente);

            var originales = pedido.Detalles
                .GroupBy(d => d.ProductoId)
                .ToDictionary(g => g.Key, g => g.Sum(d => d.Cantidad));

            // Precio de cada línea: el original si ya estaba en el pedido; el de hoy si es nueva
            var productos = new Dictionary<int, Producto>();
            var preciosCambiados = new List<string>();
            foreach (var detalle in detalles)
            {
                var original = pedido.Detalles.FirstOrDefault(d => d.ProductoId == detalle.ProductoId);
                var producto = db.Productos.Find(detalle.ProductoId)
                    ?? throw new InvalidOperationException($"El producto \"{detalle.NombreProducto}\" ya no existe.");
                productos[producto.Id] = producto;

                if (original != null)
                {
                    detalle.PrecioUnitario = original.PrecioUnitario;
                }
                else
                {
                    if (!producto.Activo)
                        throw new InvalidOperationException($"El producto \"{producto.NombreCompleto}\" fue dado de baja.");

                    decimal precio = ServicioPrecios.Precio(producto, mayorista, detalle.Cantidad);
                    if (precio != detalle.PrecioUnitario)
                    {
                        preciosCambiados.Add($"{producto.NombreCompleto}: {detalle.PrecioUnitario:C} → {precio:C}");
                        detalle.PrecioLista = producto.Precio;
                        detalle.PrecioMayorista = producto.PrecioMayorista;
                        detalle.CantidadMayorista = producto.CantidadMayorista;
                        detalle.PrecioUnitario = precio;
                    }
                }
                detalle.Subtotal = detalle.PrecioUnitario * detalle.Cantidad;
            }

            if (preciosCambiados.Count > 0)
                throw new InvalidOperationException(
                    "Cambió el precio de algunos productos mientras se modificaba el pedido:\n\n" +
                    string.Join("\n", preciosCambiados) +
                    "\n\nEl pedido ya se actualizó con los precios nuevos. Revisá el total y confirmá de nuevo.");

            // Cuánto cambia cada producto: positivo = se lleva más (sale del stock), negativo = se lleva menos (vuelve)
            var nuevas = detalles.ToDictionary(d => d.ProductoId, d => d.Cantidad);
            var diferencias = originales.Keys.Union(nuevas.Keys)
                .Select(id => (ProductoId: id, Diferencia: nuevas.GetValueOrDefault(id) - originales.GetValueOrDefault(id)))
                .Where(x => x.Diferencia != 0)
                .ToList();

            if (diferencias.Count == 0 && pedido.TipoEntrega == tipoEntrega && pedido.FechaEntrega.Date == entrega)
                throw new InvalidOperationException("No hiciste ningún cambio en el pedido.");

            foreach (var (productoId, diferencia) in diferencias.Where(x => x.Diferencia > 0))
            {
                var producto = productos[productoId];
                if (!producto.Activo)
                    throw new InvalidOperationException(
                        $"El producto \"{producto.NombreCompleto}\" fue dado de baja: no se pueden agregar más unidades.");
                if (producto.Stock < diferencia)
                    throw new InvalidOperationException(
                        $"No hay suficiente stock de \"{producto.NombreCompleto}\". " +
                        $"Stock disponible: {producto.Stock + originales.GetValueOrDefault(productoId)} " +
                        $"(contando las {originales.GetValueOrDefault(productoId)} que ya tenía el pedido).");
            }

            decimal totalAnterior = pedido.Total;

            using var transaccion = db.Database.BeginTransaction();

            foreach (var (productoId, diferencia) in diferencias)
            {
                // Un producto que se quitó del pedido puede no estar en la lista nueva: se busca en la base
                var producto = productos.GetValueOrDefault(productoId) ?? db.Productos.Find(productoId);
                if (producto != null)
                    ServicioStock.Mover(db, producto, -diferencia, TiposMovimiento.ModificacionPedido, vendedorId, pedido);
            }

            // Líneas: se actualizan las que siguen, se borran las que se quitaron y se agregan las nuevas
            // (si un pedido viejo tuviera el mismo producto en dos líneas, queda una sola con la cantidad nueva)
            var actualizados = new HashSet<int>();
            foreach (var linea in pedido.Detalles.ToList())
            {
                if (nuevas.TryGetValue(linea.ProductoId, out int cantidad) && actualizados.Add(linea.ProductoId))
                    linea.Cantidad = cantidad;
                else
                {
                    pedido.Detalles.Remove(linea);
                    db.DetallesPedido.Remove(linea);
                }
            }
            foreach (var detalle in detalles.Where(d => !originales.ContainsKey(d.ProductoId)))
                pedido.Detalles.Add(new DetallePedido
                {
                    ProductoId = detalle.ProductoId,
                    Cantidad = detalle.Cantidad,
                    PrecioUnitario = detalle.PrecioUnitario,
                    CostoUnitario = productos[detalle.ProductoId].Costo
                });

            pedido.TipoEntrega = tipoEntrega;
            if (tipoEntrega != "Envio")
                pedido.DireccionEntrega = null;
            pedido.FechaEntrega = entrega;
            pedido.Total = detalles.Sum(d => d.Cantidad * d.PrecioUnitario);
            db.SaveChanges();

            decimal aDevolver = ServicioPagos.AjustarAlTotal(db, pedido);
            db.SaveChanges();

            ServicioPagos.RecalcularSaldo(db, pedido.Cliente);
            transaccion.Commit();

            return new ResultadoModificacion
            {
                TotalAnterior = totalAnterior,
                TotalNuevo = pedido.Total,
                ADevolver = aDevolver,
                FaltaCobrar = pedido.Total - ServicioPagos.Cobrado(db, pedido.Id)
            };
        }
    }

    // Lo que cambió al modificar un pedido, para avisarle al usuario
    public class ResultadoModificacion
    {
        public decimal TotalAnterior { get; set; }
        public decimal TotalNuevo { get; set; }
        // Lo que el cliente pagó de más con el total nuevo y hay que devolverle (0 si no pagó de más)
        public decimal ADevolver { get; set; }
        // Lo que falta cobrar del pedido con el total nuevo
        public decimal FaltaCobrar { get; set; }
    }

    // Línea del pedido mientras se está armando (todavía no guardada en la base)
    public class DetallePedidoTemp
    {
        public int ProductoId { get; set; }
        public string NombreProducto { get; set; }
        public int Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public decimal Subtotal { get; set; }

        // Precios del producto, para recalcular la línea si cambia la cantidad o el cliente (ver ServicioPrecios)
        public decimal PrecioLista { get; set; }
        public decimal? PrecioMayorista { get; set; }
        public int? CantidadMayorista { get; set; }

        // Línea de un pedido ya guardado: conserva el precio al que se vendió aunque cambie la cantidad
        public bool PrecioFijo { get; set; }

        // Se cobra a precio mayorista (para mostrarlo en la tabla)
        public bool EsPrecioMayorista => !PrecioFijo && PrecioMayorista.HasValue && PrecioUnitario == PrecioMayorista && PrecioUnitario != PrecioLista;
    }
}
