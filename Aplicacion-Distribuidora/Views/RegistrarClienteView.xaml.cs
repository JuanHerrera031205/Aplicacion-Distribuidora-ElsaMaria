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
    // Formulario para registrar un cliente nuevo o modificar uno (desde la lista de Clientes)
    public partial class RegistrarClienteView : UserControl, IVistaActualizable
    {
        // Id del cliente que se está modificando; null si se está registrando uno nuevo
        private int? _clienteEditandoId;

        // Cada campo del formulario con el texto donde se muestra su error (clave: la de ValidacionCliente.Validar)
        private Dictionary<string, (Control Campo, TextBlock Error)> _campos;

        // Evita que al poner el guion en el número de teléfono se vuelva a formatear en cadena
        private bool _formateandoTelefono;

        // Se terminó de modificar un cliente (se guardó o se canceló): la ventana principal vuelve a la lista
        public event Action ModificacionTerminada;

        public RegistrarClienteView()
        {
            InitializeComponent();
            PrepararFormulario();
        }

        // El formulario no muestra datos de la base: al volver a la pantalla queda tal como estaba
        public void Actualizar() { }

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            var datos = LeerFormulario();

            try
            {
                using (var db = new AppDbContext())
                {
                    // Primero se controlan los datos (cada error se marca en su campo); recién con todo bien
                    // se muestra el resumen para confirmar
                    var errores = ServicioClientes.Validar(db, datos, _clienteEditandoId);
                    if (errores.Count > 0)
                        throw new DatosClienteInvalidos(errores);
                    ValidacionCliente.Normalizar(datos);
                    if (!ConfirmarCliente(datos))
                        return;

                    if (_clienteEditandoId is int clienteId)
                    {
                        ServicioClientes.Modificar(db, clienteId, datos);
                        MessageBox.Show("Datos del cliente modificados correctamente.", "Éxito",
                            MessageBoxButton.OK, MessageBoxImage.Information);
                        LimpiarCampos();
                        ModificacionTerminada?.Invoke();
                        return;
                    }
                    else
                    {
                        bool estabaDeBaja = ServicioClientes.BuscarDadoDeBaja(db, datos.DNI) != null;
                        ServicioClientes.Registrar(db, datos);
                        MessageBox.Show(estabaDeBaja
                                ? "Ese DNI era de un cliente dado de baja: se volvió a activar con estos datos " +
                                  "y conserva su historial de pedidos."
                                : "Cliente registrado correctamente.",
                            "Éxito", MessageBoxButton.OK, MessageBoxImage.Information);
                    }

                    LimpiarCampos();
                }
            }
            catch (DatosClienteInvalidos ex)
            {
                // El servicio validó los datos (una sola vez) y devuelve el error de cada campo
                MostrarErrores(ex.Errores);
                MostrarMensaje("Revisá los campos marcados en rojo.", "#CC8B7E");
            }
            catch (InvalidOperationException ex)
            {
                MostrarMensaje(ex.Message, "#CC8B7E");
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "guardar el cliente");
            }
        }

        private bool ConfirmarCliente(DatosCliente datos) =>
            new Confirmacion(_clienteEditandoId == null ? "Registrar cliente" : "Guardar cambios del cliente")
                .Dato("Cliente", $"{datos.Nombre} {datos.Apellido}")
                .Dato("DNI", datos.DNI)
                .Dato("Teléfono", datos.Telefono.ToString())
                .Dato("Dirección", datos.Direccion.ToString())
                .Dato("Tipo de cliente", TextoPantalla.Mostrar(datos.TipoDeCliente))
                .Dato("Lista de precios", datos.ListaPrecios)
                .Boton(_clienteEditandoId == null ? "✔ Registrar cliente" : "✔ Guardar cambios")
                .Pedir(this);

        private void BtnCancelar_Click(object sender, RoutedEventArgs e)
        {
            // Si se estaba modificando, "Cancelar" vuelve a la lista de clientes sin guardar
            bool modificando = _clienteEditandoId != null;
            LimpiarCampos();
            if (modificando)
                ModificacionTerminada?.Invoke();
        }

        // ---------- Formulario ----------

        // Arma la lista de campos con su mensaje de error y les conecta la validación
        private void PrepararFormulario()
        {
            _campos = new Dictionary<string, (Control Campo, TextBlock Error)>
            {
                ["Nombre"] = (TxtNombre, ErrNombre),
                ["Apellido"] = (TxtApellido, ErrApellido),
                ["DNI"] = (TxtDNI, ErrDNI),
                ["Area"] = (TxtArea, ErrArea),
                ["Telefono"] = (TxtTelNumero, ErrTelefono),
                ["Calle"] = (TxtCalle, ErrCalle),
                ["Numero"] = (TxtAltura, ErrNumero),
                ["Piso"] = (TxtPiso, ErrPiso),
                ["Depto"] = (TxtDepto, ErrDepto),
                ["Localidad"] = (TxtLocalidad, ErrLocalidad),
                ["Provincia"] = (CmbProvincia, ErrProvincia),
                ["Tipo"] = (CmbFormaPago, ErrTipo),
                ["Lista"] = (CmbListaPrecios, ErrLista)
            };

            CmbProvincia.ItemsSource = ValidacionCliente.Provincias;

            foreach (var (clave, (campo, _)) in _campos)
            {
                // Al corregir un campo se borra su error
                if (campo is TextBox texto)
                {
                    texto.TextChanged += (s, e) => MostrarError(clave, null);
                    // Al salir de un campo con algo escrito, se avisa enseguida si está mal
                    texto.LostFocus += (s, e) => ValidarAlSalir(clave, texto.Text);
                }
                else if (campo is ComboBox combo)
                {
                    combo.SelectionChanged += (s, e) => MostrarError(clave, null);
                }
            }

            ActualizarTelefono();
        }

        private DatosCliente LeerFormulario() => new DatosCliente
        {
            Nombre = TxtNombre.Text,
            Apellido = TxtApellido.Text,
            DNI = TxtDNI.Text,
            Telefono = LeerTelefono(),
            Direccion = new Direccion
            {
                Calle = TxtCalle.Text,
                Numero = TxtAltura.Text,
                Piso = TxtPiso.Text,
                Depto = TxtDepto.Text,
                Localidad = TxtLocalidad.Text,
                Provincia = CmbProvincia.SelectedItem as string ?? ""
            },
            TipoDeCliente = (CmbFormaPago.SelectedItem as ComboBoxItem)?.Tag as string ?? "",
            ListaPrecios = (CmbListaPrecios.SelectedItem as ComboBoxItem)?.Tag as string ?? ""
        };

        private Telefono LeerTelefono() => new Telefono
        {
            Celular = ChkCelular.IsChecked == true,
            CodigoArea = TxtArea.Text,
            Numero = TxtTelNumero.Text
        };

        private void ValidarAlSalir(string clave, string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return;   // los campos vacíos se avisan recién al guardar

            ValidacionCliente.Validar(LeerFormulario()).TryGetValue(clave, out var error);
            MostrarError(clave, error);
        }

        private void MostrarErrores(Dictionary<string, string> errores)
        {
            foreach (var clave in _campos.Keys)
                MostrarError(clave, errores.TryGetValue(clave, out var error) ? error : null);
        }

        // Muestra (o borra, si error es null) el mensaje debajo del campo y le pone el borde rojo
        private void MostrarError(string clave, string error)
        {
            var (campo, mensaje) = _campos[clave];
            mensaje.Text = error ?? "";
            mensaje.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;

            if (error == null)
                campo.ClearValue(Control.BorderBrushProperty);
            else
                campo.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CC8B7E"));
        }

        // ---------- Teléfono ----------

        // Al cambiar celular o código de área: el guion del número se acomoda al largo que corresponde
        private void Telefono_Cambio(object sender, RoutedEventArgs e)
        {
            if (_campos == null)
                return;   // todavía se está armando la pantalla

            FormatearNumeroTelefono();
            ActualizarTelefono();
        }

        private void TxtTelNumero_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formateandoTelefono || _campos == null)
                return;

            FormatearNumeroTelefono();
            ActualizarTelefono();
        }

        // Vuelve a escribir el número con el guion en su lugar, sin mover el cursor de donde estaba
        private void FormatearNumeroTelefono()
        {
            string texto = TxtTelNumero.Text;
            string digitos = ValidacionCliente.SoloDigitos(texto);
            if (digitos.Length > 12)
                digitos = digitos[..12];

            string formateado = ValidacionCliente.FormatearNumero(digitos, LeerTelefono());
            if (formateado == texto)
                return;

            int digitosAntesDelCursor = ValidacionCliente.SoloDigitos(texto[..Math.Min(TxtTelNumero.CaretIndex, texto.Length)]).Length;

            _formateandoTelefono = true;
            TxtTelNumero.Text = formateado;
            _formateandoTelefono = false;

            int cursor = 0, contados = 0;
            while (cursor < formateado.Length && contados < digitosAntesDelCursor)
            {
                if (char.IsDigit(formateado[cursor]))
                    contados++;
                cursor++;
            }
            TxtTelNumero.CaretIndex = cursor;
        }

        // Muestra cómo va a quedar guardado el teléfono completo
        private void ActualizarTelefono()
        {
            var telefono = LeerTelefono();
            TxtVistaTelefono.Text = ValidacionCliente.SoloDigitos(telefono.Numero) == ""
                ? ""
                : $"Se guardará como: {telefono}";
        }

        // ---------- Modificar ----------

        // Carga los datos del cliente en el formulario para modificarlos (se llama desde la lista de Clientes)
        public void CargarParaModificar(Cliente cliente)
        {
            LimpiarCampos();
            _clienteEditandoId = cliente.Id;
            TxtNombre.Text = cliente.Nombre;
            TxtApellido.Text = cliente.Apellido;
            TxtDNI.Text = cliente.DNI;

            var telefono = Telefono.Leer(cliente.Telefono);
            ChkCelular.IsChecked = telefono.Celular;
            TxtArea.Text = telefono.CodigoArea;
            TxtTelNumero.Text = telefono.Numero;

            var direccion = Direccion.Leer(cliente.Direccion);
            TxtCalle.Text = direccion.Calle;
            TxtAltura.Text = direccion.Numero;
            TxtPiso.Text = direccion.Piso;
            TxtDepto.Text = direccion.Depto;
            TxtLocalidad.Text = direccion.Localidad;
            CmbProvincia.SelectedItem = ValidacionCliente.Provincias.Contains(direccion.Provincia) ? direccion.Provincia : null;

            CmbFormaPago.SelectedItem = CmbFormaPago.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(i => (string)i.Tag == cliente.FormaDePago);
            CmbListaPrecios.SelectedItem = CmbListaPrecios.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(i => (string)i.Tag == cliente.ListaPrecios) ?? CmbListaPrecios.Items[0];

            TxtTituloFormulario.Text = $"Modificar cliente: {cliente.Nombre} {cliente.Apellido}";
            BtnGuardar.Content = "✔ Guardar cambios";
            BtnCancelar.Content = "Cancelar";

            // Clientes cargados antes de estas validaciones pueden tener datos incompletos: se marcan
            var errores = ValidacionCliente.Validar(LeerFormulario());
            MostrarErrores(errores);
            if (errores.Count > 0)
                MostrarMensaje("Este cliente tiene datos incompletos o con formato viejo: completá los campos marcados.", "#D9C27E");

            TxtNombre.Focus();
        }

        private void MostrarMensaje(string mensaje, string color)
        {
            TxtMensaje.Text = mensaje;
            TxtMensaje.Foreground = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(color));
            TxtMensaje.Visibility = Visibility.Visible;
        }

        private void LimpiarCampos()
        {
            foreach (var campo in new[] { TxtNombre, TxtApellido, TxtDNI, TxtArea, TxtTelNumero,
                                          TxtCalle, TxtAltura, TxtPiso, TxtDepto, TxtLocalidad })
                campo.Text = "";
            ChkCelular.IsChecked = true;
            CmbProvincia.SelectedItem = null;
            CmbFormaPago.SelectedItem = null;
            CmbListaPrecios.SelectedIndex = 0;
            MostrarErrores(new Dictionary<string, string>());
            TxtMensaje.Visibility = Visibility.Collapsed;

            // Se sale del modo "modificar"
            _clienteEditandoId = null;
            TxtTituloFormulario.Text = "Datos del cliente";
            BtnGuardar.Content = "✔ Guardar cliente";
            BtnCancelar.Content = "Limpiar";
        }
    }
}
