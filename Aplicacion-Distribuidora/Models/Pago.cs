using System;

namespace Aplicacion_Distribuidora.Models
{
    // Un cobro de un pedido. Un pedido puede tener varios (pagos parciales) y queda pagado
    // cuando la suma de sus pagos no anulados llega al total (ver ServicioPagos).
    // El cliente es el del pedido: no se guarda aparte.
    public class Pago
    {
        public int Id { get; set; }
        public decimal Importe { get; set; }
        public DateTime Fecha { get; set; }
        public string MetodoPago { get; set; }

        // Al cancelar un pedido pagado el pago no se borra: se marca anulado (el dinero se le devolvió
        // al cliente), así queda registrado qué se cobró y cuándo se devolvió
        public bool Anulado { get; set; }
        public DateTime? FechaAnulacion { get; set; }

        public int PedidoId { get; set; }

        public Pedido Pedido { get; set; }
    }
}
