using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Aplicacion_Distribuidora.Services
{
    // Utilidades de texto comunes a todo el programa: limpieza de lo que escribe el usuario,
    // textos que se muestran a partir de lo guardado en la base, y búsqueda común a todas las pantallas
    public static class TextoPantalla
    {
        // Quita espacios de más: "  Coca   Cola " -> "Coca Cola". La usan productos y clientes.
        public static string Normalizar(string texto) =>
            Regex.Replace((texto ?? "").Trim(), @"\s+", " ");

        // En la base algunos valores se guardan sin espacios ni tildes ("CuentaCorriente", "EnPreparacion", "Envio").
        // Esto los traduce a como se leen en pantalla; cualquier otro valor se muestra tal cual.
        public static string Mostrar(string valor) => valor switch
        {
            "CuentaCorriente" => "Cuenta corriente",
            "EnPreparacion" => "En preparación",
            "EnDistribucion" => "En distribución",
            "Envio" => "Envío",
            // Tipos de movimiento de stock
            "Inicial" => "Stock inicial",
            "ModificacionPedido" => "Modificación de pedido",
            "Cancelacion" => "Cancelación de pedido",
            _ => valor
        };

        // Búsqueda de todas las pantallas: el texto se separa en palabras y cada palabra tiene que aparecer
        // en alguno de los campos. No distingue mayúsculas ni tildes ("perez" encuentra "Pérez").
        public static bool Coincide(string busqueda, params string[] campos)
        {
            var palabras = (busqueda ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return palabras.All(palabra => campos.Any(campo => Contiene(campo, palabra)));
        }

        // Igual, para listas de pedidos: además cada palabra puede ser el N° de pedido ("15" o "#15")
        public static bool CoincidePedido(string busqueda, int pedidoId, params string[] campos)
        {
            var palabras = (busqueda ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return palabras.All(palabra =>
                pedidoId.ToString() == palabra.TrimStart('#') ||
                campos.Any(campo => Contiene(campo, palabra)));
        }

        public static bool Contiene(string texto, string parte) =>
            CultureInfo.InvariantCulture.CompareInfo.IndexOf(texto ?? "", parte,
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
    }
}
