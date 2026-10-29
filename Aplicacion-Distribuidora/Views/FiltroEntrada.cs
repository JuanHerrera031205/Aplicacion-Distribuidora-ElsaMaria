using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Aplicacion_Distribuidora.Views
{
    // Qué caracteres se pueden escribir en un campo
    public enum TipoEntrada
    {
        Libre,
        Letras,         // nombres, apellidos, localidades: letras, espacios, ' - .
        Digitos,        // DNI, teléfono, altura, piso, cantidades
        Precio,         // números con coma o punto: "1.500,50"
        Alfanumerico,   // departamento: letras y números
        Calle           // letras, números, espacios y puntos (sin comas)
    }

    // Impide escribir (o pegar) caracteres que no corresponden al campo.
    // Uso en XAML: vistas:FiltroEntrada.Tipo="Digitos"
    public static class FiltroEntrada
    {
        public static readonly DependencyProperty TipoProperty = DependencyProperty.RegisterAttached(
            "Tipo", typeof(TipoEntrada), typeof(FiltroEntrada),
            new PropertyMetadata(TipoEntrada.Libre, AlCambiarTipo));

        public static TipoEntrada GetTipo(DependencyObject d) => (TipoEntrada)d.GetValue(TipoProperty);
        public static void SetTipo(DependencyObject d, TipoEntrada valor) => d.SetValue(TipoProperty, valor);

        public static bool Permitido(char c, TipoEntrada tipo) => tipo switch
        {
            TipoEntrada.Letras => char.IsLetter(c) || c == ' ' || c == '\'' || c == '-' || c == '.',
            TipoEntrada.Digitos => char.IsDigit(c),
            TipoEntrada.Precio => char.IsDigit(c) || c == ',' || c == '.',
            TipoEntrada.Alfanumerico => char.IsLetterOrDigit(c),
            TipoEntrada.Calle => char.IsLetterOrDigit(c) || c == ' ' || c == '.' || c == '\'' || c == '-',
            _ => true
        };

        private static void AlCambiarTipo(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not TextBox campo)
                return;

            campo.PreviewTextInput -= AlEscribir;
            campo.PreviewKeyDown -= AlPresionarTecla;
            DataObject.RemovePastingHandler(campo, AlPegar);
            if ((TipoEntrada)e.NewValue == TipoEntrada.Libre)
                return;

            campo.PreviewTextInput += AlEscribir;
            campo.PreviewKeyDown += AlPresionarTecla;
            DataObject.AddPastingHandler(campo, AlPegar);
        }

        // La barra espaciadora no pasa por PreviewTextInput en WPF: se controla aparte
        private static void AlPresionarTecla(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space && !Permitido(' ', GetTipo((DependencyObject)sender)))
                e.Handled = true;
        }

        private static void AlEscribir(object sender, TextCompositionEventArgs e)
        {
            var tipo = GetTipo((DependencyObject)sender);
            if (!e.Text.All(c => Permitido(c, tipo)))
                e.Handled = true;
        }

        // Al pegar, se quitan los caracteres no permitidos (ej: un DNI "35.123.456" se pega como "35123456")
        private static void AlPegar(object sender, DataObjectPastingEventArgs e)
        {
            var campo = (TextBox)sender;
            var tipo = GetTipo(campo);

            if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText))
            {
                e.CancelCommand();
                return;
            }

            string pegado = (string)e.DataObject.GetData(DataFormats.UnicodeText);
            string filtrado = new string(pegado.Where(c => Permitido(c, tipo)).ToArray());
            if (filtrado == pegado)
                return;

            e.CancelCommand();
            int espacio = campo.MaxLength > 0 ? campo.MaxLength - campo.Text.Length + campo.SelectionLength : int.MaxValue;
            if (filtrado.Length > espacio)
                filtrado = filtrado[..Math.Max(0, espacio)];
            campo.SelectedText = filtrado;
            campo.CaretIndex = campo.SelectionStart + filtrado.Length;
            campo.SelectionLength = 0;
        }
    }
}
