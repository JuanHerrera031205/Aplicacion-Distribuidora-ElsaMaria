using System;
using System.Globalization;
using System.Windows.Data;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Muestra en las tablas los valores guardados sin espacios ni tildes como se leen ("CuentaCorriente" -> "Cuenta corriente").
    // Uso en XAML: Binding="{Binding Estado, Converter={StaticResource TextoPantalla}}"
    // El orden de la columna sigue usando el valor guardado.
    public class ConversorTextoPantalla : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            TextoPantalla.Mostrar(value as string);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
