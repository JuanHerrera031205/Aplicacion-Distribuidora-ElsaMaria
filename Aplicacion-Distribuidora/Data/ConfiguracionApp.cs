using System;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using MySqlConnector;

namespace Aplicacion_Distribuidora.Data
{
    // Datos que cambian de una PC a otra (servidor MySQL, usuario, contraseña, carpeta de copias).
    // Se leen de configuracion.json, que está junto al programa: así se pueden cambiar sin recompilar
    // y la contraseña no queda escrita en el código.
    public class ConfiguracionApp
    {
        public const string NombreArchivo = "configuracion.json";

        public string Servidor { get; set; } = "localhost";
        public int Puerto { get; set; } = 3306;
        public string Usuario { get; set; }
        public string Contrasena { get; set; } = "";
        public string BaseDeDatos { get; set; } = "DBDistribuidora";

        // Vacía: se usa la carpeta por defecto (ver ServicioCopias)
        public string CarpetaCopias { get; set; } = "";

        // Encabezado de los documentos impresos (comprobantes, hoja de reparto, caja)
        public string NombreNegocio { get; set; } = NombreNegocioPorDefecto;
        public string DireccionNegocio { get; set; } = "";
        public string TelefonoNegocio { get; set; } = "";

        public const string NombreNegocioPorDefecto = "Distribuidora Elsa María";

        public static string Ruta => Path.Combine(AppContext.BaseDirectory, NombreArchivo);

        private static readonly JsonSerializerOptions OpcionesJson = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,   // el archivo puede tener comentarios // explicativos
            AllowTrailingCommas = true
        };

        // Se lee una sola vez, la primera vez que se necesita
        private static readonly Lazy<ConfiguracionApp> Actual = new Lazy<ConfiguracionApp>(() => Leer(Ruta));

        public static ConfiguracionApp Cargada => Actual.Value;

        public static ConfiguracionApp Leer(string ruta)
        {
            if (!File.Exists(ruta))
                throw new ConfiguracionInvalidaException(
                    $"No se encontró el archivo de configuración \"{ruta}\". " +
                    "Copiá configuracion.ejemplo.json con el nombre configuracion.json y completá los datos de MySQL.");

            ConfiguracionApp configuracion;
            try
            {
                configuracion = JsonSerializer.Deserialize<ConfiguracionApp>(File.ReadAllText(ruta), OpcionesJson);
            }
            catch (JsonException ex)
            {
                throw new ConfiguracionInvalidaException(
                    $"El archivo de configuración \"{ruta}\" tiene un error de escritura (línea {ex.LineNumber + 1}). " +
                    "Revisá comillas, comas y llaves.", ex);
            }

            configuracion?.Validar(ruta);
            return configuracion ?? throw new ConfiguracionInvalidaException($"El archivo de configuración \"{ruta}\" está vacío.");
        }

        private void Validar(string ruta)
        {
            string problema =
                string.IsNullOrWhiteSpace(Servidor) ? "falta \"Servidor\"" :
                Puerto < 1 || Puerto > 65535 ? "\"Puerto\" tiene que ser un número entre 1 y 65535" :
                string.IsNullOrWhiteSpace(Usuario) ? "falta \"Usuario\"" :
                !Regex.IsMatch(BaseDeDatos ?? "", "^[A-Za-z0-9_]+$") ? "\"BaseDeDatos\" solo puede tener letras, números y _" :
                null;

            if (problema != null)
                throw new ConfiguracionInvalidaException($"En el archivo de configuración \"{ruta}\" {problema}.");
        }

        // Cadena de conexión a la base indicada (por defecto, la del programa).
        // Se arma con MySqlConnectionStringBuilder para que una contraseña con ; o comillas no la rompa.
        public string CadenaConexion(string baseDeDatos = null) => new MySqlConnectionStringBuilder
        {
            Server = Servidor,
            Port = (uint)Puerto,
            UserID = Usuario,
            Password = Contrasena ?? "",
            Database = baseDeDatos ?? BaseDeDatos
        }.ConnectionString;
    }

    // Falta el archivo de configuración o tiene datos inválidos. El mensaje ya está escrito para el usuario.
    public class ConfiguracionInvalidaException : Exception
    {
        public ConfiguracionInvalidaException(string mensaje, Exception interna = null) : base(mensaje, interna) { }
    }
}
