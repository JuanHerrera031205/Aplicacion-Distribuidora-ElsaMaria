using System;
using System.Collections.Generic;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Services
{
    // Lee de la base los datos de los documentos que se imprimen. La caja usa CajaDelDia directamente.
    public static class ServicioDocumentos
    {
        public static DatosNegocio Negocio()
        {
            try
            {
                var configuracion = ConfiguracionApp.Cargada;
                return new DatosNegocio
                {
                    Nombre = string.IsNullOrWhiteSpace(configuracion.NombreNegocio)
                        ? ConfiguracionApp.NombreNegocioPorDefecto : configuracion.NombreNegocio,
                    Direccion = configuracion.DireccionNegocio,
                    Telefono = configuracion.TelefonoNegocio
                };
            }
            catch (ConfiguracionInvalidaException)
            {
                return new DatosNegocio { Nombre = ConfiguracionApp.NombreNegocioPorDefecto };
            }
        }

        public static ComprobantePedido Comprobante(AppDbContext db, int pedidoId)
        {
            var pedido = db.Pedidos
                .Include(p => p.Cliente)
                .Include(p => p.Vendedor)
                .Include(p => p.Detalles).ThenInclude(d => d.Producto)
                .Include(p => p.Pagos)
                .AsNoTracking()
                .SingleOrDefault(p => p.Id == pedidoId)
                ?? throw new InvalidOperationException($"No se encontró el pedido N° {pedidoId}.");

            return new ComprobantePedido
            {
                Id = pedido.Id,
                Fecha = pedido.Fecha,
                FechaEntrega = pedido.FechaEntrega,
                Cliente = pedido.Cliente.NombreCompleto,
                Dni = pedido.Cliente.DNI,
                Direccion = pedido.Cliente.Direccion,
                Telefono = pedido.Cliente.Telefono,
                Vendedor = pedido.Vendedor?.NombreCompleto,
                TipoEntrega = TextoPantalla.Mostrar(pedido.TipoEntrega),
                FormaDePago = TextoPantalla.Mostrar(pedido.FormaDePago),
                Estado = TextoPantalla.Mostrar(pedido.Estado),
                Total = pedido.Total,
                Lineas = pedido.Detalles
                    .OrderBy(d => d.Id)
                    .Select(d => new LineaComprobante
                    {
                        Producto = d.Producto.NombreCompleto,
                        Cantidad = d.Cantidad,
                        PrecioUnitario = d.PrecioUnitario
                    })
                    .ToList(),
                Pagos = pedido.Pagos
                    .OrderBy(p => p.Fecha)
                    .Select(p => new PagoComprobante { Fecha = p.Fecha, Metodo = p.MetodoPago, Importe = p.Importe, Anulado = p.Anulado })
                    .ToList()
            };
        }

        // Pedidos que salieron a repartir (En distribución), en el orden en que se registraron
        public static List<ParadaReparto> HojaDeReparto(AppDbContext db)
        {
            var pedidos = db.Pedidos
                .Include(p => p.Cliente)
                .Include(p => p.Detalles).ThenInclude(d => d.Producto)
                .AsNoTracking()
                .Where(p => p.Estado == "EnDistribucion")
                .OrderBy(p => p.Fecha).ThenBy(p => p.Id)
                .ToList();

            var cobrado = ServicioPagos.CobradoPorPedido(db, pedidos.Select(p => p.Id));

            return pedidos.Select(p =>
            {
                bool cuentaCorriente = p.FormaDePago == "CuentaCorriente";
                return new ParadaReparto
                {
                    PedidoId = p.Id,
                    Cliente = p.Cliente.NombreCompleto,
                    Direccion = p.Cliente.Direccion,
                    Telefono = p.Cliente.Telefono,
                    Productos = string.Join(", ", p.Detalles.OrderBy(d => d.Id)
                        .Select(d => $"{d.Cantidad} × {d.Producto.NombreCompleto}")),
                    Total = p.Total,
                    CuentaCorriente = cuentaCorriente,
                    ACobrar = cuentaCorriente ? 0 : Math.Max(0, p.Total - cobrado.GetValueOrDefault(p.Id))
                };
            }).ToList();
        }
    }
}
