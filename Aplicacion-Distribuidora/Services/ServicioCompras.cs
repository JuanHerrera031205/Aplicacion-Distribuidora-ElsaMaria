using System;
using System.Collections.Generic;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Services
{
    // Historial de compras de mercadería (se registran en Stock → Registrar compra)
    public static class ServicioCompras
    {
        // Compras de un período (días incluidos), la más nueva primero. Sin fechas: todas.
        public static List<FilaCompra> Compras(AppDbContext db, DateTime? desde, DateTime? hasta)
        {
            var consulta = db.Compras.AsQueryable();
            if (desde.HasValue)
                consulta = consulta.Where(c => c.Fecha >= desde.Value.Date);
            if (hasta.HasValue)
            {
                var fin = hasta.Value.Date.AddDays(1);
                consulta = consulta.Where(c => c.Fecha < fin);
            }

            return consulta
                .OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Id)
                .Select(c => new FilaCompra
                {
                    Id = c.Id,
                    Fecha = c.Fecha,
                    Comprobante = c.Comprobante,
                    Total = c.Total,
                    Productos = c.Detalles.Count,
                    Unidades = c.Detalles.Sum(d => d.Cantidad),
                    Usuario = c.Vendedor != null ? c.Vendedor.Usuario : null
                })
                .ToList();
        }

        public static List<DetalleCompra> DetalleDe(AppDbContext db, int compraId) =>
            db.DetallesCompra.Include(d => d.Producto)
                .Where(d => d.CompraId == compraId)
                .OrderBy(d => d.Id)
                .ToList();
    }

    public class FilaCompra
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public string Comprobante { get; set; }
        public decimal Total { get; set; }
        public int Productos { get; set; }
        public int Unidades { get; set; }
        public string Usuario { get; set; }

        public string ComprobanteTexto => Comprobante ?? "-";
    }
}
