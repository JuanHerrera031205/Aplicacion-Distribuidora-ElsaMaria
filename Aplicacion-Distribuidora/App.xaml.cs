using System.Configuration;
using System.Data;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        // Atributos de DWM (Windows) para pintar la barra de título de la ventana
        private const int DwmaModoOscuro = 20;
        private const int DwmaColorBorde = 34;
        private const int DwmaColorBarra = 35;
        private const int DwmaColorTexto = 36;

        // Colores en formato 0x00BBGGRR: barra igual al encabezado del programa (#30343A), texto #CFCAC1
        private const int ColorBarra = 0x003A3430;
        private const int ColorTexto = 0x00C1CACF;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int atributo, ref int valor, int tamaño);

        // true si se está ejecutando el programa (y no, por ejemplo, las pruebas automáticas, que también crean App)
        public static bool EsElPrograma =>
            System.Reflection.Assembly.GetEntryAssembly() == typeof(App).Assembly;

        protected override void OnStartup(StartupEventArgs e)
        {
            // Importes, fechas y números como en Argentina en todas las pantallas (ver Cultura)
            Cultura.Aplicar();

            // Dentro de las pruebas WPF puede llegar a llamar a OnStartup: ahí no se activan las copias
            // automáticas (irían a la carpeta de copias de verdad) ni el resto del arranque del programa
            if (!EsElPrograma)
            {
                base.OnStartup(e);
                return;
            }

            // La barra de título de Windows es blanca y choca con el fondo oscuro:
            // se oscurece en todas las ventanas apenas se cargan
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((sender, _) => OscurecerBarraTitulo((Window)sender)));

            // Errores que ninguna pantalla atrapó: se anotan y, si se puede, el programa sigue abierto
            DispatcherUnhandledException += ErrorEnPantalla;
            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
                Errores.Registrar((Exception)args.ExceptionObject, "Error inesperado: el programa se cerró");
            TaskScheduler.UnobservedTaskException += (s, args) =>
            {
                Errores.Registrar(args.Exception, "Error inesperado en una tarea en segundo plano");
                args.SetObserved();
            };

            // Copias de seguridad automáticas (ver ServicioCopias): solo en el programa, nunca en las pruebas
            ServicioCopias.AutomaticasActivadas = true;

            base.OnStartup(e);
        }

        // Cuándo fue el último error sin atrapar y cuántos hubo seguidos, para no quedar en un bucle de mensajes
        private DateTime _ultimoError = DateTime.MinValue;
        private int _erroresSeguidos;

        private void ErrorEnPantalla(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Errores.Registrar(e.Exception, "Error inesperado");
            e.Handled = true;

            _erroresSeguidos = DateTime.Now - _ultimoError < TimeSpan.FromSeconds(10) ? _erroresSeguidos + 1 : 1;
            _ultimoError = DateTime.Now;

            // Si el mismo problema se repite una y otra vez, seguir abierto no sirve: se cierra avisando
            if (_erroresSeguidos >= 3)
            {
                MessageBox.Show("El programa encontró varios errores seguidos y se va a cerrar. " +
                                $"Volvé a abrirlo. El detalle quedó anotado en:\n{Errores.ArchivoDeHoy}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            string causa = Errores.Causa(e.Exception);
            MessageBox.Show(causa != null
                    ? $"Ocurrió un problema: {causa}"
                    : "Ocurrió un error inesperado. Si estabas guardando algo, revisá que se haya guardado.\n\n" +
                      $"Detalle: {e.Exception.GetBaseException().Message}\n\nEl error quedó anotado en:\n{Errores.ArchivoDeHoy}",
                "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private static void OscurecerBarraTitulo(Window ventana)
        {
            var hwnd = new WindowInteropHelper(ventana).Handle;
            if (hwnd == IntPtr.Zero) return;

            // Modo oscuro: botones de minimizar/maximizar/cerrar claros (Windows 10 y 11)
            int activado = 1;
            DwmSetWindowAttribute(hwnd, DwmaModoOscuro, ref activado, sizeof(int));

            // Colores exactos de la barra (solo Windows 11; en Windows 10 se ignoran)
            int barra = ColorBarra, texto = ColorTexto;
            DwmSetWindowAttribute(hwnd, DwmaColorBarra, ref barra, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmaColorBorde, ref barra, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmaColorTexto, ref texto, sizeof(int));
        }
    }

}
