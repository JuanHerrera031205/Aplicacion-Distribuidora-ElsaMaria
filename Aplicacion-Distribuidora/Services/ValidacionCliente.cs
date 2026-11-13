using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Aplicacion_Distribuidora.Services
{
    // Datos de un cliente tal como se cargan en el formulario, antes de guardarlos
    public class DatosCliente
    {
        public string Nombre { get; set; } = "";
        public string Apellido { get; set; } = "";
        public string DNI { get; set; } = "";
        public Telefono Telefono { get; set; } = new Telefono();
        public Direccion Direccion { get; set; } = new Direccion();
        public string TipoDeCliente { get; set; } = "";
        public string ListaPrecios { get; set; } = Models.ListasPrecios.Minorista;
    }

    // Teléfono argentino separado en partes. Se guarda en la base como un único texto,
    // con el código de país +54: "+54 9 381 456-7890" (celular) o "+54 381 456-7890" (fijo)
    public class Telefono
    {
        public const string CodigoPais = "54";

        public bool Celular { get; set; } = true;     // los celulares llevan un 9 después del +54
        public string CodigoArea { get; set; } = "";
        public string Numero { get; set; } = "";       // solo dígitos

        public override string ToString()
        {
            var partes = new List<string> { "+" + CodigoPais };
            if (Celular)
                partes.Add("9");
            if (CodigoArea != "")
                partes.Add(CodigoArea);
            partes.Add(ValidacionCliente.FormatearNumero(ValidacionCliente.SoloDigitos(Numero), this));
            return string.Join(" ", partes);
        }

        // Lee un teléfono guardado. Entiende el formato nuevo ("+54 9 381 456-7890")
        // y los teléfonos cargados antes, que son solo dígitos ("3814567890")
        public static Telefono Leer(string texto)
        {
            texto = (texto ?? "").Trim();
            var telefono = new Telefono();

            if (texto.StartsWith("+"))
            {
                var partes = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
                partes.RemoveAt(0);   // "+54"

                telefono.Celular = false;
                if (partes.Count > 2 && partes[0] == "9")
                {
                    telefono.Celular = true;
                    partes.RemoveAt(0);
                }

                if (partes.Count > 0)
                {
                    telefono.Numero = ValidacionCliente.SoloDigitos(partes[^1]);
                    telefono.CodigoArea = string.Concat(partes.Take(partes.Count - 1).Select(ValidacionCliente.SoloDigitos));
                }
                return telefono;
            }

            // Formato viejo: se asume Argentina. Con 10 dígitos se separa el código de área
            // (11 para Buenos Aires; si no, 3 dígitos, que es lo más común en el interior)
            string digitos = ValidacionCliente.SoloDigitos(texto);
            if (digitos.Length == 10)
            {
                int largoArea = digitos.StartsWith("11") ? 2 : 3;
                telefono.CodigoArea = digitos[..largoArea];
                telefono.Numero = digitos[largoArea..];
            }
            else
            {
                telefono.Numero = digitos;
            }
            return telefono;
        }
    }

    // Dirección separada en partes. Se guarda como un único texto,
    // por ejemplo "Av. Mitre 123, Piso 2 Dpto B, San Miguel de Tucumán, Tucumán"
    public class Direccion
    {
        public string Calle { get; set; } = "";
        public string Numero { get; set; } = "";
        public string Piso { get; set; } = "";
        public string Depto { get; set; } = "";
        public string Localidad { get; set; } = "";
        public string Provincia { get; set; } = "";

        public override string ToString()
        {
            string texto = $"{Calle} {Numero}";

            var pisoDepto = new List<string>();
            if (Piso != "") pisoDepto.Add($"Piso {Piso}");
            if (Depto != "") pisoDepto.Add($"Dpto {Depto}");
            if (pisoDepto.Count > 0) texto += ", " + string.Join(" ", pisoDepto);

            return $"{texto}, {Localidad}, {Provincia}";
        }

        private static readonly Regex FormatoGuardado = new Regex(
            @"^(?<calle>.+?) (?<numero>\d+)(, (Piso (?<piso>\d+))? ?(Dpto (?<depto>[\p{L}\d]+))?)?, (?<localidad>[^,]+), (?<provincia>[^,]+)$");

        private static readonly Regex CalleYNumero = new Regex(@"^(?<calle>.+?)\s+(?<numero>\d+)$");

        // Lee una dirección guardada. Las cargadas antes de este formato ("Av. Mitre 123")
        // se separan en calle y número; localidad y provincia quedan para completar
        public static Direccion Leer(string texto)
        {
            texto = (texto ?? "").Trim();

            var m = FormatoGuardado.Match(texto);
            if (m.Success)
            {
                return new Direccion
                {
                    Calle = m.Groups["calle"].Value,
                    Numero = m.Groups["numero"].Value,
                    Piso = m.Groups["piso"].Value,
                    Depto = m.Groups["depto"].Value,
                    Localidad = m.Groups["localidad"].Value,
                    Provincia = m.Groups["provincia"].Value
                };
            }

            m = CalleYNumero.Match(texto);
            if (m.Success)
                return new Direccion { Calle = m.Groups["calle"].Value, Numero = m.Groups["numero"].Value };

            return new Direccion { Calle = texto };
        }
    }

    public static class ValidacionCliente
    {
        public static readonly string[] Provincias =
        {
            "Buenos Aires", "Catamarca", "Chaco", "Chubut", "Ciudad Autónoma de Buenos Aires", "Córdoba",
            "Corrientes", "Entre Ríos", "Formosa", "Jujuy", "La Pampa", "La Rioja", "Mendoza", "Misiones",
            "Neuquén", "Río Negro", "Salta", "San Juan", "San Luis", "Santa Cruz", "Santa Fe",
            "Santiago del Estero", "Tierra del Fuego", "Tucumán"
        };

        // Letras (con tildes y ñ), espacios, apóstrofo y guion: "María José", "O'Connor", "Pérez-Gil"
        private static readonly Regex SoloNombre = new Regex(@"^[\p{L}]+([ '\-][\p{L}]+)*$");
        // Calle: letras, números, espacios y puntos ("Av. 9 de Julio", "Calle 25 de Mayo")
        private static readonly Regex SoloCalle = new Regex(@"^[\p{L}\d][\p{L}\d .'\-]*$");
        private static readonly Regex SoloLocalidad = new Regex(@"^[\p{L}][\p{L} .'\-]*$");

        public static string SoloDigitos(string texto) => new string((texto ?? "").Where(char.IsDigit).ToArray());

        // Palabras que van en minúscula salvo al principio: "María de los Ángeles", "Av. 25 de Mayo"
        private static readonly HashSet<string> Conectores = new HashSet<string> { "de", "del", "la", "las", "los", "y" };

        // Quita espacios de más y pone en mayúscula la primera letra de cada palabra: "juan  cruz" -> "Juan Cruz"
        public static string Capitalizar(string texto)
        {
            var palabras = TextoPantalla.Normalizar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", palabras.Select((p, i) =>
                i > 0 && Conectores.Contains(p.ToLower())
                    ? p.ToLower()
                    : char.ToUpper(p[0], CultureInfo.CurrentCulture) + p.Substring(1)));
        }

        // Cuántos dígitos tiene que tener el número según el código de área (en Argentina, área + número = 10 dígitos)
        public static int DigitosDelNumero(Telefono telefono)
        {
            int area = SoloDigitos(telefono.CodigoArea).Length;
            return area >= 2 && area <= 4 ? 10 - area : 8;
        }

        // Separa el número con un guion para que se lea fácil, según cuántos dígitos lleva:
        //   8 dígitos (área de 2, ej. 11):   4567-8901
        //   7 dígitos (área de 3, ej. 381):  456-7890
        //   6 dígitos (área de 4, ej. 3865): 45-6789
        public static string FormatearNumero(string digitos, Telefono telefono)
        {
            digitos = SoloDigitos(digitos);

            int esperado = DigitosDelNumero(telefono);
            int corte = esperado == 6 ? 2 : esperado == 7 ? 3 : 4;
            if (digitos.Length <= corte)
                return digitos;

            return digitos[..corte] + "-" + digitos[corte..];
        }

        // Valida todos los campos. Devuelve los errores por campo (vacío si está todo bien).
        // Claves: Nombre, Apellido, DNI, Telefono, Area, Calle, Numero, Piso, Depto, Localidad, Provincia, Tipo
        public static Dictionary<string, string> Validar(DatosCliente d)
        {
            var errores = new Dictionary<string, string>();

            ValidarNombre(errores, "Nombre", d.Nombre, "El nombre");
            ValidarNombre(errores, "Apellido", d.Apellido, "El apellido");
            Agregar(errores, "DNI", ErrorDni(d.DNI));

            ValidarTelefono(errores, d.Telefono);
            ValidarDireccion(errores, d.Direccion);

            if (d.TipoDeCliente != "Contado" && d.TipoDeCliente != "CuentaCorriente")
                errores["Tipo"] = "Elegí el tipo de cliente.";
            if (!Models.ListasPrecios.Todas.Contains(d.ListaPrecios))
                errores["Lista"] = "Elegí la lista de precios.";

            return errores;
        }

        private static void ValidarNombre(Dictionary<string, string> errores, string campo, string valor, string nombreCampo) =>
            Agregar(errores, campo, ErrorNombre(valor, nombreCampo));

        private static void Agregar(Dictionary<string, string> errores, string campo, string error)
        {
            if (error != null)
                errores[campo] = error;
        }

        // Reglas de nombre y DNI. Las usan los clientes y también las cuentas de usuario (ServicioVendedores).
        // Devuelven null si está bien, o el motivo del error.
        public static string ErrorNombre(string valor, string nombreCampo)
        {
            valor = TextoPantalla.Normalizar(valor);
            if (valor == "")
                return $"Ingresá {nombreCampo.ToLower()}.";
            if (valor.Any(char.IsDigit))
                return $"{nombreCampo} no puede tener números.";
            if (!SoloNombre.IsMatch(valor))
                return $"{nombreCampo} solo puede tener letras, espacios, ' y -.";
            if (valor.Length < 2 || valor.Length > 50)
                return $"{nombreCampo} debe tener entre 2 y 50 letras.";
            return null;
        }

        public static string ErrorDni(string dni)
        {
            dni = (dni ?? "").Trim();
            if (dni == "")
                return "Ingresá el DNI.";
            if (!dni.All(char.IsDigit))
                return "El DNI solo lleva números, sin puntos.";
            if (dni.Length < 7 || dni.Length > 8)
                return "El DNI tiene 7 u 8 números.";
            return null;
        }

        private static void ValidarTelefono(Dictionary<string, string> errores, Telefono t)
        {
            string area = (t.CodigoArea ?? "").Trim();
            string numero = SoloDigitos(t.Numero);

            if (area == "")
                errores["Area"] = "Ingresá el código de área (ej: 381, 11).";
            else if (!area.All(char.IsDigit))
                errores["Area"] = "El código de área solo lleva números.";
            else if (area.StartsWith("0"))
                errores["Area"] = "Escribí el código de área sin el 0 (ej: 381).";
            else if (area.Length < 2 || area.Length > 4)
                errores["Area"] = "El código de área tiene de 2 a 4 números.";

            int esperado = DigitosDelNumero(t);
            if (numero == "")
                errores["Telefono"] = "Ingresá el número de teléfono.";
            else if (numero.StartsWith("15") && numero.Length > esperado)
                errores["Telefono"] = "Escribí el número sin el 15 (para celulares se marca \"Celular\").";
            else if (!errores.ContainsKey("Area") && numero.Length != esperado)
                errores["Telefono"] = $"Con el código de área {area}, el número tiene que tener {esperado} dígitos.";
        }

        private static void ValidarDireccion(Dictionary<string, string> errores, Direccion dir)
        {
            string calle = TextoPantalla.Normalizar(dir.Calle);
            if (calle == "")
                errores["Calle"] = "Ingresá la calle.";
            else if (calle.Length < 2 || calle.Length > 60 || !SoloCalle.IsMatch(calle) || !calle.Any(char.IsLetter))
                errores["Calle"] = "La calle solo puede tener letras, números, espacios y puntos.";

            string numero = (dir.Numero ?? "").Trim();
            if (numero == "")
                errores["Numero"] = "Ingresá la altura.";
            else if (!numero.All(char.IsDigit) || numero.Length > 5 || numero == "0")
                errores["Numero"] = "La altura solo lleva números (hasta 5).";

            string piso = (dir.Piso ?? "").Trim();
            if (piso != "" && (!piso.All(char.IsDigit) || piso.Length > 3))
                errores["Piso"] = "El piso solo lleva números.";

            string depto = (dir.Depto ?? "").Trim();
            if (depto != "" && (!depto.All(char.IsLetterOrDigit) || depto.Length > 4))
                errores["Depto"] = "El depto lleva letras o números (ej: B, 4A).";

            string localidad = TextoPantalla.Normalizar(dir.Localidad);
            if (localidad == "")
                errores["Localidad"] = "Ingresá la localidad.";
            else if (localidad.Length < 2 || localidad.Length > 50 || !SoloLocalidad.IsMatch(localidad))
                errores["Localidad"] = "La localidad solo puede tener letras, espacios y puntos.";

            if (!Provincias.Contains(dir.Provincia))
                errores["Provincia"] = "Elegí la provincia.";
        }

        // Deja los datos prolijos para guardarlos: espacios de más, mayúsculas, solo dígitos donde corresponde
        public static void Normalizar(DatosCliente d)
        {
            d.Nombre = Capitalizar(d.Nombre);
            d.Apellido = Capitalizar(d.Apellido);
            d.DNI = (d.DNI ?? "").Trim();

            d.Telefono.CodigoArea = (d.Telefono.CodigoArea ?? "").Trim();
            d.Telefono.Numero = SoloDigitos(d.Telefono.Numero);

            d.Direccion.Calle = Capitalizar(d.Direccion.Calle);
            d.Direccion.Numero = (d.Direccion.Numero ?? "").Trim();
            d.Direccion.Piso = (d.Direccion.Piso ?? "").Trim();
            d.Direccion.Depto = (d.Direccion.Depto ?? "").Trim().ToUpper();
            d.Direccion.Localidad = Capitalizar(d.Direccion.Localidad);
        }
    }
}
