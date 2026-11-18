using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Cuentas de las personas que usan el programa (todas ven todo).
    public partial class UsuariosView : UserControl, IVistaActualizable
    {
        // Quien está usando el programa: no puede darse de baja a sí mismo
        private readonly Vendedor _usuarioActual;

        // Cuenta que se está modificando; null si se está creando una nueva
        private int? _editandoId;

        private Dictionary<string, (Control Campo, TextBlock Error)> _campos;

        public UsuariosView(Vendedor usuarioActual)
        {
            InitializeComponent();
            _usuarioActual = usuarioActual;

            _campos = new Dictionary<string, (Control, TextBlock)>
            {
                ["Nombre"] = (TxtNombre, ErrNombre),
                ["Apellido"] = (TxtApellido, ErrApellido),
                ["DNI"] = (TxtDNI, ErrDNI),
                ["Usuario"] = (TxtUsuario, ErrUsuario),
                ["Contrasena"] = (TxtContrasena, ErrContrasena)
            };

            MostrarTitulosDeMiCuenta();
            CargarCuentas();
        }

        public void Actualizar() => CargarCuentas();

        private void MostrarTitulosDeMiCuenta()
        {
            TxtTituloUsuario.Text = $"👤 Cambiar mi nombre de usuario (ahora: {_usuarioActual.Usuario})";
            TxtTituloContrasena.Text = $"🔑 Cambiar mi contraseña (cuenta {_usuarioActual.Usuario})";
        }

        // La cuenta con la que se inició sesión cambió de usuario: se actualiza lo que lo muestra
        private void UsuarioActualCambiado(string usuario)
        {
            _usuarioActual.Usuario = usuario;
            Errores.Usuario = usuario;
            MostrarTitulosDeMiCuenta();
        }

        // Cada uno cambia el usuario de su propia cuenta, confirmando con su contraseña
        private void BtnCambiarUsuario_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string usuario;
                using (var db = new AppDbContext())
                    usuario = ServicioVendedores.CambiarUsuario(db, _usuarioActual.Id, TxtUsuarioNuevo.Text, TxtContrasenaUsuario.Password);

                TxtUsuarioNuevo.Text = "";
                TxtContrasenaUsuario.Password = "";
                UsuarioActualCambiado(usuario);
                MostrarMensajeUsuario($"Listo: tu usuario ahora es \"{usuario}\". La próxima vez iniciá sesión con ese.", "#A8C08A");
                CargarCuentas();
            }
            catch (InvalidOperationException ex)
            {
                MostrarMensajeUsuario(ex.Message, "#CC8B7E");
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cambiar el usuario");
            }
        }

        private void MostrarMensajeUsuario(string mensaje, string color)
        {
            TxtMensajeUsuario.Text = mensaje;
            TxtMensajeUsuario.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            TxtMensajeUsuario.Visibility = Visibility.Visible;
        }

        // Cada uno cambia la contraseña de su propia cuenta, sabiendo la actual
        private void BtnCambiarContrasena_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                using (var db = new AppDbContext())
                    ServicioVendedores.CambiarContrasena(db, _usuarioActual.Id, TxtActual.Password, TxtNueva.Password, TxtRepetida.Password);

                TxtActual.Password = TxtNueva.Password = TxtRepetida.Password = "";
                MostrarMensajeContrasena("Contraseña cambiada. La próxima vez iniciá sesión con la nueva.", "#A8C08A");
            }
            catch (InvalidOperationException ex)
            {
                MostrarMensajeContrasena(ex.Message, "#CC8B7E");
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cambiar la contraseña");
            }
        }

        private void MostrarMensajeContrasena(string mensaje, string color)
        {
            TxtMensajeContrasena.Text = mensaje;
            TxtMensajeContrasena.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            TxtMensajeContrasena.Visibility = Visibility.Visible;
        }

        private void CargarCuentas()
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    DgUsuarios.ItemsSource = ServicioVendedores.Cuentas(db);
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar las cuentas");
            }
        }

        private DatosVendedor LeerFormulario() => new DatosVendedor
        {
            Nombre = TxtNombre.Text,
            Apellido = TxtApellido.Text,
            DNI = TxtDNI.Text,
            Usuario = TxtUsuario.Text,
            Contrasena = TxtContrasena.Password,
            ContrasenaRepetida = TxtContrasenaRepetida.Password
        };

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            MostrarErrores(new Dictionary<string, string>());
            var datos = LeerFormulario();

            try
            {
                using (var db = new AppDbContext())
                {
                    if (_editandoId is int id)
                    {
                        ServicioVendedores.Modificar(db, id, datos);
                        if (id == _usuarioActual.Id)
                            UsuarioActualCambiado(datos.Usuario.Trim());
                        MessageBox.Show("Cuenta modificada correctamente.", "Éxito",
                            MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        var nueva = ServicioVendedores.Registrar(db, datos);
                        MessageBox.Show($"Cuenta \"{nueva.Usuario}\" creada correctamente. Ya puede iniciar sesión.", "Éxito",
                            MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }

                LimpiarCampos();
                CargarCuentas();
            }
            catch (DatosVendedorInvalidos ex)
            {
                MostrarErrores(ex.Errores);
                MostrarMensaje("Revisá los campos marcados en rojo.", "#CC8B7E");
            }
            catch (InvalidOperationException ex)
            {
                MostrarMensaje(ex.Message, "#CC8B7E");
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "guardar la cuenta");
            }
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e)
        {
            LimpiarCampos();
        }

        private void BtnModificar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is not Vendedor vendedor)
                return;

            LimpiarCampos();
            _editandoId = vendedor.Id;
            TxtNombre.Text = vendedor.Nombre;
            TxtApellido.Text = vendedor.Apellido;
            TxtDNI.Text = vendedor.DNI;
            TxtUsuario.Text = vendedor.Usuario;

            TxtTituloFormulario.Text = $"Modificar cuenta: {vendedor.Usuario}";
            TxtAyudaContrasena.Text = "Dejala vacía para no cambiarla. Si se escribe una nueva, mínimo 6 caracteres.";
            BtnGuardar.Content = "✔ Guardar cambios";
            BtnCancelar.Content = "Cancelar";
            TxtNombre.Focus();
        }

        private void BtnDarDeBaja_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is not Vendedor vendedor)
                return;

            var respuesta = MessageBox.Show(
                $"¿Dar de baja la cuenta \"{vendedor.Usuario}\" ({vendedor.NombreCompleto})?\n\n" +
                "No va a poder iniciar sesión. Sus pedidos se conservan, y la cuenta se puede reactivar.",
                "Dar de baja cuenta", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (respuesta != MessageBoxResult.Yes)
                return;

            EjecutarAccion(db => ServicioVendedores.DarDeBaja(db, vendedor.Id, _usuarioActual.Id));
            if (_editandoId == vendedor.Id)
                LimpiarCampos();
        }

        private void BtnReactivar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is Vendedor vendedor)
                EjecutarAccion(db => ServicioVendedores.Reactivar(db, vendedor.Id));
        }

        private void EjecutarAccion(Action<AppDbContext> accion)
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    accion(db);
                }
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "actualizar la cuenta");
            }

            CargarCuentas();
        }

        private void MostrarErrores(Dictionary<string, string> errores)
        {
            foreach (var (clave, (campo, mensaje)) in _campos)
            {
                errores.TryGetValue(clave, out var error);
                mensaje.Text = error ?? "";
                mensaje.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
                if (error == null)
                    campo.ClearValue(Control.BorderBrushProperty);
                else
                    campo.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CC8B7E"));
            }
        }

        private void MostrarMensaje(string mensaje, string color)
        {
            TxtMensaje.Text = mensaje;
            TxtMensaje.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            TxtMensaje.Visibility = Visibility.Visible;
        }

        private void LimpiarCampos()
        {
            foreach (var campo in new[] { TxtNombre, TxtApellido, TxtDNI, TxtUsuario })
                campo.Text = "";
            TxtContrasena.Password = "";
            TxtContrasenaRepetida.Password = "";
            MostrarErrores(new Dictionary<string, string>());
            TxtMensaje.Visibility = Visibility.Collapsed;

            _editandoId = null;
            TxtTituloFormulario.Text = "Nueva cuenta";
            TxtAyudaContrasena.Text = "Mínimo 6 caracteres. Se guarda cifrada: nadie puede verla.";
            BtnGuardar.Content = "✔ Crear cuenta";
            BtnCancelar.Content = "Limpiar";
        }
    }
}
