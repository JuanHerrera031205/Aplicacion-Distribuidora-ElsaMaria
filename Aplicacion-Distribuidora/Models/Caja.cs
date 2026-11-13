using System;

namespace Aplicacion_Distribuidora.Models
{
    // Una salida de dinero que no es una devolución de un pedido: alquiler, servicios, un pago a un proveedor...
    public class Gasto
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public string Categoria { get; set; }
        public string? Descripcion { get; set; }
        public decimal Importe { get; set; }
        public string MetodoPago { get; set; }      // "Efectivo" o "Transferencia"

        public int? VendedorId { get; set; }
        public Vendedor? Vendedor { get; set; }
    }

    // Apertura y cierre de la caja de un día: con cuánto efectivo se empezó y cuánto se contó al cerrar.
    // Hay uno por día como máximo.
    public class CierreCaja
    {
        public int Id { get; set; }
        public DateTime Dia { get; set; }               // solo la fecha
        public decimal EfectivoInicial { get; set; }

        // Vacío mientras la caja está abierta
        public decimal? EfectivoContado { get; set; }
        public DateTime? FechaCierre { get; set; }
        public string? Observacion { get; set; }

        public int? VendedorId { get; set; }
        public Vendedor? Vendedor { get; set; }

        public bool Cerrada => EfectivoContado.HasValue;
    }
}
