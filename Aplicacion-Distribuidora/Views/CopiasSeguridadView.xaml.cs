using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aplicacion_Distribuidora.Services;
using Microsoft.Win32;

namespace Aplicacion_Distribuidora.Views
{
    // Copias de seguridad (solo administradores): hacer una copia, guardarla en otro lugar y restaurarla
    public partial class CopiasSeguridadView : UserControl, IVistaActualizable
    {
        // Congelados: así se pueden usar desde cualquier ventana (WPF no deja compartir entre hilos uno sin congelar)
        private static readonly Brush ColorBien = Congelado(Color.FromRgb(0x8F, 0xB3, 0xA6));
        private static readonly Brush ColorAviso = Congelado(Color.FromRgb(0xCC, 0x8B, 0x7E));
        private static readonly Brush ColorDetalle = Congelado(Color.FromRgb(0xA9, 0xA5, 0x9D));

        private static Brush Congelado(Color color)
        {
            var pincel = new SolidColorBrush(color);
            pincel.Freeze();
            return pincel;
        }

        // Después de restaurar se cierra la sesión: todas las pantallas tienen que volver a leer los datos
        public event Action RestauracionTerminada;

        public CopiasSeguridadView()
        {
            InitializeComponent();
            Cargar();
        }

        public void Actualizar() => Cargar();

        private void Cargar()
        {
            try
            {
                var copias = ServicioCopias.Listar();
                DgCopias.ItemsSource = copias;
                TxtSinCopias.Visibility = copias.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                TxtCarpeta.Text = ServicioCopias.Carpeta;

                if (copias.Count == 0)
                {
                    TxtUltimaCopia.Text = "Nunca";
                    TxtUltimaCopia.Foreground = ColorAviso;
                    TxtAviso.Text = "Todavía no se hizo ninguna copia de seguridad. Hacé una ahora.";
                    TxtAviso.Foreground = ColorAviso;
                    return;
                }

                var ultima = copias[0].Fecha;
                int dias = (DateTime.Today - ultima.Date).Days;
                bool vieja = dias >= ServicioCopias.DiasParaAvisar;
                TxtUltimaCopia.Text = ultima.ToString("dd/MM/yyyy HH:mm");
                TxtUltimaCopia.Foreground = vieja ? ColorAviso : ColorBien;
                TxtAviso.Text = dias == 0 ? "Hoy" : dias == 1 ? "Ayer" : $"Hace {dias} días" +
                    (vieja ? ": conviene hacer una copia nueva." : "");
                TxtAviso.Foreground = vieja ? ColorAviso : ColorDetalle;
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "leer la carpeta de copias");
            }
        }

        private void DgCopias_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            BtnRestaurar.IsEnabled = DgCopias.SelectedItem != null;

        private async void BtnHacerCopia_Click(object sender, RoutedEventArgs e)
        {
            string ruta = await EnSegundoPlano("Haciendo la copia…", () => ServicioCopias.Crear(), "hacer la copia de seguridad");
            if (ruta == null)
                return;

            Cargar();
            MostrarEstado($"Copia guardada: {Path.GetFileName(ruta)}");
        }

        // Para llevarse una copia fuera de la PC (pendrive, disco externo, carpeta en la nube)
        private async void BtnGuardarEn_Click(object sender, RoutedEventArgs e)
        {
            var dialogo = new SaveFileDialog
            {
                Title = "Guardar copia de seguridad",
                FileName = $"copia-{DateTime.Now:yyyy-MM-dd_HH-mm}{ServicioCopias.Extension}",
                Filter = $"Copia de seguridad (*{ServicioCopias.Extension})|*{ServicioCopias.Extension}",
                DefaultExt = ServicioCopias.Extension
            };
            if (dialogo.ShowDialog() != true)
                return;

            string ruta = dialogo.FileName;
            bool hecha = await EnSegundoPlano("Haciendo la copia…", () => { ServicioCopias.Exportar(ruta); return true; },
                "guardar la copia de seguridad");
            if (hecha)
                MostrarEstado($"Copia guardada en {ruta}");
        }

