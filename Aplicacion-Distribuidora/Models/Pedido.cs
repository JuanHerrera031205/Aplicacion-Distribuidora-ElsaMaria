using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aplicacion_Distribuidora.Models
{
    public class Pedido
    {
        public int Id { get; set; }
        // Cuándo se registró
        public DateTime Fecha { get; set; }

        // Día en que se tiene que entregar (o en que lo retira el cliente). Solo la fecha.
        public DateTime FechaEntrega { get; set; }
        public string FormaDePago { get; set; }
        public string TipoEntrega { get; set; }
        public string Estado { get; set; }
        public decimal Total { get; set; }

        public int ClienteId { get; set; }
        public int VendedorId { get; set; }

        // Para ordenar las tablas por estado siguiendo el recorrido del pedido (no se guarda en la base)
        [NotMapped]
        public int OrdenEstado => Services.ServicioPedidos.OrdenEstado(Estado);

        public Cliente Cliente { get; set; }
        public Vendedor Vendedor { get; set; }
        public ICollection<DetallePedido> Detalles { get; set; }
        public ICollection<Pago> Pagos { get; set; }
    }
}
