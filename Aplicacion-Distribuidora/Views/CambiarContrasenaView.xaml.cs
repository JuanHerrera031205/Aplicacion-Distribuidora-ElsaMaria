using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    public partial class CambiarContrasenaView : UserControl, IVistaActualizable
    {
        private readonly Vendedor _cuenta;

        public CambiarContrasenaView(Vendedor cuenta)
        {
            InitializeComponent();
            _cuenta = cuenta;
            TxtCuenta.Text = $"Cuenta: {cuenta.Usuario}";
        }

        // No muestra datos de la base: al volver queda como estaba
        public void Actualizar() { }

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    ServicioVendedores.CambiarContrasena(db, _cuenta.Id, TxtActual.Password, TxtNueva.Password, TxtRepetida.Password);
                }

                TxtActual.Password = TxtNueva.Password = TxtRepetida.Password = "";
                MostrarMensaje("Contraseña cambiada. La próxima vez iniciá sesión con la nueva.", "#A8C08A");
            }
            catch (InvalidOperationException ex)
            {
                MostrarMensaje(ex.Message, "#CC8B7E");
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cambiar la contraseña");
            }
        }

        private void MostrarMensaje(string mensaje, string color)
        {
            TxtMensaje.Text = mensaje;
            TxtMensaje.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            TxtMensaje.Visibility = Visibility.Visible;
        }
    }
}
