using System;

namespace Aplicacion_Distribuidora.Models
{
    // Tipos de movimiento, tal como se guardan en la base (en pantalla se leen con TextoPantalla.Mostrar)
    public static class TiposMovimiento
    {
        public const string Inicial = "Inicial";                        // stock que había al empezar el historial
        public const string Ingreso = "Ingreso";                        // Registrar productos
        public const string Venta = "Venta";                            // Registrar pedido
        public const string ModificacionPedido = "ModificacionPedido";  // Modificar pedido (puede sumar o restar)
        public const string Cancelacion = "Cancelacion";                // se canceló un pedido: vuelve el stock
        public const string Ajuste = "Ajuste";                          // rotura, vencimiento, conteo de inventario...
    }

    // Cada vez que cambia el stock de un producto queda un movimiento: qué pasó, cuántas unidades,
    // cómo quedó el stock y quién lo hizo. Nunca se modifican ni se borran (salvo junto con el producto,
    // que solo se puede eliminar si nunca se vendió). Ver ServicioStock.
    public class MovimientoStock
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }

        public int ProductoId { get; set; }
        public Producto Producto { get; set; }

        public string Tipo { get; set; }

        // Positiva si entró mercadería, negativa si salió
        public int Cantidad { get; set; }
        public int StockAnterior { get; set; }
        public int StockResultante { get; set; }

        // Solo en los ajustes: por qué se ajustó ("Rotura", "Vencimiento"...) y un comentario opcional
        public string? Motivo { get; set; }
        public string? Observacion { get; set; }

        // Pedido que lo causó (ventas, modificaciones y cancelaciones)
        public int? PedidoId { get; set; }
        public Pedido? Pedido { get; set; }

        // Compra que lo causó (ingresos de mercadería)
        public int? CompraId { get; set; }
        public Compra? Compra { get; set; }

        // Cuenta con la que se hizo. Vacío en el stock inicial y en lo que hace el programa solo.
        public int? VendedorId { get; set; }
        public Vendedor? Vendedor { get; set; }
    }
}
