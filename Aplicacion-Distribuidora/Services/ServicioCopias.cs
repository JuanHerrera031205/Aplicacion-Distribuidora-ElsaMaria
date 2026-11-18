using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Aplicacion_Distribuidora.Data;
using MySqlConnector;

namespace Aplicacion_Distribuidora.Services
{
    // Una copia de seguridad guardada en la carpeta de copias
    public class CopiaSeguridad
    {
        public string Ruta { get; set; }
        public DateTime Fecha { get; set; }
        public long Bytes { get; set; }

        public string Archivo => Path.GetFileName(Ruta);
        public string Tamano => Bytes < 1024 * 1024 ? $"{Bytes / 1024.0:0.#} KB" : $"{Bytes / (1024.0 * 1024):0.#} MB";
    }

    // La restauración falló a mitad de camino. CopiaPrevia tiene los datos de antes de empezar.
    public class RestauracionIncompletaException : Exception
    {
        public string CopiaPrevia { get; }

        public RestauracionIncompletaException(string copiaPrevia, Exception interna)
            : base("La restauración no se pudo terminar.", interna)
        {
            CopiaPrevia = copiaPrevia;
        }
    }

    // Copias de seguridad de toda la base: estructura y datos de todas las tablas, en un archivo .sql.
    // No necesita programas externos (mysqldump): todo se hace con la misma conexión del programa.
    // El archivo tiene una instrucción por línea, así al restaurar se ejecuta línea por línea.
    public static class ServicioCopias
    {
        // Primera línea de toda copia hecha por el programa: así no se restaura cualquier archivo .sql
        public const string Marca = "-- Copia de seguridad - Distribuidora Elsa María";
        public const string Extension = ".sql";
        // Después de estos días sin copia, el Inicio avisa al administrador
        public const int DiasParaAvisar = 7;

        private const int FilasPorInsert = 200;

        public static string CarpetaPorDefecto => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Distribuidora Elsa María", "Copias de seguridad");

        // Solo para las pruebas automáticas: si tiene valor, todas las copias van ahí (nunca a la carpeta de verdad)
        public static string CarpetaFija { get; set; }

        // La de configuracion.json o, si está vacía, la carpeta por defecto
        public static string Carpeta
        {
            get
            {
                if (!string.IsNullOrEmpty(CarpetaFija))
                    return CarpetaFija;
                string configurada = null;
                try { configurada = ConfiguracionApp.Cargada.CarpetaCopias; }
                catch (ConfiguracionInvalidaException) { }
                return string.IsNullOrWhiteSpace(configurada) ? CarpetaPorDefecto : configurada;
            }
        }

        // Hace una copia en la carpeta indicada (por defecto, la de copias) y devuelve la ruta del archivo
        public static string Crear(string carpeta = null, string sufijo = null)
        {
            carpeta ??= Carpeta;
            Directory.CreateDirectory(carpeta);

            string baseDeDatos = new MySqlConnectionStringBuilder(AppDbContext.CadenaConexion).Database;
            string nombre = $"copia-{baseDeDatos}-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}{sufijo}";

            // Nunca se pisa una copia existente (dos copias en el mismo segundo llevan -2, -3...)
            string ruta = Path.Combine(carpeta, nombre + Extension);
            for (int numero = 2; File.Exists(ruta); numero++)
                ruta = Path.Combine(carpeta, $"{nombre}-{numero}{Extension}");

            Exportar(ruta);
            return ruta;
        }

        // Escribe la copia en el archivo indicado. Se escribe primero en un archivo temporal:
        // si algo falla a mitad de camino, no queda una copia cortada con apariencia de buena.
        public static void Exportar(string ruta)
        {
            string temporal = ruta + ".tmp";
            try
            {
                using (var conexion = new MySqlConnection(AppDbContext.CadenaConexion))
                using (var archivo = new StreamWriter(temporal, false, new UTF8Encoding(false)))
                {
                    conexion.Open();
                    archivo.WriteLine(Marca);
                    archivo.WriteLine($"-- Base: {conexion.Database} - Fecha: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                    archivo.WriteLine("SET NAMES utf8mb4;");
                    archivo.WriteLine("SET FOREIGN_KEY_CHECKS=0;");

                    foreach (var tabla in Tablas(conexion))
                        ExportarTabla(conexion, tabla, archivo);

                    archivo.WriteLine("SET FOREIGN_KEY_CHECKS=1;");
                }
                File.Move(temporal, ruta, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporal))
                    File.Delete(temporal);
            }
        }

