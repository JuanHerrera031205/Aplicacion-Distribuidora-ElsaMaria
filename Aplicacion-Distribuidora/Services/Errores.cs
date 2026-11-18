using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Aplicacion_Distribuidora.Data;
using MySqlConnector;

namespace Aplicacion_Distribuidora.Services
{
    // Errores inesperados: se guardan con todo el detalle en un archivo de registro (uno por día) y al usuario
    // se le muestra un mensaje que entienda. Así, si alguien avisa "me salió un error", se puede ver qué pasó.
    public static class Errores
    {
        public static string CarpetaRegistros { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Distribuidora Elsa María", "Registros");

        // Cuenta con la que se inició sesión, para anotarla junto a cada error
        public static string Usuario { get; set; }

        private static readonly object Candado = new object();

        public static string ArchivoDeHoy => Path.Combine(CarpetaRegistros, $"errores-{DateTime.Now:yyyy-MM-dd}.log");

        // Anota el error en el registro. Nunca falla: si no se puede escribir, el programa sigue igual.
        public static void Registrar(Exception ex, string contexto)
        {
            try
            {
                var texto = new StringBuilder()
                    .AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {contexto}" + (Usuario != null ? $" (usuario: {Usuario})" : ""))
                    .AppendLine(ex.ToString())
                    .AppendLine(new string('-', 80))
                    .ToString();

                lock (Candado)
                {
                    Directory.CreateDirectory(CarpetaRegistros);
                    File.AppendAllText(ArchivoDeHoy, texto, Encoding.UTF8);
                }
            }
            catch
            {
                // Sin registro: no hay a quién avisarle
            }
        }

        // Para los catch de las pantallas: registra el error y muestra el mensaje.
        // accion: lo que se estaba haciendo, en infinitivo ("cargar las compras", "guardar el pedido").
        public static void Mostrar(Exception ex, string accion)
        {
            Registrar(ex, $"Error al {accion}");
            MessageBox.Show(Mensaje(ex, accion), "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        // Mensaje para el usuario: los problemas de conexión se explican con palabras; el resto lleva el detalle
        public static string Mensaje(Exception ex, string accion)
        {
            string causa = Causa(ex);
            return causa != null
                ? $"No se pudo {accion}: {causa}"
                : $"No se pudo {accion}.\n\nDetalle: {ex.GetBaseException().Message}\n\n" +
                  $"El error quedó anotado en:\n{ArchivoDeHoy}";
        }

        // Explicación de los errores que se pueden resolver sin un programador (null si no es uno de ellos)
        public static string Causa(Exception ex)
        {
            var excepciones = Cadena(ex).ToList();

            var configuracion = excepciones.OfType<ConfiguracionInvalidaException>().FirstOrDefault();
            if (configuracion != null)
                return configuracion.Message;

            var mysql = excepciones.OfType<MySqlException>().FirstOrDefault();
            return mysql?.ErrorCode switch
            {
                MySqlErrorCode.UnableToConnectToHost =>
                    "no hay conexión con la base de datos. Revisá que el servidor MySQL esté encendido y volvé a intentar.",
                MySqlErrorCode.AccessDenied =>
                    $"MySQL rechazó el usuario o la contraseña. Revisalos en {ConfiguracionApp.NombreArchivo}.",
                MySqlErrorCode.UnknownDatabase =>
                    $"no existe la base de datos indicada en {ConfiguracionApp.NombreArchivo}.",
                _ => null
            };
        }

        public static bool EsDeConexion(Exception ex) => Causa(ex) != null;

        private static System.Collections.Generic.IEnumerable<Exception> Cadena(Exception ex)
        {
            for (var actual = ex; actual != null; actual = actual.InnerException)
            {
                yield return actual;
                if (actual is AggregateException agregada)
                    foreach (var interna in agregada.InnerExceptions.SelectMany(Cadena))
                        yield return interna;
            }
        }
    }
}
