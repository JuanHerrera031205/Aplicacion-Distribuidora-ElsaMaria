using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
            Errores.Usuario = vendedor.Usuario;

            // Al entrar se muestra el resumen del negocio
            MostrarVista(CrearInicio, BtnInicio);

            // Copia automática si hace más de un día que no hay ninguna (sin frenar la pantalla), y otra al cerrar
            Task.Run(() => ServicioCopias.CopiaAutomatica(soloSiHaceFalta: true));
            Closing += (s, e) => ServicioCopias.CopiaAutomatica(soloSiHaceFalta: false);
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
            inicio.VerReportesClick += (s, e) => BtnReportes_Click(s, null);

            inicio.VerStockBajoClick += (s, e) =>
                MostrarVista(CrearStock, BtnStock).ChkSoloBajos.IsChecked = true;
            inicio.VerClientesConDeudaClick += (s, e) =>
                MostrarVista(CrearListaClientes, BtnListaClientes).ChkSoloDeudores.IsChecked = true;
            inicio.CopiasSeguridadClick += (s, e) => BtnCopias_Click(s, null);
            inicio.VerVentasClick += (s, e) => BtnVentas_Click(s, null);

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
            MostrarVista(CrearEstadoPedidos, BtnEstadoPedido);

        // "Modificar pedido" en el detalle de un pedido abre el módulo Modificar pedido con ese pedido,
        // y al guardar se vuelve al detalle (ya con los cambios)
        private bool _modificacionDesdeEstado;

        private ConsultarEstadoPedidoView CrearEstadoPedidos()
        {
            var vista = new ConsultarEstadoPedidoView(_vendedorActual);
            vista.ModificarPedido += pedidoId =>
            {
                var modificar = MostrarVista(CrearModificarPedido, BtnModificarPedido);
                _modificacionDesdeEstado = modificar.CargarPedido(pedidoId);
            };
            return vista;
        }

        private ModificarPedidoView CrearModificarPedido()
        {
            var vista = new ModificarPedidoView(_vendedorActual);
            vista.PedidoGuardado += pedidoId =>
            {
                if (!_modificacionDesdeEstado)
                    return;
                _modificacionDesdeEstado = false;
                MostrarPedidos().MostrarPedido(pedidoId);
            };
            return vista;
        }

        private void BtnModificarPedido_Click(object sender, RoutedEventArgs e)
        {
            _modificacionDesdeEstado = false;
            MostrarVista(CrearModificarPedido, BtnModificarPedido);
        }

        // "Historial" de un producto en Stock abre Movimientos de stock con ese producto
        private StockView CrearStock()
        {
            var vista = new StockView(_vendedorActual);
            vista.VerHistorial += producto =>
                MostrarVista(() => new MovimientosStockView(), BtnMovimientos).MostrarProducto(producto);
            return vista;
        }

        private void BtnMovimientos_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new MovimientosStockView(), BtnMovimientos);
        }

        // "Compras" de un proveedor abre el historial de compras filtrado por él
        private ProveedoresView CrearProveedores()
        {
            var vista = new ProveedoresView();
            vista.VerCompras += proveedorId =>
                MostrarVista(() => new ComprasView(_vendedorActual), BtnCompras).MostrarProveedor(proveedorId);
            return vista;
        }

        private void BtnProveedores_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(CrearProveedores, BtnProveedores);
        }

        private void BtnCompras_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new ComprasView(_vendedorActual), BtnCompras);
        }

        private void BtnGanancias_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new RentabilidadView(), BtnGanancias);
        }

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
            AbrirSeccionDe(boton);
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
            MostrarVista(() => new RegistrarProductoView(_vendedorActual), BtnRegistrarProducto);
        }

        private void BtnStock_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(CrearStock, BtnStock);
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
            MostrarVista(() => new CajaView(_vendedorActual), BtnCaja);
        }

        private void BtnVentas_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new VentasView(), BtnVentas);
        }

        private void BtnUsuarios_Click(object sender, RoutedEventArgs e)
        {
            MostrarVista(() => new UsuariosView(_vendedorActual), BtnUsuarios);
        }

        // ---------- Secciones del menú (PEDIDOS, CLIENTES, ...) que se pliegan y despliegan ----------

        // Click en el título de una sección: sus módulos se despliegan hacia abajo o se pliegan hacia arriba
        private void TituloSeccion_Click(object sender, RoutedEventArgs e)
        {
            if (sender is ToggleButton titulo && titulo.Tag is string nombre && FindName(nombre) is FrameworkElement grupo)
                MostrarSeccion(grupo, titulo.IsChecked == true);
        }

        // Si se abre un módulo de una sección plegada (por ejemplo, desde un acceso del Inicio), la sección se despliega
        private void AbrirSeccionDe(Button boton)
        {
            if (boton.Parent is StackPanel grupo && grupo.Name.StartsWith("Grupo")
                && FindName("Titulo" + grupo.Name.Substring(5)) is ToggleButton titulo && titulo.IsChecked != true)
            {
                titulo.IsChecked = true;
                MostrarSeccion(grupo, true);
            }
        }

        public static void MostrarSeccion(FrameworkElement grupo, bool visible, bool animar = true)
        {
            if (grupo.LayoutTransform is not ScaleTransform escala || escala.IsFrozen)
                grupo.LayoutTransform = escala = new ScaleTransform(1, visible ? 0 : 1);

            double destino = visible ? 1 : 0;
            if (!animar)
            {
                escala.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                escala.ScaleY = destino;
                grupo.Opacity = destino;
                return;
            }
            var duracion = TimeSpan.FromMilliseconds(DuracionTransicionMs - 50);
            var suavizado = new CubicEase { EasingMode = EasingMode.EaseInOut };
            escala.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(destino, duracion) { EasingFunction = suavizado });
            grupo.BeginAnimation(OpacityProperty, new DoubleAnimation(destino, duracion) { EasingFunction = suavizado });
        }

        // ---------- Menú lateral desplegable ----------

        public const double AnchoMenu = 250;
        private bool _menuVisible = true;
        public bool MenuVisible => _menuVisible;

        private void BtnMenu_Click(object sender, RoutedEventArgs e) => MostrarMenu(!_menuVisible);

        // Abre o cierra el menú deslizándolo de izquierda a derecha (y al revés). El contenido ocupa el espacio libre.
        public void MostrarMenu(bool visible, bool animar = true)
        {
            _menuVisible = visible;
            double destino = visible ? AnchoMenu : 0;
            if (!animar)
            {
                PanelMenu.BeginAnimation(WidthProperty, null);
                PanelMenu.Width = destino;
                return;
            }
            var animacion = new DoubleAnimation(destino, TimeSpan.FromMilliseconds(DuracionTransicionMs))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            PanelMenu.BeginAnimation(WidthProperty, animacion);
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
