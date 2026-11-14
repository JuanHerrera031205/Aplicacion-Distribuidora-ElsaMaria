using System;
using System.Collections.Generic;

namespace Aplicacion_Distribuidora.Models
{
    // A quién se le compra la mercadería
    public class Proveedor
    {
        public int Id { get; set; }
        public string Nombre { get; set; }
        public string? Telefono { get; set; }
        public string? Cuit { get; set; }
        public string? Observaciones { get; set; }

        // false: dado de baja (no aparece para elegir en una compra nueva, pero se conservan sus compras)
        public bool Activo { get; set; } = true;

        public ICollection<Compra> Compras { get; set; }
    }

    // Una compra de mercadería (lo que antes era solo "ingreso de productos"): a quién, cuándo y a qué costo.
    // Cada línea suma stock (con su movimiento en el historial) y actualiza el costo del producto.
    public class Compra
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }

        // Vacío: compra sin proveedor cargado (por ejemplo, mercadería que se compró en un mayorista cualquiera)
        public int? ProveedorId { get; set; }
        public Proveedor? Proveedor { get; set; }

        // N° de factura o remito del proveedor (opcional)
        public string? Comprobante { get; set; }
        public decimal Total { get; set; }

        public int? VendedorId { get; set; }
        public Vendedor? Vendedor { get; set; }

        // Pago al proveedor: el gasto "Pago a proveedor" de la Caja con que se pagó (efectivo o transferencia).
        // Vacío: quedó debiendo. Si ese gasto se borra en Caja, la compra vuelve a quedar sin pagar.
        public int? GastoId { get; set; }
        public Gasto? Pago { get; set; }

        public ICollection<DetalleCompra> Detalles { get; set; }
    }

    public class DetalleCompra
    {
        public int Id { get; set; }
        public int CompraId { get; set; }
        public Compra Compra { get; set; }
        public int ProductoId { get; set; }
        public Producto Producto { get; set; }
        public int Cantidad { get; set; }
        public decimal CostoUnitario { get; set; }

        public decimal Subtotal => Cantidad * CostoUnitario;
    }
}
