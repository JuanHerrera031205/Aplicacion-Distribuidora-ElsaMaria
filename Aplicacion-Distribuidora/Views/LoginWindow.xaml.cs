using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Views
{
    public partial class LoginWindow : Window
    {
        // Preparación de la base de datos que arranca apenas se abre la ventana
        private readonly Task _precalentado;

        public LoginWindow()
        {
            InitializeComponent();
            EscalaPantalla.AjustarDialogo(this);

            // La primera consulta del programa tarda más de un segundo: Entity Framework arma su modelo
            // y prepara la consulta. Se hace ahora, en segundo plano, mientras el usuario escribe,
            // así al presionar "Ingresar" la respuesta es inmediata.
            _precalentado = Task.Run(() =>
            {
                try
                {
                    using var db = new AppDbContext();
                    ServicioVendedores.Autenticar(db, "", "");
                }
                catch
                {
                    // Si falla (por ejemplo, MySQL apagado), el error se informa al intentar ingresar
                }
            });
        }

        private async void BtnIngresar_Click(object sender, RoutedEventArgs e)
        {
            string usuario = TxtUsuario.Text.Trim();
            // La contraseña no se recorta: un espacio al principio o al final es parte de ella
            string contrasena = TxtContrasena.Password;

            if (string.IsNullOrEmpty(usuario) || string.IsNullOrEmpty(contrasena))
            {
                TxtError.Text = "Completá el usuario y la contraseña.";
                TxtError.Visibility = Visibility.Visible;
                return;
            }

            // Mientras se verifica, la ventana sigue respondiendo y no se puede apretar dos veces
            BtnIngresar.IsEnabled = false;
            BtnIngresar.Content = "Verificando...";
            TxtError.Visibility = Visibility.Collapsed;

            Vendedor vendedor;
            List<string> cambiosPendientes;
            try
            {
                await _precalentado;
                (vendedor, cambiosPendientes) = await Task.Run(() =>
                {
                    using var db = new AppDbContext();
                    return (ServicioVendedores.Autenticar(db, usuario, contrasena), AppDbContext.CambiosPendientes(db));
                });
            }
            catch (InvalidOperationException ex)
            {
                // Cuenta dada de baja
                TxtError.Text = ex.Message;
                TxtError.Visibility = Visibility.Visible;
                RestaurarBoton();
                return;
            }
            catch (Exception ex)
            {
                Errores.Registrar(ex, "Error al iniciar sesión");
                TxtError.Text = Errores.Causa(ex) is string causa
                    ? $"No se pudo ingresar: {causa}"
                    : $"No se pudo conectar con la base de datos: {ex.GetBaseException().Message}";
                TxtError.Visibility = Visibility.Visible;
                RestaurarBoton();
                return;
            }

            if (vendedor == null)
            {
                TxtError.Text = "Usuario o contraseña incorrectos.";
                TxtError.Visibility = Visibility.Visible;
                RestaurarBoton();
                return;
            }

            // Con la base desactualizada cada pantalla fallaría al abrirse. Se ofrece actualizarla en el momento
            // (antes se hace una copia de seguridad); si no se quiere, no se entra.
            if (cambiosPendientes.Count > 0 && !await ActualizarBase(cambiosPendientes))
            {
                RestaurarBoton();
                return;
            }

            // Login exitoso: cartel de bienvenida por 2 segundos y después la ventana principal.
            // El cartel se muestra antes de cerrar el login para que el programa no se cierre
            // al quedarse sin ventanas abiertas.
            var bienvenida = new BienvenidaWindow(vendedor, () => new MainWindow(vendedor).Show());
            bienvenida.Show();
            this.Close();
        }

        // Pregunta si se actualiza la base y la actualiza. Devuelve true si quedó al día.
        private async Task<bool> ActualizarBase(List<string> cambiosPendientes)
        {
            var respuesta = MessageBox.Show(
                "Esta versión del programa necesita actualizar la base de datos " +
                $"({string.Join(", ", cambiosPendientes)}).\n\n" +
                "Antes de actualizar se hace una copia de seguridad, así no se pierde nada. Tarda unos segundos.\n\n" +
                "¿Actualizar ahora?",
                "Actualizar la base de datos", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
            if (respuesta != MessageBoxResult.Yes)
            {
                TxtError.Text = "La base de datos no está actualizada para esta versión del programa. " +
                                "Para entrar hay que actualizarla.";
                TxtError.Visibility = Visibility.Visible;
                return false;
            }

            BtnIngresar.Content = "Actualizando...";
            try
            {
                string copia = await Task.Run(() =>
                {
                    string ruta = ServicioCopias.Crear(null, "-antes-de-actualizar");
                    using var db = new AppDbContext();
                    db.Database.Migrate();
                    return ruta;
                });
                MessageBox.Show($"Base de datos actualizada.\n\nCopia de los datos de antes:\n{copia}",
                    "Actualizar la base de datos", MessageBoxButton.OK, MessageBoxImage.Information);
                return true;
            }
            catch (Exception ex)
            {
                Errores.Registrar(ex, "Error al actualizar la base de datos");
                TxtError.Text = "No se pudo actualizar la base de datos: " + (Errores.Causa(ex) ?? ex.GetBaseException().Message) +
                                " Los datos de antes están en la última copia de \"Copias de seguridad\". " +
                                "También se puede actualizar con Instalacion\\instalar-base.bat.";
                TxtError.Visibility = Visibility.Visible;
                return false;
            }
        }

        private void RestaurarBoton()
        {
            BtnIngresar.IsEnabled = true;
            BtnIngresar.Content = "Ingresar";
        }
    }
}
