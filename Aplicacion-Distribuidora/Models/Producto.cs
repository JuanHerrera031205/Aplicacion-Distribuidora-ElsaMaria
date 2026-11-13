using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;

namespace Aplicacion_Distribuidora.Models
{
    public class Producto
    {
        public int Id { get; set; }
        public string Codigo { get; set; }
        public string Nombre { get; set; }
        public string Marca { get; set; }
        public string Categoria { get; set; }
        // Precio de venta (lista minorista)
        public decimal Precio { get; set; }

        // Lista mayorista (opcional). Se cobra a los clientes mayoristas y, si se indica CantidadMayorista,
        // a cualquier cliente que lleve esa cantidad o más. Ver ServicioPrecios.
        public decimal? PrecioMayorista { get; set; }
        public int? CantidadMayorista { get; set; }

        // Lo que costó la última compra (por unidad). Sirve para calcular la ganancia de cada venta.
        public decimal Costo { get; set; }

        public int Stock { get; set; }

        // Cuando el stock llega a este número (o menos) se avisa que se está por acabar. 0 = solo avisar sin stock.
        public int StockMinimo { get; set; } = StockMinimoPorDefecto;

        public const int StockMinimoPorDefecto = 5;

        // Para mostrar en pantalla (no se guarda): sin stock o en el mínimo o por debajo
        [NotMapped]
        public bool StockBajo => Activo && (Stock <= 0 || Stock <= StockMinimo);

        [NotMapped]
        public string EstadoStock => !Activo ? "Dado de baja" : Stock <= 0 ? "Sin stock" : Stock <= StockMinimo ? "Stock bajo" : "";

        public bool Activo { get; set; } = true;

        // Para mostrar en pantalla (no se guarda en la base). Un producto es nombre + marca,
        // así que se muestran los dos para no confundir, por ejemplo, el mismo agua de dos marcas
        [NotMapped]
        public string NombreCompleto => $"{Nombre} - {Marca}";

        public ICollection<DetallePedido> Detalles { get; set; }
    }
}
