using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Aplicacion_Distribuidora.Views;

namespace Aplicacion_Distribuidora
{
    public partial class MainWindow : Window
    {
        // Duración de la transición entre pantallas (en milisegundos)
        private const int DuracionTransicionMs = 250;

        private Vendedor _vendedorActual;
        private Button _botonActivo;

        // Cada pantalla se crea la primera vez que se abre y después se reutiliza,
        // así no se pierde lo que el usuario escribió al cambiar de módulo
        private readonly Dictionary<Type, UserControl> _vistasAbiertas = new Dictionary<Type, UserControl>();

        public MainWindow(Vendedor vendedor)
        {
            InitializeComponent();
            EscalaPantalla.Seguir(this);
            _vendedorActual = vendedor;
            TxtCuenta.Text = vendedor.Usuario;
            Errores.Usuario = vendedor.Usuario;

            SeccionAdministracion.Visibility = vendedor.EsAdministrador ? Visibility.Visible : Visibility.Collapsed;
            // Al entrar se muestra el resumen del negocio
            MostrarVista(CrearInicio, BtnInicio);
        }

        private void BtnInicio_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(CrearInicio, BtnInicio);
        }

        // Cada botón del Inicio abre su pantalla como si se la eligiera en el menú,
        // y cuando corresponde ya con el filtro puesto (todos los pedidos, solo stock bajo, solo deudores)
        private InicioView CrearInicio()
        {
            var inicio = new InicioView(_vendedorActual);

            inicio.VerPedidosClick += (s, e) => MostrarPedidos().FiltroTodos.IsChecked = true;
            inicio.IrAPedidosClick += (s, e) => MostrarPedidos();
            inicio.VerEntregasClick += (s, e) => MostrarPedidos().FiltroPendientes.IsChecked = true;

            inicio.RegistrarPedidoClick += (s, e) => BtnRegistrarPedido_Click(s, null);
            inicio.RegistrarClienteClick += (s, e) => BtnClientes_Click(s, null);
            inicio.RegistrarPagoClick += (s, e) => BtnRegistrarPago_Click(s, null);
            inicio.RegistrarProductosClick += (s, e) => BtnRegistrarProducto_Click(s, null);
            inicio.VerReportesClick += (s, e) =>
            {
                // El Inicio ya oculta estos botones al vendedor; se controla igual por las dudas
                if (_vendedorActual.EsAdministrador)
                    BtnReportes_Click(s, null);
            };

            inicio.VerStockBajoClick += (s, e) =>
                MostrarVista(() => new StockView(), BtnStock).ChkSoloBajos.IsChecked = true;
            inicio.VerClientesConDeudaClick += (s, e) =>
                MostrarVista(CrearListaClientes, BtnListaClientes).ChkSoloDeudores.IsChecked = true;
            inicio.CopiasSeguridadClick += (s, e) =>
            {
                if (_vendedorActual.EsAdministrador)
                    BtnCopias_Click(s, null);
            };

            return inicio;
        }

