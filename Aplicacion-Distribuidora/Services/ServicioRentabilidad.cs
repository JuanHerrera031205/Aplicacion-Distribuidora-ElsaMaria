using System;
using System.Collections.Generic;
using System.Linq;
using Aplicacion_Distribuidora.Data;

namespace Aplicacion_Distribuidora.Services
{
    // Ganancia de lo vendido en un período: precio de venta menos el costo que tenía cada producto cuando se vendió.
    // Cuentan los pedidos registrados en el período que no se cancelaron (aunque todavía no estén cobrados:
    // lo que falta cobrar se ve en Reportes). Los gastos de la Caja (luz, internet, alquiler...) no se cuentan.
    // Lo pagado a proveedores se muestra aparte, sin restarlo: esa mercadería ya se resta como costo al venderse.
    public static class ServicioRentabilidad
    {
        public static Rentabilidad Calcular(AppDbContext db, DateTime desde, DateTime hasta, string categoria = null)
        {
            var inicio = desde.Date;
            var fin = hasta.Date.AddDays(1);

            var lineas = db.DetallesPedido
                .Where(d => d.Pedido.Fecha >= inicio && d.Pedido.Fecha < fin && d.Pedido.Estado != "Cancelado")
                .Where(d => categoria == null || d.Producto.Categoria == categoria)
                .Select(d => new
                {
                    d.ProductoId,
                    d.Producto.Codigo,
                    Producto = d.Producto.Nombre + " - " + d.Producto.Marca,
                    d.Producto.Categoria,
                    d.Cantidad,
                    d.PrecioUnitario,
                    d.CostoUnitario
                })
                .ToList();

            var productos = lineas
                .GroupBy(l => l.ProductoId)
                .Select(g => new FilaRentabilidad
                {
                    ProductoId = g.Key,
                    Codigo = g.First().Codigo,
                    Producto = g.First().Producto,
                    Categoria = g.First().Categoria,
                    Unidades = g.Sum(l => l.Cantidad),
                    Ventas = g.Sum(l => l.Cantidad * l.PrecioUnitario),
                    Costo = g.Sum(l => l.Cantidad * l.CostoUnitario),
                    UnidadesSinCosto = g.Where(l => l.CostoUnitario <= 0).Sum(l => l.Cantidad)
                })
                .OrderByDescending(f => f.Ganancia)
                .ThenBy(f => f.Producto)
                .ToList();

            return new Rentabilidad
            {
                Desde = inicio,
                Hasta = hasta.Date,
                Productos = productos,
                // Los pagos son del negocio entero: con una categoría elegida no se muestran
                PagadoProveedores = categoria == null ? ServicioCaja.PagosAProveedores(db, inicio, hasta) : 0
            };
        }
    }

    public class Rentabilidad
    {
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        public List<FilaRentabilidad> Productos { get; set; } = new List<FilaRentabilidad>();
        // Lo que se les pagó a los proveedores en el período (informativo: no se resta de la ganancia)
        public decimal PagadoProveedores { get; set; }

        public decimal Ventas => Productos.Sum(p => p.Ventas);
        public decimal Costo => Productos.Sum(p => p.Costo);
        public decimal Ganancia => Ventas - Costo;
        public decimal? Margen => Ventas == 0 ? null : Ganancia / Ventas * 100;

        // Productos vendidos sin costo cargado: su ganancia aparece más alta de lo que es
        public int ProductosSinCosto => Productos.Count(p => p.UnidadesSinCosto > 0);
    }

    public class FilaRentabilidad
    {
        public int ProductoId { get; set; }
        public string Codigo { get; set; }
        public string Producto { get; set; }
        public string Categoria { get; set; }
        public int Unidades { get; set; }
        public decimal Ventas { get; set; }
        public decimal Costo { get; set; }
        public int UnidadesSinCosto { get; set; }

        public decimal Ganancia => Ventas - Costo;
        public decimal? Margen => Ventas == 0 ? null : Ganancia / Ventas * 100;
        public bool SinCosto => UnidadesSinCosto > 0;
        public string MargenTexto => Margen.HasValue ? $"{Margen:0.#} %" : "-";
    }
}
