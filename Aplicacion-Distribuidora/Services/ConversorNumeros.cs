using System.Globalization;

namespace Aplicacion_Distribuidora.Services
{
    // Convierte a número lo que el usuario escribe en un campo de precio, sin depender del idioma de Windows.
    // Reglas (pensadas para la forma de escribir en Argentina):
    //   - Coma y punto juntos: el último es el decimal  ->  "1.500,50" = 1500.50 ; "1,500.50" = 1500.50
    //   - Solo una coma: es el decimal                  ->  "1500,50"  = 1500.50
    //   - Solo un punto seguido de 3 dígitos: son miles ->  "3.500"    = 3500
    //   - Solo un punto seguido de 1, 2 o 4+ dígitos: es el decimal -> "1500.50" = 1500.50
    //   - Varios puntos o varias comas: separan miles   ->  "1.500.000" = 1500000
    public static class ConversorNumeros
    {
        public static bool TryParseDecimal(string texto, out decimal valor)
        {
            valor = 0;
            if (string.IsNullOrWhiteSpace(texto))
                return false;

            texto = texto.Trim().Replace(" ", "");

            int cantComas = texto.Count(c => c == ',');
            int cantPuntos = texto.Count(c => c == '.');

            string normalizado;
            if (cantComas > 0 && cantPuntos > 0)
            {
                char sepDecimal = texto.LastIndexOf(',') > texto.LastIndexOf('.') ? ',' : '.';
                char sepMiles = sepDecimal == ',' ? '.' : ',';

                // El separador decimal solo puede aparecer una vez
                if (texto.Count(c => c == sepDecimal) > 1)
                    return false;

                normalizado = texto.Replace(sepMiles.ToString(), "").Replace(sepDecimal, '.');
            }
            else if (cantComas == 1)
            {
                normalizado = texto.Replace(',', '.');
            }
            else if (cantPuntos == 1)
            {
                int digitosDespues = texto.Length - texto.IndexOf('.') - 1;
                normalizado = digitosDespues == 3 ? texto.Replace(".", "") : texto;
            }
            else
            {
                // Sin separadores, o varios del mismo tipo (separadores de miles)
                normalizado = texto.Replace(".", "").Replace(",", "");
            }

            return decimal.TryParse(normalizado, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out valor);
        }
    }
}
