using System;
using System.Collections.Generic;
using System.Linq;

namespace Aplicacion_Distribuidora.Models
{
    // Datos de los documentos que se imprimen (ver ServicioDocumentos y DocumentosImpresos).
    // No se guardan en la base: se arman en el momento de imprimir.

    // Encabezado común de todos los documentos
    public class DatosNegocio
    {
        public string Nombre { get; set; }
        public string Direccion { get; set; }
        public string Telefono { get; set; }
    }

    public class ComprobantePedido
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public DateTime FechaEntrega { get; set; }
        public string Cliente { get; set; }
        public string Dni { get; set; }
        public string Direccion { get; set; }
        public string Telefono { get; set; }
        public string Vendedor { get; set; }
        public string TipoEntrega { get; set; }
        public string FormaDePago { get; set; }
        public string Estado { get; set; }
        public decimal Total { get; set; }
        public List<LineaComprobante> Lineas { get; set; } = new List<LineaComprobante>();
        public List<PagoComprobante> Pagos { get; set; } = new List<PagoComprobante>();

        public decimal Cobrado => Pagos.Where(p => !p.Anulado).Sum(p => p.Importe);
        public decimal Falta => Math.Max(0, Total - Cobrado);
    }

    public class LineaComprobante
    {
        public string Producto { get; set; }
        public int Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public decimal Subtotal => Cantidad * PrecioUnitario;
    }

    public class PagoComprobante
    {
        public DateTime Fecha { get; set; }
        public string Metodo { get; set; }
        public decimal Importe { get; set; }
        public bool Anulado { get; set; }
    }

    // Un pedido en la hoja del repartidor
    public class ParadaReparto
    {
        public int PedidoId { get; set; }
        public string Cliente { get; set; }
        public string Direccion { get; set; }
        public string Telefono { get; set; }
        public string Productos { get; set; }      // "3 × Coca Cola 2L - Coca, 2 × Agua 500 - Villavicencio"
        public decimal Total { get; set; }
        // Lo que tiene que cobrar el repartidor. A los de cuenta corriente no se les cobra en la entrega.
        public decimal ACobrar { get; set; }
        public bool CuentaCorriente { get; set; }
    }
}
