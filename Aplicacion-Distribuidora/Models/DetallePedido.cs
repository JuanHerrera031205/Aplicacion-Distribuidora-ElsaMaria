using System.ComponentModel.DataAnnotations.Schema;

namespace Aplicacion_Distribuidora.Models
{
    // Una línea de un pedido: qué producto, cuántos y a qué precio se vendió
    public class DetallePedido
    {
        public int Id { get; set; }
        public int Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }

        // Costo del producto en el momento de la venta: así la ganancia de una venta vieja no cambia
        // cuando después sube el costo
        public decimal CostoUnitario { get; set; }

        // Se calcula: no se guarda en la base (siempre es cantidad × precio)
        [NotMapped]
        public decimal Subtotal => Cantidad * PrecioUnitario;

        public int PedidoId { get; set; }
        public int ProductoId { get; set; }

        public Pedido Pedido { get; set; }
        public Producto Producto { get; set; }
    }
}