        private void BtnCopias_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() =>
            {
                var vista = new CopiasSeguridadView();
                // Después de restaurar, todas las pantallas abiertas tienen datos viejos: se vuelve a iniciar sesión
                vista.RestauracionTerminada += VolverAlInicioDeSesion;
                return vista;
            }, BtnCopias);
        }

        private ConsultarEstadoPedidoView MostrarPedidos() =>
            MostrarVista(() => new ConsultarEstadoPedidoView(), BtnEstadoPedido);

        // Muestra una vista en el área de contenido y resalta su botón en el menú.
        // Si la vista ya se había abierto, se reutiliza (con lo escrito) y se actualizan sus datos.
        private T MostrarVista<T>(Func<T> crear, Button boton) where T : UserControl
        {
            if (_vistasAbiertas.TryGetValue(typeof(T), out var vista))
            {
                if (ContenidoPrincipal.Content != vista && vista is IVistaActualizable actualizable)
                    actualizable.Actualizar();
            }
            else
            {
                vista = crear();
                _vistasAbiertas[typeof(T)] = vista;
            }

            ContenidoPrincipal.Content = vista;
            AnimarEntrada(vista);

            if (_botonActivo != null)
                _botonActivo.Background = Brushes.Transparent;

            boton.Background = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString("#3B4047"));
            _botonActivo = boton;
            return (T)vista;
        }

        // Hace aparecer la vista con un fundido y un leve deslizamiento hacia arriba.
        // Se usa una animación (y no Thread.Sleep) para que la ventana nunca se congele.
        private void AnimarEntrada(UserControl vista)
        {
            var duracion = TimeSpan.FromMilliseconds(DuracionTransicionMs);
            var suavizado = new CubicEase { EasingMode = EasingMode.EaseOut };

            var desplazamiento = new TranslateTransform(0, 20);
            vista.RenderTransform = desplazamiento;
            vista.Opacity = 0;

            vista.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, duracion) { EasingFunction = suavizado });
            desplazamiento.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(20, 0, duracion) { EasingFunction = suavizado });
        }

        private void BtnRegistrarPedido_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new RegistrarPedidoView(_vendedorActual), BtnRegistrarPedido);
        }

        private void BtnEstadoPedido_Click(object sender, RoutedEventArgs e)
        {
            MostrarPedidos();
        }

        private void BtnClientes_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(CrearRegistrarCliente, BtnClientes);
        }

        // Al terminar de modificar un cliente (guardado o cancelado) se vuelve a la lista de Clientes
        private RegistrarClienteView CrearRegistrarCliente()
        {
            var vista = new RegistrarClienteView();
            vista.ModificacionTerminada += () => MostrarVista(CrearListaClientes, BtnListaClientes);
            return vista;
        }

        // "Modificar" en la lista abre el formulario de Registrar cliente con los datos del cliente,
        // y "Ficha" abre su estado de cuenta
        private ClientesView CrearListaClientes()
        {
            var vista = new ClientesView();
            vista.ModificarCliente += cliente =>
            {
                var formulario = MostrarVista(CrearRegistrarCliente, BtnClientes);
                formulario.CargarParaModificar(cliente);
            };
            vista.VerFicha += cliente => MostrarFicha(cliente.Id);
            return vista;
        }

        // La ficha no se reutiliza (es de un cliente en particular): se arma cada vez que se abre.
        // El menú sigue marcando "Clientes", y "Volver" regresa a la lista tal como estaba.
        private void MostrarFicha(int clienteId)
        {
            var ficha = new FichaClienteView(clienteId);
            ficha.Volver += () => MostrarVista(CrearListaClientes, BtnListaClientes);
            ContenidoPrincipal.Content = ficha;
            AnimarEntrada(ficha);
        }

        private void BtnListaClientes_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(CrearListaClientes, BtnListaClientes);
        }

        private void BtnRegistrarProducto_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new RegistrarProductoView(), BtnRegistrarProducto);
        }

        private void BtnStock_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new StockView(), BtnStock);
        }

        private void BtnRegistrarPago_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new RegistrarPagoView(), BtnRegistrarPago);
        }

        private void BtnReportes_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new ReportesView(), BtnReportes);
        }

        private void BtnCaja_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new CajaView(), BtnCaja);
        }

        private void BtnUsuarios_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new UsuariosView(_vendedorActual), BtnUsuarios);
        }

        private void BtnMiContrasena_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new CambiarContrasenaView(_vendedorActual), BtnMiContrasena);
        }

        // Vuelve a la pantalla de inicio de sesión (por ejemplo, para que entre otra persona)
        private void BtnCerrarSesion_Click(object sender, RoutedEventArgs e)
        {
            var respuesta = MessageBox.Show("¿Cerrar sesión? Lo que no hayas guardado se pierde.",
                "Cerrar sesión", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (respuesta != MessageBoxResult.Yes)
                return;

            VolverAlInicioDeSesion();
        }

        private void VolverAlInicioDeSesion()
        {
            // Primero se abre el inicio de sesión, para que el programa no se cierre al quedarse sin ventanas
            new LoginWindow().Show();
            Close();
        }
    }
}
