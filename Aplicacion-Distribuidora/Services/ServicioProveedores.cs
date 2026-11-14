using System;
using System.Collections.Generic;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Services
{
    public class DatosProveedor
    {
        public string Nombre { get; set; } = "";
        public string Telefono { get; set; } = "";
        public string Cuit { get; set; } = "";
        public string Observaciones { get; set; } = "";
    }

    // Proveedores y el historial de compras.
    // Los errores de validación se informan con InvalidOperationException, cuyo mensaje se muestra tal cual al usuario.
    public static class ServicioProveedores
    {
        public static List<Proveedor> Activos(AppDbContext db) =>
            db.Proveedores.Where(p => p.Activo).OrderBy(p => p.Nombre).ToList();

        private static Proveedor Validar(AppDbContext db, DatosProveedor datos, int? proveedorId)
        {
            string nombre = TextoPantalla.Normalizar(datos.Nombre);
            string telefono = TextoPantalla.Normalizar(datos.Telefono);
            string cuit = TextoPantalla.Normalizar(datos.Cuit);
            string observaciones = TextoPantalla.Normalizar(datos.Observaciones);

            if (nombre == "")
                throw new InvalidOperationException("Ingresá el nombre del proveedor.");
            if (nombre.Length > 100)
                throw new InvalidOperationException("El nombre puede tener hasta 100 caracteres.");
            if (telefono.Length > 40)
                throw new InvalidOperationException("El teléfono puede tener hasta 40 caracteres.");
            if (cuit != "" && !System.Text.RegularExpressions.Regex.IsMatch(cuit, @"^\d{2}-?\d{8}-?\d$"))
                throw new InvalidOperationException("El CUIT tiene que tener 11 números (por ejemplo 30-12345678-9).");
            if (observaciones.Length > 300)
                throw new InvalidOperationException("Las observaciones pueden tener hasta 300 caracteres.");

            var otro = db.Proveedores.Where(p => p.Id != proveedorId).AsEnumerable()
                .FirstOrDefault(p => ServicioProductos.MismoTexto(p.Nombre, nombre));
            if (otro != null)
                throw new InvalidOperationException(otro.Activo
                    ? $"Ya hay un proveedor llamado \"{otro.Nombre}\"."
                    : $"Ya hay un proveedor llamado \"{otro.Nombre}\", dado de baja. Podés reactivarlo.");

            return new Proveedor
            {
                Nombre = nombre,
                Telefono = telefono == "" ? null : telefono,
                Cuit = cuit == "" ? null : cuit,
                Observaciones = observaciones == "" ? null : observaciones
            };
        }

        public static Proveedor Registrar(AppDbContext db, DatosProveedor datos)
        {
            var proveedor = Validar(db, datos, null);
            db.Proveedores.Add(proveedor);
            db.SaveChanges();
            return proveedor;
        }

        public static void Modificar(AppDbContext db, int proveedorId, DatosProveedor datos)
        {
            var proveedor = db.Proveedores.Find(proveedorId)
                ?? throw new InvalidOperationException("El proveedor ya no existe.");
            var nuevos = Validar(db, datos, proveedorId);
            proveedor.Nombre = nuevos.Nombre;
            proveedor.Telefono = nuevos.Telefono;
            proveedor.Cuit = nuevos.Cuit;
            proveedor.Observaciones = nuevos.Observaciones;
            db.SaveChanges();
        }

        // Compras que quedaron debiendo al proveedor (una compra sin costos cargados no tiene nada que pagar)
        public static readonly System.Linq.Expressions.Expression<Func<Compra, bool>> SinPagar =
            c => c.GastoId == null && c.Total > 0;

        public static bool TieneCompras(AppDbContext db, int proveedorId) =>
            db.Compras.Any(c => c.ProveedorId == proveedorId);

        // Sin compras se borra; con compras solo se da de baja (para no perder a quién se le compró)
        public static void Eliminar(AppDbContext db, int proveedorId)
        {
            var proveedor = db.Proveedores.Find(proveedorId)
                ?? throw new InvalidOperationException("El proveedor ya no existe.");
            if (TieneCompras(db, proveedorId))
                throw new InvalidOperationException("El proveedor tiene compras registradas: no se puede eliminar, podés darlo de baja.");
            db.Proveedores.Remove(proveedor);
            db.SaveChanges();
        }

        public static void CambiarActivo(AppDbContext db, int proveedorId, bool activo)
        {
            var proveedor = db.Proveedores.Find(proveedorId)
                ?? throw new InvalidOperationException("El proveedor ya no existe.");
            proveedor.Activo = activo;
            db.SaveChanges();
        }

        // Lo comprado a cada proveedor en total (para la lista de proveedores)
        public static Dictionary<int, (int Compras, decimal Total, DateTime? Ultima)> Resumen(AppDbContext db) =>
            db.Compras.Where(c => c.ProveedorId != null)
                .GroupBy(c => c.ProveedorId.Value)
                .Select(g => new { Id = g.Key, Cantidad = g.Count(), Total = g.Sum(c => c.Total), Ultima = g.Max(c => c.Fecha) })
                .ToList()
                .ToDictionary(x => x.Id, x => (x.Cantidad, x.Total, (DateTime?)x.Ultima));

        // Compras de un período (días incluidos), la más nueva primero. proveedorId: null = todos.
        public static List<FilaCompra> Compras(AppDbContext db, DateTime? desde, DateTime? hasta, int? proveedorId = null)
        {
            var consulta = db.Compras.AsQueryable();
            if (desde.HasValue)
                consulta = consulta.Where(c => c.Fecha >= desde.Value.Date);
            if (hasta.HasValue)
            {
                var fin = hasta.Value.Date.AddDays(1);
                consulta = consulta.Where(c => c.Fecha < fin);
            }
            if (proveedorId.HasValue)
                consulta = consulta.Where(c => c.ProveedorId == proveedorId);

            return consulta
                .OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Id)
                .Select(c => new FilaCompra
                {
                    Id = c.Id,
                    Fecha = c.Fecha,
                    Proveedor = c.Proveedor != null ? c.Proveedor.Nombre : null,
                    Comprobante = c.Comprobante,
                    Total = c.Total,
                    Productos = c.Detalles.Count,
                    Unidades = c.Detalles.Sum(d => d.Cantidad),
                    Usuario = c.Vendedor != null ? c.Vendedor.Usuario : null,
                    MetodoPago = c.Pago != null ? c.Pago.MetodoPago : null,
                    FechaPago = c.Pago != null ? c.Pago.Fecha : null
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
        public string Proveedor { get; set; }
        public string Comprobante { get; set; }
        public decimal Total { get; set; }
        public int Productos { get; set; }
        public int Unidades { get; set; }
        public string Usuario { get; set; }

        // Cómo se le pagó al proveedor (null: quedó debiendo)
        public string MetodoPago { get; set; }
        public DateTime? FechaPago { get; set; }

        // Sin costos cargados (total $0) no hay nada que pagar: no cuenta como deuda
        public bool Pagada => MetodoPago != null || Total <= 0;
        public string ProveedorTexto => Proveedor ?? "Sin proveedor";
        public string ComprobanteTexto => Comprobante ?? "-";
        public string PagoTexto => MetodoPago ?? (Total <= 0 ? "-" : "Debe");
    }
}
