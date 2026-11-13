using System.Collections.Generic;
using Aplicacion_Distribuidora.Models;

namespace Aplicacion_Distribuidora.Services
{
    // Qué precio se cobra. Cada producto tiene su precio de lista (minorista) y, si se carga, un precio mayorista.
    // El precio mayorista se cobra:
    //   - siempre, a los clientes con lista "Mayorista";
    //   - a cualquier cliente que lleve la "cantidad mayorista" del producto o más (por ejemplo, desde 6 unidades).
    // Si el producto no tiene precio mayorista, todos pagan el de lista.
    public static class ServicioPrecios
    {
        public static bool EsMayorista(Cliente cliente) => cliente?.ListaPrecios == ListasPrecios.Mayorista;

        public static bool LlevaPrecioMayorista(decimal? precioMayorista, int? cantidadMayorista, bool clienteMayorista, int cantidad) =>
            precioMayorista is decimal mayorista && mayorista > 0
            && (clienteMayorista || (cantidadMayorista is int desde && desde > 0 && cantidad >= desde));

        public static decimal Precio(decimal precio, decimal? precioMayorista, int? cantidadMayorista, bool clienteMayorista, int cantidad) =>
            LlevaPrecioMayorista(precioMayorista, cantidadMayorista, clienteMayorista, cantidad) ? precioMayorista.Value : precio;

        public static decimal Precio(Producto producto, bool clienteMayorista, int cantidad) =>
            Precio(producto.Precio, producto.PrecioMayorista, producto.CantidadMayorista, clienteMayorista, cantidad);

        // Precio de una línea del pedido que se está armando, según el cliente y la cantidad.
        // Las líneas que ya estaban en un pedido guardado conservan el precio al que se vendieron.
        public static void Aplicar(DetallePedidoTemp linea, bool clienteMayorista)
        {
            if (!linea.PrecioFijo)
                linea.PrecioUnitario = Precio(linea.PrecioLista, linea.PrecioMayorista, linea.CantidadMayorista,
                    clienteMayorista, linea.Cantidad);
            linea.Subtotal = linea.PrecioUnitario * linea.Cantidad;
        }

        // Al elegir (o cambiar) el cliente, se recalculan todas las líneas con su lista de precios
        public static void Recalcular(IEnumerable<DetallePedidoTemp> lineas, bool clienteMayorista)
        {
            foreach (var linea in lineas)
                Aplicar(linea, clienteMayorista);
        }
    }
}