        private void BtnAbrirCarpeta_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(ServicioCopias.Carpeta);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{ServicioCopias.Carpeta}\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "abrir la carpeta de copias");
            }
        }

        private void BtnRestaurar_Click(object sender, RoutedEventArgs e)
        {
            if (DgCopias.SelectedItem is CopiaSeguridad copia)
                _ = Restaurar(copia.Ruta, copia.Fecha);
        }

        private void BtnRestaurarArchivo_Click(object sender, RoutedEventArgs e)
        {
            var dialogo = new OpenFileDialog
            {
                Title = "Elegir copia de seguridad para restaurar",
                Filter = $"Copia de seguridad (*{ServicioCopias.Extension})|*{ServicioCopias.Extension}",
                InitialDirectory = Directory.Exists(ServicioCopias.Carpeta) ? ServicioCopias.Carpeta : ""
            };
            if (dialogo.ShowDialog() == true)
                _ = Restaurar(dialogo.FileName, File.GetLastWriteTime(dialogo.FileName));
        }

        private async Task Restaurar(string ruta, DateTime fecha)
        {
            if (!ServicioCopias.EsCopiaDelPrograma(ruta))
            {
                MessageBox.Show("El archivo elegido no es una copia de seguridad hecha por este programa.",
                    "No se puede restaurar", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var respuesta = MessageBox.Show(
                $"Se van a reemplazar TODOS los datos actuales por los de la copia del {fecha:dd/MM/yyyy HH:mm}.\n\n" +
                "Lo que se haya cargado después de esa fecha se pierde (antes se guarda una copia de los datos actuales, " +
                "por si hace falta volver atrás).\n\nNadie más debería estar usando el programa mientras tanto.\n\n" +
                "¿Restaurar la copia?",
                "Restaurar copia de seguridad", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (respuesta != MessageBoxResult.Yes)
                return;

            string copiaPrevia = null;
            try
            {
                Habilitar(false, "Restaurando la copia… no cierres el programa.");
                copiaPrevia = await Task.Run(() => ServicioCopias.Restaurar(ruta));
            }
            catch (RestauracionIncompletaException ex)
            {
                Errores.Registrar(ex, "Error al restaurar una copia de seguridad");
                MessageBox.Show(
                    $"La restauración no se pudo terminar y los datos pueden haber quedado incompletos.\n\n" +
                    $"Detalle: {ex.GetBaseException().Message}\n\n" +
                    $"Los datos de antes de restaurar están en:\n{ex.CopiaPrevia}\n\n" +
                    "Podés restaurar ese archivo para volver a como estaba.",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Habilitar(true, "");
                Cargar();
                return;
            }
            catch (Exception ex)
            {
                // Falló antes de tocar la base (por ejemplo, al hacer la copia previa): los datos no cambiaron
                Habilitar(true, "");
                Errores.Mostrar(ex, "restaurar la copia de seguridad (los datos no se modificaron)");
                return;
            }

            MessageBox.Show(
                $"La copia se restauró correctamente.\n\nLos datos de antes de restaurar quedaron en:\n{copiaPrevia}\n\n" +
                "Se va a cerrar la sesión para que todas las pantallas lean los datos restaurados.",
                "Copia restaurada", MessageBoxButton.OK, MessageBoxImage.Information);
            RestauracionTerminada?.Invoke();
        }

        // Hace la tarea sin congelar la ventana. Si falla, avisa y devuelve el valor por defecto.
        private async Task<T> EnSegundoPlano<T>(string mensaje, Func<T> tarea, string accion)
        {
            Habilitar(false, mensaje);
            try
            {
                var resultado = await Task.Run(tarea);
                Habilitar(true, "");
                return resultado;
            }
            catch (Exception ex)
            {
                Habilitar(true, "");
                Errores.Mostrar(ex, accion);
                return default;
            }
        }

        private void Habilitar(bool habilitar, string mensaje)
        {
            BtnHacerCopia.IsEnabled = habilitar;
            BtnGuardarEn.IsEnabled = habilitar;
            BtnRestaurarArchivo.IsEnabled = habilitar;
            BtnRestaurar.IsEnabled = habilitar && DgCopias.SelectedItem != null;
            MostrarEstado(mensaje);
        }

        private void MostrarEstado(string mensaje) => TxtEstado.Text = mensaje;
    }
}