        // Reemplaza TODOS los datos de la base por los de la copia. Antes guarda una copia de los datos
        // actuales (devuelve su ruta), por si se eligió la copia equivocada.
        public static string Restaurar(string ruta, string carpetaCopiaPrevia = null)
        {
            if (!EsCopiaDelPrograma(ruta))
                throw new InvalidOperationException(
                    "El archivo elegido no es una copia de seguridad hecha por este programa.");

            string copiaPrevia = Crear(carpetaCopiaPrevia, "-antes-de-restaurar");

            try
            {
                using (var conexion = new MySqlConnection(AppDbContext.CadenaConexion))
                using (var archivo = new StreamReader(ruta, Encoding.UTF8))
                {
                    conexion.Open();
                    string linea;
                    while ((linea = archivo.ReadLine()) != null)
                    {
                        if (linea.Length == 0 || linea.StartsWith("--"))
                            continue;
                        using var comando = new MySqlCommand(linea, conexion) { CommandTimeout = 300 };
                        comando.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex)
            {
                // MySQL no puede deshacer cambios de estructura: la base pudo quedar a medias
                throw new RestauracionIncompletaException(copiaPrevia, ex);
            }
            return copiaPrevia;
        }

        public static bool EsCopiaDelPrograma(string ruta)
        {
            if (!File.Exists(ruta))
                return false;
            using var archivo = new StreamReader(ruta, Encoding.UTF8);
            return archivo.ReadLine() == Marca;
        }

        // Copias guardadas en la carpeta, la más nueva primero
        public static List<CopiaSeguridad> Listar(string carpeta = null)
        {
            carpeta ??= Carpeta;
            if (!Directory.Exists(carpeta))
                return new List<CopiaSeguridad>();

            return new DirectoryInfo(carpeta)
                .GetFiles("*" + Extension)
                .Select(f => new CopiaSeguridad { Ruta = f.FullName, Fecha = f.LastWriteTime, Bytes = f.Length })
                .OrderByDescending(c => c.Fecha)
                .ToList();
        }

        public static DateTime? UltimaCopia(string carpeta = null) =>
            Listar(carpeta).Select(c => (DateTime?)c.Fecha).FirstOrDefault();

        // ---------- Copias automáticas ----------
        // El programa hace solo una copia al cerrarse, y al iniciar sesión si pasó más de un día sin copias
        // (por si alguna vez se cerró de golpe). Se guardan las últimas CopiasAutomaticasAGuardar automáticas;
        // las que se hacen a mano desde "Copias de seguridad" no se borran nunca.

        public const string SufijoAutomatica = "-automatica";
        public const int CopiasAutomaticasAGuardar = 30;
        public const int HorasSinCopiaAlIniciar = 24;

        // Solo el programa de verdad hace copias automáticas (lo activa App al arrancar), nunca las pruebas
        public static bool AutomaticasActivadas { get; set; }

        public static bool EsAutomatica(CopiaSeguridad copia) =>
            Path.GetFileNameWithoutExtension(copia.Ruta).Contains(SufijoAutomatica);

        // Hace una copia automática y borra las automáticas más viejas. Devuelve la ruta, o null si no se hizo.
        // soloSiHaceFalta: solo si la última copia (de cualquier tipo) tiene más de HorasSinCopiaAlIniciar horas.
        // Nunca falla: si no se puede, lo anota en el registro de errores y el programa sigue.
        public static string CopiaAutomatica(bool soloSiHaceFalta, string carpeta = null, bool forzar = false)
        {
            if (!AutomaticasActivadas && !forzar)
                return null;
            try
            {
                if (soloSiHaceFalta && UltimaCopia(carpeta) is DateTime ultima
                    && DateTime.Now - ultima < TimeSpan.FromHours(HorasSinCopiaAlIniciar))
                    return null;

                string ruta = Crear(carpeta, SufijoAutomatica);
                BorrarAutomaticasViejas(carpeta);
                return ruta;
            }
            catch (Exception ex)
            {
                Errores.Registrar(ex, "Error al hacer la copia de seguridad automática");
                return null;
            }
        }

        public static void BorrarAutomaticasViejas(string carpeta = null)
        {
            foreach (var vieja in Listar(carpeta).Where(EsAutomatica).Skip(CopiasAutomaticasAGuardar))
                File.Delete(vieja.Ruta);
        }

        private static List<string> Tablas(MySqlConnection conexion)
        {
            var tablas = new List<string>();
            using var comando = new MySqlCommand("SHOW FULL TABLES WHERE Table_type = 'BASE TABLE'", conexion);
            using var lector = comando.ExecuteReader();
            while (lector.Read())
                tablas.Add(lector.GetString(0));
            return tablas;
        }

        private static void ExportarTabla(MySqlConnection conexion, string tabla, StreamWriter archivo)
        {
            string nombre = Identificador(tabla);

            string creacion;
            using (var comando = new MySqlCommand($"SHOW CREATE TABLE {nombre}", conexion))
            using (var lector = comando.ExecuteReader())
            {
                lector.Read();
                creacion = lector.GetString(1);
            }

            archivo.WriteLine($"-- Tabla {tabla}");
            archivo.WriteLine($"DROP TABLE IF EXISTS {nombre};");
            // En una sola línea (ver comentario de la clase)
            archivo.WriteLine(creacion.Replace("\r", " ").Replace("\n", " ") + ";");

            using (var comando = new MySqlCommand($"SELECT * FROM {nombre}", conexion))
            using (var lector = comando.ExecuteReader())
            {
                var filas = new List<string>();
                while (lector.Read())
                {
                    var valores = new string[lector.FieldCount];
                    for (int i = 0; i < lector.FieldCount; i++)
                        valores[i] = Valor(lector.GetValue(i));
                    filas.Add("(" + string.Join(",", valores) + ")");

                    if (filas.Count == FilasPorInsert)
                    {
                        archivo.WriteLine($"INSERT INTO {nombre} VALUES {string.Join(",", filas)};");
                        filas.Clear();
                    }
                }
                if (filas.Count > 0)
                    archivo.WriteLine($"INSERT INTO {nombre} VALUES {string.Join(",", filas)};");
            }
        }

        private static string Identificador(string nombre) => "`" + nombre.Replace("`", "``") + "`";

        // Un valor tal como se escribe en SQL. Los textos se escapan para que nunca tengan un salto de línea real.
        private static string Valor(object valor) => valor switch
        {
            null or DBNull => "NULL",
            bool b => b ? "1" : "0",
            DateTime d => $"'{d:yyyy-MM-dd HH:mm:ss.ffffff}'",
            DateOnly d => $"'{d:yyyy-MM-dd}'",
            TimeSpan t => $"'{(t < TimeSpan.Zero ? "-" : "")}{(int)Math.Abs(t.TotalHours)}:{t:mm\\:ss\\.ffffff}'",
            byte[] bytes => bytes.Length == 0 ? "''" : "0x" + Convert.ToHexString(bytes),
            double n => n.ToString("R", CultureInfo.InvariantCulture),
            float n => n.ToString("R", CultureInfo.InvariantCulture),
            IFormattable n when valor is decimal or int or long or short or byte or sbyte or uint or ulong or ushort =>
                n.ToString(null, CultureInfo.InvariantCulture),
            _ => Texto(Convert.ToString(valor, CultureInfo.InvariantCulture))
        };

        private static string Texto(string texto)
        {
            var sb = new StringBuilder("'");
            foreach (char c in texto)
            {
                sb.Append(c switch
                {
                    '\\' => "\\\\",
                    '\'' => "\\'",
                    '\0' => "\\0",
                    '\n' => "\\n",
                    '\r' => "\\r",
                    '\x1a' => "\\Z",
                    _ => c.ToString()
                });
            }
            return sb.Append('\'').ToString();
        }
    }
}
