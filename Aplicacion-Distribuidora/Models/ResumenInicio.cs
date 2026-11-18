using System;
using System.Collections.Generic;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Models
{
    // Todo lo que muestra la pantalla de Inicio, leído de una sola vez (ver ServicioInicio).
    // No se guarda en la base: se arma cada vez que se abre o se actualiza el Inicio.
    public class ResumenInicio
    {
        // Tarjetas
        public decimal VentasHoy { get; set; }
        public decimal VentasAyer { get; set; }
        // Vendido hoy y ayer (como "Vendido" en Reportes de ventas)
        // Cobrado hoy: la plata que entró hoy, por método (pagos de hoy menos devoluciones de hoy)
        public decimal EfectivoHoy { get; set; }
        public decimal TransferenciaHoy { get; set; }
        public decimal CobradoHoy => EfectivoHoy + TransferenciaHoy;
        public int PedidosPorPreparar { get; set; }      // Registrado
        public int PedidosEnPreparacion { get; set; }
        public int PedidosNuevosHoy { get; set; }
        public int EntregasPendientes { get; set; }      // En distribución
        public int ClientesConDeuda { get; set; }
        public decimal DeudaTotal { get; set; }
        public int ProductosStockBajo { get; set; }
        public int ProductosSinStock { get; set; }

        public int PedidosPendientes => PedidosPorPreparar + PedidosEnPreparacion;

        // Bloques
        public List<PedidoReciente> PedidosRecientes { get; set; } = new List<PedidoReciente>();
        public List<EntregaProxima> EntregasProximas { get; set; } = new List<EntregaProxima>();
        public List<TareaPendiente> Tareas { get; set; } = new List<TareaPendiente>();
        public List<VentaDia> Ventas { get; set; } = new List<VentaDia>();
        public List<ProductoStockBajo> StockBajo { get; set; } = new List<ProductoStockBajo>();
        public List<ClienteDeudor> MayoresDeudores { get; set; } = new List<ClienteDeudor>();
    }

    public class PedidoReciente
    {
        public int Id { get; set; }
        public string Cliente { get; set; }
        public DateTime Fecha { get; set; }
        public decimal Total { get; set; }
        public string Estado { get; set; }

        public string EstadoTexto => TextoPantalla.Mostrar(Estado);
        // Lo completa la pantalla con los colores de estado de "Estado e historial de pedidos"
        public string ColorEstado { get; set; }
    }

    // Pedido todavía sin entregar, con el día en que se tiene que entregar
    public class EntregaProxima
    {
        public int PedidoId { get; set; }
        public string Cliente { get; set; }
        public string Direccion { get; set; }
        public DateTime Fecha { get; set; }
        public string Estado { get; set; }
        public bool EsHoy { get; set; }
        public bool Atrasada { get; set; }

        public string FechaTexto => EsHoy ? "Hoy" : Atrasada ? $"Atrasado ({Fecha:dd/MM})" : Fecha.ToString("ddd dd/MM");
        public string EstadoTexto => TextoPantalla.Mostrar(Estado);
        public string ColorEstado { get; set; }
    }

    public class TareaPendiente
    {
        public string Nombre { get; set; }
        public int Cantidad { get; set; }

        public bool HayPendientes => Cantidad > 0;
    }

    // Lo vendido un día: los pedidos registrados ese día que no se cancelaron (como en Reportes de ventas)
    public class VentaDia
    {
        public DateTime Dia { get; set; }
        public decimal Importe { get; set; }
        public bool EsHoy { get; set; }
        // Alto de la barra en el gráfico: lo calcula la pantalla según el día de más ventas
        public double AltoBarra { get; set; }

        public string DiaTexto => Dia.ToString("dd/MM");

        // Arriba de la barra, corto para que entre: "950", "12 mil", "1,2 M" (el exacto se ve al pasar el mouse)
        public string ImporteCorto =>
            Importe <= 0 ? ""
            : Importe < 1_000 ? $"{Importe:0}"
            : Importe < 1_000_000 ? $"{Importe / 1_000:0} mil"
            : $"{Importe / 1_000_000:0.#} M";

        // Para el eje del gráfico: "$ 500 mil", "$ 2 M"
        public static string Corto(decimal importe) =>
            importe < 1_000 ? $"$ {importe:0}"
            : importe < 1_000_000 ? $"$ {importe / 1_000:0.#} mil"
            : $"$ {importe / 1_000_000:0.#} M";
    }

    public class ProductoStockBajo
    {
        public string Nombre { get; set; }
        public int Stock { get; set; }
        public int StockMinimo { get; set; }
    }

    public class ClienteDeudor
    {
        public int Id { get; set; }
        public string Nombre { get; set; }
        public decimal Debe { get; set; }
    }
}
