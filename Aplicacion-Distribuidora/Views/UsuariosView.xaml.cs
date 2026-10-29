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
    // Administración de cuentas (vendedores y administradores). Solo la ven los administradores.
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
                ["Rol"] = (CmbRol, ErrRol),
                ["Contrasena"] = (TxtContrasena, ErrContrasena)
            };

            CargarCuentas();
        }

        public void Actualizar() => CargarCuentas();

        private void CargarCuentas()
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    DgUsuarios.ItemsSource = db.Vendedores
                        .OrderByDescending(v => v.Activo)
                        .ThenBy(v => v.Usuario)
                        .ToList();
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
            Rol = (CmbRol.SelectedItem as ComboBoxItem)?.Tag as string ?? "",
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
            CmbRol.SelectedItem = CmbRol.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == vendedor.Rol);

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
            CmbRol.SelectedItem = null;
            MostrarErrores(new Dictionary<string, string>());
            TxtMensaje.Visibility = Visibility.Collapsed;

            _editandoId = null;
            TxtTituloFormulario.Text = "Nueva cuenta";
            TxtAyudaContrasena.Text = "Mínimo 6 caracteres. Se guarda cifrada: nadie puede verla, ni siquiera un administrador.";
            BtnGuardar.Content = "✔ Crear cuenta";
            BtnCancelar.Content = "Limpiar";
        }
    }
}
