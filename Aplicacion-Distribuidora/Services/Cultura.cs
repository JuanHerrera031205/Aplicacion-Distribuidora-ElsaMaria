using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace Aplicacion_Distribuidora.Services
{
    // Los importes (precios, costos, pagos) se cargan con centavos como máximo: con más decimales,
    // lo que se ve redondeado en pantalla no coincide con lo guardado (por ejemplo, un total de $ 99,999
    // se ve "$ 100,00" pero no se puede pagar con $ 100).
    public static class Importes
    {
        public static bool TieneMasDeDosDecimales(decimal importe) => decimal.Round(importe, 2) != importe;

        public static void ControlarCentavos(decimal importe, string que)
        {
            if (TieneMasDeDosDecimales(importe))
                throw new System.InvalidOperationException($"{que} puede tener hasta 2 decimales (centavos).");
        }
    }

    // Todo el programa muestra los importes, fechas y números como en Argentina ("$ 1.234,56", "18/11/2026"),
    // sin importar el idioma de Windows de la computadora.
    // Sin esto, lo que se arma en el código usaba el idioma de Windows y las tablas (StringFormat de WPF)
    // el inglés de Estados Unidos ("$1,234.56"): el mismo importe se veía de dos formas.
    public static class Cultura
    {
        public static readonly CultureInfo Argentina = CultureInfo.GetCultureInfo("es-AR");

        private static bool _aplicada;

        // Se llama una sola vez, al arrancar, antes de abrir cualquier ventana
        public static void Aplicar()
        {
            if (_aplicada)
                return;
            _aplicada = true;

            CultureInfo.DefaultThreadCurrentCulture = Argentina;
            CultureInfo.DefaultThreadCurrentUICulture = Argentina;
            CultureInfo.CurrentCulture = Argentina;
            CultureInfo.CurrentUICulture = Argentina;

            // WPF formatea las vistas (StringFormat={0:C}, fechas) con el idioma de cada elemento, que por defecto
            // es "en-US" sin importar Windows: se cambia para todos los elementos (los textos de adentro, como
            // los Run, lo heredan del elemento que los contiene)
            var idioma = XmlLanguage.GetLanguage(Argentina.IetfLanguageTag);
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(idioma));
        }
    }
}
