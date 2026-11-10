using System.Windows;
using System.Windows.Controls;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Aplicacion_Distribuidora.Views;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Abre las pantallas de verdad (en una ventana fuera de la vista) para detectar errores de XAML,
    // que no aparecen al compilar sino recién al mostrar la pantalla.
    // Las pantallas usan la base de pruebas (BaseDeDatosPruebas la configura), nunca la base real:
    // así el resultado no depende de los datos cargados ni de que la base real esté actualizada.
    [Collection("BaseDeDatos")]
    public class PantallasTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public PantallasTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        // WPF necesita un hilo STA y una única instancia de App con sus estilos cargados
        private static readonly object Candado = new object();

        private static void EnHiloWpf(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    lock (Candado)
                    {
                        if (Application.Current == null)
                        {
                            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                            app.InitializeComponent();
                        }
                    }
                    accion();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();

            if (error != null)
                throw new Exception($"La pantalla falló al abrirse: {error}", error);
        }

        private static void Mostrar(UserControl vista, Action<UserControl> verificar = null)
        {
            var ventana = new Window
            {
                Content = vista, Width = 1200, Height = 900,
                Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false
            };
            ventana.Show();
            ventana.UpdateLayout();
            // Las tablas reparten el ancho de sus columnas en un paso posterior: se espera a que termine
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { },
                System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            verificar?.Invoke(vista);
            ventana.Close();
        }

        [Fact]
        public void RegistrarIngresoDeProductos_SeAbreYLosComboBoxPermitenEscribir()
        {
            EnHiloWpf(() => Mostrar(new RegistrarProductoView(), vista =>
            {
                foreach (var nombre in new[] { "CmbNombre", "CmbMarca", "CmbCategoria" })
                {
                    var combo = (ComboBox)vista.FindName(nombre);
                    Assert.True(combo.IsEditable, $"{nombre} debería permitir escribir");
                    Assert.NotNull(combo.Template.FindName("PART_EditableTextBox", combo));

                    combo.Text = "Valor nuevo escrito a mano";
                    Assert.Equal("Valor nuevo escrito a mano", combo.Text);
                }
            }));
        }

        [Fact]
        public void EstadoDePedidos_SeAbre()
        {
            EnHiloWpf(() => Mostrar(new ConsultarEstadoPedidoView()));
        }

        [Fact]
        public void RegistrarPedido_SeAbre()
        {
            EnHiloWpf(() => Mostrar(new RegistrarPedidoView(new Vendedor { Id = 1, Nombre = "Prueba" })));
        }

        [Fact]
        public void RegistrarCliente_SeAbreYGuardaElValorCorrectoDeFormaDePago()
        {
            EnHiloWpf(() => Mostrar(new RegistrarClienteView(), vista =>
            {
                var combo = (ComboBox)vista.FindName("CmbFormaPago");
                var etiquetas = combo.Items.Cast<ComboBoxItem>().Select(i => (string)i.Tag).ToList();
                // Los valores guardados tienen que coincidir con los que usa el resto del programa
                Assert.Equal(new[] { "Contado", "CuentaCorriente" }, etiquetas);
                Assert.Null(vista.FindName("DgClientes"));   // la lista está en la pantalla Clientes
            }));
        }

        [Fact]
        public void RegistrarPago_SeAbre()
        {
            EnHiloWpf(() => Mostrar(new RegistrarPagoView(), vista =>
            {
                Assert.Equal(Visibility.Collapsed, ((FrameworkElement)vista.FindName("PanelInfo")).Visibility);
                Assert.Equal(Visibility.Visible, ((FrameworkElement)vista.FindName("TxtSinSeleccion")).Visibility);
            }));
        }

        [Fact]
        public void Bienvenida_MuestraElNombreYSeCierraSolaALos2Segundos()
        {
            EnHiloWpf(() =>
            {
                var vendedor = new Vendedor { Nombre = "Admin", Apellido = "Sistema", Usuario = "admin" };
                bool abrioPrincipal = false;
                var reloj = System.Diagnostics.Stopwatch.StartNew();

                var ventana = new BienvenidaWindow(vendedor, () => abrioPrincipal = true)
                {
                    Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };
                Assert.Equal("Bienvenido, Admin Sistema", ((TextBlock)ventana.FindName("TxtBienvenida")).Text);

                // Se espera a que la ventana se cierre sola (como máximo 5 segundos)
                var marco = new System.Windows.Threading.DispatcherFrame();
                ventana.Closed += (s, e) => marco.Continue = false;
                var limite = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                limite.Tick += (s, e) => { limite.Stop(); marco.Continue = false; };
                limite.Start();
                ventana.Show();
                System.Windows.Threading.Dispatcher.PushFrame(marco);
                limite.Stop();

                Assert.True(abrioPrincipal, "Al cerrarse debería abrir la ventana principal");
                Assert.False(ventana.IsVisible);
                Assert.InRange(reloj.Elapsed.TotalSeconds, 1.9, 3.5);
            });
        }

        // Con el tamaño de diseño (escala 1), los botones del Inicio entran enteros y la pantalla no se va de costado
        [Fact]
        public void Inicio_AlAnchoDeDiseno_NoSeCortaNiDesbordaDeCostado()
        {
            EnHiloWpf(() =>
            {
                // La carga del resumen vuelve a este hilo al terminar, como en el programa
                SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
                var admin = new Vendedor { Nombre = "Admin", Apellido = "Sistema", Usuario = "admin", Rol = "Administrador" };
                Mostrar(new InicioView(admin), vista =>
                {
                    var ventana = Window.GetWindow(vista);
                    ventana.Width = EscalaPantalla.AnchoBase - 250;
                    ((FrameworkElement)vista.FindName("PanelContenido")).Visibility = Visibility.Visible;
                    ventana.UpdateLayout();

                    var scroll = (ScrollViewer)vista.Content;
                    Assert.Equal(0, scroll.ScrollableWidth);

                    var boton = (Button)vista.FindName("BtnVerReportes");
                    var acciones = ((Panel)boton.Parent).Children.Cast<Button>().ToList();
                    Assert.Equal(5, acciones.Count);
                    foreach (var accion in acciones)
                    {
                        accion.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        Assert.True(accion.DesiredSize.Width - accion.Margin.Right <= accion.ActualWidth,
                            $"\"{accion.Content}\" necesita {accion.DesiredSize.Width} y tiene {accion.ActualWidth}");
                    }
                });
            });
        }

        [Fact]
        public void VentanaPrincipal_MuestraSoloLaCuentaYLasListasEstanEnSuSeccion()
        {
            EnHiloWpf(() =>
            {
                var principal = new MainWindow(new Vendedor
                {
                    Nombre = "Admin", Apellido = "Sistema", Usuario = "admin", Rol = "Administrador"
                });

                Assert.Equal("admin", ((TextBlock)principal.FindName("TxtCuenta")).Text);

                // Orden del menú: "Clientes" va entre los títulos CLIENTES y STOCK, y "Stock" entre STOCK y PAGOS
                var clientes = (Button)principal.FindName("BtnListaClientes");
                var stock = (Button)principal.FindName("BtnStock");
                var menu = (Panel)clientes.Parent;
                var elementos = menu.Children.Cast<UIElement>().ToList();
                int Titulo(string texto) =>
                    elementos.FindIndex(e => e is TextBlock t && t.Text == texto);

                Assert.Equal("👥 Clientes", clientes.Content);
                Assert.Equal("📊 Stock", stock.Content);
                Assert.InRange(elementos.IndexOf(clientes), Titulo("CLIENTES") + 1, Titulo("STOCK") - 1);
                Assert.InRange(elementos.IndexOf(stock), Titulo("STOCK") + 1, Titulo("PAGOS") - 1);
                Assert.Null(principal.FindName("BtnCuentasCorrientes"));
                Assert.Null(principal.FindName("BtnConsultarStock"));
                Assert.Equal("📦 Registrar productos", ((Button)principal.FindName("BtnRegistrarProducto")).Content);

                principal.Close();
            });
        }

        [Fact]
        public void Reportes_LosSelectoresDeFechaUsanLaPlantillaOscuraYMuestranLaFecha()
        {
            EnHiloWpf(() => Mostrar(new ReportesView(), vista =>
            {
                foreach (var nombre in new[] { "DtpDesde", "DtpHasta" })
                {
                    var selector = (DatePicker)vista.FindName(nombre);
                    var campo = (TextBox)selector.Template.FindName("PART_TextBox", selector);
                    Assert.NotNull(campo);
                    // La ayuda "dd/mm/aaaa" solo existe en la plantilla nueva
                    Assert.NotNull(campo.Template.FindName("Ayuda", campo));

                    selector.SelectedDate = new DateTime(2026, 10, 27);
                    selector.UpdateLayout();
                    Assert.Contains("27", campo.Text);
                }
            }));
        }

        [Fact]
        public void TextosDeTipoDeCliente()
        {
            EnHiloWpf(() =>
            {
                List<string> Encabezados(UserControl vista, string tabla) =>
                    ((DataGrid)vista.FindName(tabla)).Columns.Select(c => c.Header as string).ToList();

                Mostrar(new RegistrarPagoView(), vista =>
                {
                    Assert.Contains("Tipo de cliente", Encabezados(vista, "DgPedidos"));
                    Assert.DoesNotContain("Forma de pago", Encabezados(vista, "DgPedidos"));
                });

                Mostrar(new ReportesView(), vista =>
                {
                    var encabezados = Encabezados(vista, "DgReporte");
                    Assert.Contains("Tipo de cliente", encabezados);
                    Assert.Contains("Método de pago", encabezados);
                    Assert.DoesNotContain("Forma de Pago", encabezados);

                    var ordenar = ((ComboBox)vista.FindName("CmbOrdenarPor")).Items.Cast<ComboBoxItem>()
                        .Select(i => (string)i.Content).ToList();
                    Assert.Contains("Tipo de cliente", ordenar);
                    Assert.Contains("Método de pago", ordenar);
                });

                Mostrar(new ClientesView(), vista =>
                {
                    var encabezados = ((DataGrid)vista.FindName("DgClientes")).Columns.Select(c => c.Header as string).ToList();
                    Assert.Contains("Tipo de cliente", encabezados);
                    Assert.DoesNotContain("Forma de pago", encabezados);
                });

                Mostrar(new RegistrarPedidoView(new Vendedor { Id = 1 }), vista =>
                {
                    // La etiqueta es el primer texto del StackPanel que contiene el campo
                    DependencyObject padre = (TextBlock)vista.FindName("TxtTipoCliente");
                    while (padre is not StackPanel)
                        padre = ((FrameworkElement)padre).Parent;
                    var etiqueta = ((StackPanel)padre).Children.OfType<TextBlock>().First();
                    Assert.Equal("Tipo de Cliente", etiqueta.Text);
                });
            });
        }

        // En Registrar pedido el tipo de cliente no se elige: se completa solo con el del cliente y no se puede editar
        [Fact]
        public void RegistrarPedido_ElTipoDeClienteSeCompletaSoloYNoSePuedeCambiar()
        {
            EnHiloWpf(() => Mostrar(new RegistrarPedidoView(new Vendedor { Id = 1 }), vista =>
            {
                Assert.Null(vista.FindName("CmbFormaPago"));   // ya no hay un ComboBox para elegirlo
                var tipo = (TextBlock)vista.FindName("TxtTipoCliente");
                Assert.Equal("Elegí un cliente", tipo.Text);

                // Seleccionar un cliente (como al elegirlo de las sugerencias)
                var seleccionar = typeof(RegistrarPedidoView).GetMethod("SeleccionarCliente",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                seleccionar.Invoke(vista, new object[] { new Cliente { Id = 1, Nombre = "Juan", Apellido = "Pérez", FormaDePago = "CuentaCorriente" } });
                Assert.Equal("Cuenta corriente", tipo.Text);

                seleccionar.Invoke(vista, new object[] { new Cliente { Id = 2, Nombre = "Ana", Apellido = "López", FormaDePago = "Contado" } });
                Assert.Equal("Contado", tipo.Text);

                // Al borrar el buscador se pierde el cliente y el campo vuelve a quedar vacío
                ((TextBox)vista.FindName("TxtBuscarCliente")).Text = "";
                Assert.Equal("Elegí un cliente", tipo.Text);
            }));
        }

        private static IEnumerable<T> Buscar<T>(DependencyObject padre) where T : DependencyObject
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(padre); i++)
            {
                var hijo = System.Windows.Media.VisualTreeHelper.GetChild(padre, i);
                if (hijo is T encontrado)
                    yield return encontrado;
                foreach (var nieto in Buscar<T>(hijo))
                    yield return nieto;
            }
        }

        // Cada botón de las filas tiene que verse entero: con el ancho que su texto necesita y dentro de su celda
        private static void BotonesDeFilaEntran(DataGrid tabla)
        {
            foreach (var celda in Buscar<DataGridCell>(tabla))
            {
                // Los botones ocultos no se miden (ej: "Reactivar" en una fila que no está dada de baja)
                foreach (var boton in Buscar<Button>(celda).Where(b => b.IsVisible))
                {
                    var copia = new Button { Content = boton.Content, Style = boton.Style };
                    copia.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Assert.True(boton.ActualWidth >= copia.DesiredSize.Width - 0.5,
                        $"\"{boton.Content}\" mide {boton.ActualWidth:0} y necesita {copia.DesiredSize.Width:0}");

                    var bordeDerecho = boton.TranslatePoint(new Point(boton.ActualWidth, 0), celda).X;
                    Assert.True(bordeDerecho <= celda.ActualWidth - celda.Padding.Right + 0.5,
                        $"\"{boton.Content}\" se sale de la celda ({bordeDerecho:0} > {celda.ActualWidth - celda.Padding.Right:0})");

                    // Y la tabla no lo corta: tiene que verse sin desplazar la tabla hacia el costado
                    var bordeEnTabla = boton.TranslatePoint(new Point(boton.ActualWidth, 0), tabla).X;
                    Assert.True(bordeEnTabla <= tabla.ActualWidth + 0.5,
                        $"\"{boton.Content}\" queda cortado por el borde de la tabla ({bordeEnTabla:0} > {tabla.ActualWidth:0})");
                }
            }
        }

        [Fact]
        public void BotonesDeLasTablas_SeVenCompletos()
        {
            // Con datos largos, como los reales: sin filas no habría botones que medir
            using (var db = _bd.NuevoContexto())
            {
                db.Clientes.Add(new Cliente
                {
                    Nombre = "María de los Ángeles", Apellido = "Fernández Gutiérrez", DNI = "35123456",
                    Telefono = "+54 9 3865 45-6789", FormaDePago = "CuentaCorriente",
                    Direccion = "Av. Presidente Néstor Kirchner 12345, Piso 10 Dpto 4B, San Miguel de Tucumán, Tucumán"
                });
                db.Productos.Add(new Producto
                {
                    Codigo = "P00001", Nombre = "Agua mineral sin gas 2,25 L", Marca = "Villavicencio",
                    Categoria = "Agua", Precio = 1500, Stock = 10
                });
                db.SaveChanges();
            }
            _bd.CrearVendedor("cuenta.con.nombre.largo");   // para que la tabla de Usuarios tenga una fila que medir

            EnHiloWpf(() =>
            {
                Mostrar(new ClientesView(), vista => BotonesDeFilaEntran((DataGrid)vista.FindName("DgClientes")));
                Mostrar(new StockView(), vista => BotonesDeFilaEntran((DataGrid)vista.FindName("DgProductos")));
                Mostrar(new UsuariosView(new Vendedor { Id = 1 }), vista => BotonesDeFilaEntran((DataGrid)vista.FindName("DgUsuarios")));
            });
        }

        [Fact]
        public void RegistrarCliente_TelefonoSeSeparaSoloSegunElCodigoDeArea()
        {
            EnHiloWpf(() => Mostrar(new RegistrarClienteView(), vista =>
            {
                var area = (TextBox)vista.FindName("TxtArea");
                var numero = (TextBox)vista.FindName("TxtTelNumero");
                var vistaPrevia = (TextBlock)vista.FindName("TxtVistaTelefono");
                Assert.Null(vista.FindName("CmbPais"));   // sin selector de país: siempre Argentina

                area.Text = "381";
                numero.Text = "4567890";
                Assert.Equal("456-7890", numero.Text);
                Assert.Equal("Se guardará como: +54 9 381 456-7890", vistaPrevia.Text);

                // Al cambiar el código de área, el guion se reacomoda
                area.Text = "11";
                numero.Text = "45678901";
                Assert.Equal("4567-8901", numero.Text);

                // Sin "Celular" no lleva el 9
                ((CheckBox)vista.FindName("ChkCelular")).IsChecked = false;
                Assert.Equal("Se guardará como: +54 11 4567-8901", vistaPrevia.Text);
            }));
        }

        // Al guardar con datos inválidos, cada campo mal cargado muestra su error debajo
        [Fact]
        public void RegistrarCliente_DatosInvalidos_MarcaCadaCampo()
        {
            EnHiloWpf(() => Mostrar(new RegistrarClienteView(), vista =>
            {
                ((TextBox)vista.FindName("TxtNombre")).Text = "J";
                ((TextBox)vista.FindName("TxtDNI")).Text = "123";

                ((Button)vista.FindName("BtnGuardar")).RaiseEvent(
                    new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

                foreach (var error in new[] { "ErrNombre", "ErrApellido", "ErrDNI", "ErrArea", "ErrTelefono",
                                              "ErrCalle", "ErrNumero", "ErrLocalidad", "ErrProvincia", "ErrTipo" })
                    Assert.Equal(Visibility.Visible, ((TextBlock)vista.FindName(error)).Visibility);

                // Piso y depto son opcionales
                Assert.Equal(Visibility.Collapsed, ((TextBlock)vista.FindName("ErrPiso")).Visibility);
                Assert.Equal(Visibility.Collapsed, ((TextBlock)vista.FindName("ErrDepto")).Visibility);

                // Al corregir un campo, su error desaparece
                ((TextBox)vista.FindName("TxtNombre")).Text = "Juan";
                Assert.Equal(Visibility.Collapsed, ((TextBlock)vista.FindName("ErrNombre")).Visibility);
            }));
        }

        // Al modificar un cliente cargado con el formato viejo, sus datos se reparten en los campos nuevos
        [Fact]
        public void RegistrarCliente_ModificarClienteViejo_SeparaTelefonoYDireccion()
        {
            EnHiloWpf(() => Mostrar(new RegistrarClienteView(), vista =>
            {
                var viejo = new Cliente
                {
                    Id = 999, Nombre = "María", Apellido = "González", DNI = "35123456",
                    Telefono = "3814567890", Direccion = "Av. Mitre 123", FormaDePago = "Contado"
                };
                ((RegistrarClienteView)vista).CargarParaModificar(viejo);

                Assert.Equal("381", ((TextBox)vista.FindName("TxtArea")).Text);
                Assert.Equal("456-7890", ((TextBox)vista.FindName("TxtTelNumero")).Text);
                Assert.Equal("Av. Mitre", ((TextBox)vista.FindName("TxtCalle")).Text);
                Assert.Equal("123", ((TextBox)vista.FindName("TxtAltura")).Text);

                // Faltan localidad y provincia: quedan marcadas para completar
                Assert.Equal(Visibility.Visible, ((TextBlock)vista.FindName("ErrLocalidad")).Visibility);
                Assert.Equal(Visibility.Visible, ((TextBlock)vista.FindName("ErrProvincia")).Visibility);
                Assert.Equal(Visibility.Collapsed, ((TextBlock)vista.FindName("ErrNombre")).Visibility);
            }));
        }

        // Simula un clic en un botón del menú
        private static void Clic(MainWindow principal, string boton) =>
            ((Button)principal.FindName(boton)).RaiseEvent(
                new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

        private static UserControl PantallaActual(MainWindow principal) =>
            (UserControl)((ContentControl)principal.FindName("ContenidoPrincipal")).Content;

        // Cambiar de módulo no tiene que borrar lo que se escribió
        [Fact]
        public void CambiarDeModulo_NoBorraLoEscrito()
        {
            EnHiloWpf(() =>
            {
                var principal = new MainWindow(new Vendedor { Id = 1, Usuario = "admin", Rol = "Administrador" });

                Clic(principal, "BtnClientes");
                var clientes = PantallaActual(principal);
                ((TextBox)clientes.FindName("TxtNombre")).Text = "Ana";
                ((TextBox)clientes.FindName("TxtCalle")).Text = "Córdoba";

                Clic(principal, "BtnRegistrarProducto");
                var productos = PantallaActual(principal);
                ((ComboBox)productos.FindName("CmbNombre")).Text = "Sprite 2L";
                ((TextBox)productos.FindName("TxtCantidad")).Text = "12";

                Clic(principal, "BtnRegistrarPedido");
                var pedido = PantallaActual(principal);
                ((TextBox)pedido.FindName("TxtCantidad")).Text = "7";

                Clic(principal, "BtnStock");
                ((TextBox)PantallaActual(principal).FindName("TxtBuscar")).Text = "coca";

                // Se vuelve a cada módulo: es la misma pantalla y conserva lo escrito
                Clic(principal, "BtnClientes");
                Assert.Same(clientes, PantallaActual(principal));
                Assert.Equal("Ana", ((TextBox)clientes.FindName("TxtNombre")).Text);
                Assert.Equal("Córdoba", ((TextBox)clientes.FindName("TxtCalle")).Text);

                Clic(principal, "BtnRegistrarProducto");
                Assert.Same(productos, PantallaActual(principal));
                Assert.Equal("Sprite 2L", ((ComboBox)productos.FindName("CmbNombre")).Text);
                Assert.Equal("12", ((TextBox)productos.FindName("TxtCantidad")).Text);

                Clic(principal, "BtnRegistrarPedido");
                Assert.Same(pedido, PantallaActual(principal));
                Assert.Equal("7", ((TextBox)pedido.FindName("TxtCantidad")).Text);

                Clic(principal, "BtnStock");
                Assert.Equal("coca", ((TextBox)PantallaActual(principal).FindName("TxtBuscar")).Text);

                principal.Close();
            });
        }

        // Todas las pantallas del menú se actualizan al volver a ellas, sin errores
        [Fact]
        public void TodasLasPantallas_SeActualizanSinErrores()
        {
            EnHiloWpf(() =>
            {
                var vistas = new UserControl[]
                {
                    new RegistrarPedidoView(new Vendedor { Id = 1 }), new ConsultarEstadoPedidoView(),
                    new RegistrarClienteView(), new ClientesView(),
                    new RegistrarProductoView(), new StockView(), new RegistrarPagoView(), new ReportesView(),
                    new UsuariosView(new Vendedor { Id = 1 }), new CambiarContrasenaView(new Vendedor { Id = 1, Usuario = "admin" }),
                    new CajaView()
                };
                foreach (var vista in vistas)
                {
                    Assert.IsAssignableFrom<IVistaActualizable>(vista);
                    Mostrar(vista, v => ((IVistaActualizable)v).Actualizar());
                }
            });
        }

        // El buscador de Stock ya no trae texto escrito adentro (se buscaba esa frase)
        [Fact]
        public void BuscadorDeStock_EmpiezaVacio()
        {
            EnHiloWpf(() =>
                Mostrar(new StockView(), v => Assert.Equal("", ((TextBox)v.FindName("TxtBuscar")).Text)));
        }

        // Clientes (ex Cuentas corrientes): todos los clientes, con lo que debe cada uno y filtros por tipo y deuda
        [Fact]
        public void Clientes_MuestraLoQueDebeCadaUnoYFiltra()
        {
            var vendedor = _bd.CrearVendedor("v");
            var contado = _bd.CrearCliente("Ana", "Contado");
            var cuentaCorriente = _bd.CrearCliente("Luis", "CuentaCorriente");
            _bd.CrearCliente("Sin Deuda", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 50);
            foreach (var cliente in new[] { contado, cuentaCorriente })
            {
                var detalles = new List<DetallePedidoTemp>();
                ServicioPedidos.AgregarProducto(detalles, producto, 1);
                using var db = _bd.NuevoContexto();
                ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles);
            }

            EnHiloWpf(() => Mostrar(new ClientesView(), vista =>
            {
                var tabla = (DataGrid)vista.FindName("DgClientes");
                List<FilaCliente> Filas() => tabla.ItemsSource.Cast<FilaCliente>().ToList();

                Assert.Equal(3, Filas().Count);
                Assert.Equal(100, Filas().Single(f => f.Nombre == "Ana").Debe);     // contado: pedido sin pagar
                Assert.Equal(100, Filas().Single(f => f.Nombre == "Luis").Debe);    // cuenta corriente: su saldo
                Assert.Equal("Deben en total: " + 200m.ToString("C"), ((TextBlock)vista.FindName("TxtTotalDeuda")).Text);

                // Con el tipo "Cuenta corriente" queda lo que mostraba la vieja pantalla Cuentas corrientes
                var tipo = (ComboBox)vista.FindName("CmbTipo");
                tipo.SelectedItem = tipo.Items.Cast<ComboBoxItem>().Single(i => (string)i.Tag == "CuentaCorriente");
                Assert.Equal(new[] { "Luis" }, Filas().Select(f => f.Nombre));

                tipo.SelectedIndex = 0;
                ((CheckBox)vista.FindName("ChkSoloDeudores")).IsChecked = true;
                Assert.Equal(new[] { "Ana", "Luis" }, Filas().Select(f => f.Nombre).OrderBy(n => n));
            }));
        }

        // "Modificar" en Clientes abre el formulario de Registrar cliente; al cancelar se vuelve a la lista
        [Fact]
        public void Clientes_ModificarAbreElFormularioYVuelveALaLista()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");

            EnHiloWpf(() =>
            {
                var principal = new MainWindow(new Vendedor { Id = 1, Usuario = "admin", Rol = "Administrador" });

                Clic(principal, "BtnListaClientes");
                var lista = (ClientesView)PantallaActual(principal);
                var fila = ((DataGrid)lista.FindName("DgClientes")).ItemsSource.Cast<FilaCliente>().Single();
                typeof(ClientesView).GetMethod("BtnModificar_Click",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .Invoke(lista, new object[] { new Button { DataContext = fila }, new RoutedEventArgs() });

                var formulario = Assert.IsType<RegistrarClienteView>(PantallaActual(principal));
                Assert.Equal("Ana", ((TextBox)formulario.FindName("TxtNombre")).Text);
                Assert.Equal("✔ Guardar cambios", ((Button)formulario.FindName("BtnGuardar")).Content);

                ((Button)formulario.FindName("BtnCancelar")).RaiseEvent(
                    new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Same(lista, PantallaActual(principal));
                Assert.Equal("", ((TextBox)formulario.FindName("TxtNombre")).Text);   // el formulario quedó limpio

                principal.Close();
            });
        }

        // Administración (Reportes y Usuarios) solo para administradores; cerrar sesión y contraseña para todos
        [Fact]
        public void VentanaPrincipal_AdministracionSoloParaAdministradores()
        {
            EnHiloWpf(() =>
            {
                foreach (var (rol, seVe) in new[] { ("Administrador", true), ("Vendedor", false) })
                {
                    var principal = new MainWindow(new Vendedor { Id = 1, Usuario = "u", Rol = rol });
                    var seccion = (FrameworkElement)principal.FindName("SeccionAdministracion");
                    Assert.Equal(seVe ? Visibility.Visible : Visibility.Collapsed, seccion.Visibility);
                    Assert.NotNull(principal.FindName("BtnUsuarios"));
                    Assert.NotNull(principal.FindName("BtnCerrarSesion"));
                    Assert.NotNull(principal.FindName("BtnMiContrasena"));
                    principal.Close();
                }
            });
        }

        // "Ficha" en Clientes abre el estado de cuenta; "Volver" regresa a la misma lista
        [Fact]
        public void Clientes_FichaMuestraElEstadoDeCuentaYVuelveALaLista()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var producto = _bd.CrearProducto("A1", 100, 50);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 2);
            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles);

            EnHiloWpf(() =>
            {
                var principal = new MainWindow(new Vendedor { Id = 1, Usuario = "admin", Rol = "Administrador" });
                Clic(principal, "BtnListaClientes");
                var lista = (ClientesView)PantallaActual(principal);
                var fila = ((DataGrid)lista.FindName("DgClientes")).ItemsSource.Cast<FilaCliente>().Single();

                typeof(ClientesView).GetMethod("BtnFicha_Click",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .Invoke(lista, new object[] { new Button { DataContext = fila }, new RoutedEventArgs() });

                var ficha = Assert.IsType<FichaClienteView>(PantallaActual(principal));
                Assert.Equal("Ana Prueba", ((TextBlock)ficha.FindName("TxtTitulo")).Text);
                Assert.Equal(200m.ToString("C"), ((TextBlock)ficha.FindName("TxtDebe")).Text);
                Assert.Single(((DataGrid)ficha.FindName("DgPedidos")).ItemsSource.Cast<object>());

                ((Button)ficha.FindName("BtnVolver")).RaiseEvent(
                    new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Same(lista, PantallaActual(principal));

                principal.Close();
            });
        }

        // Stock marca los productos que se están por acabar, y "Solo stock bajo" los filtra
        [Fact]
        public void Stock_AvisaYFiltraLosProductosConStockBajo()
        {
            using (var db = _bd.NuevoContexto())
            {
                db.Productos.Add(new Producto { Codigo = "P1", Nombre = "Agua", Marca = "X", Categoria = "Agua", Precio = 1, Stock = 50 });
                db.Productos.Add(new Producto { Codigo = "P2", Nombre = "Soda", Marca = "X", Categoria = "Agua", Precio = 1, Stock = 3 });
                db.Productos.Add(new Producto { Codigo = "P3", Nombre = "Jugo", Marca = "X", Categoria = "Jugo", Precio = 1, Stock = 0 });
                db.SaveChanges();
            }

            EnHiloWpf(() => Mostrar(new StockView(), vista =>
            {
                var aviso = (TextBlock)vista.FindName("TxtAvisoStock");
                Assert.Equal(Visibility.Visible, aviso.Visibility);
                Assert.Equal("⚠ 1 sin stock y 1 con stock bajo.", aviso.Text);

                ((CheckBox)vista.FindName("ChkSoloBajos")).IsChecked = true;
                var nombres = ((DataGrid)vista.FindName("DgProductos")).ItemsSource.Cast<Producto>().Select(p => p.Nombre);
                Assert.Equal(new[] { "Jugo", "Soda" }, nombres.OrderBy(n => n));
            }));
        }

        // Registrar pedido avisa (sin impedir confirmar) si un producto queda en su mínimo o menos
        [Fact]
        public void RegistrarPedido_AvisaSiUnProductoQuedaEnElMinimo()
        {
            var producto = _bd.CrearProducto("A1", 100, 8);   // mínimo por defecto: 5

            EnHiloWpf(() => Mostrar(new RegistrarPedidoView(new Vendedor { Id = 1 }), vista =>
            {
                var combo = (ComboBox)vista.FindName("CmbProductos");
                var aviso = (TextBlock)vista.FindName("TxtAvisoStock");
                combo.SelectedItem = combo.ItemsSource.Cast<Producto>().Single();

                void Agregar(int cantidad)
                {
                    ((TextBox)vista.FindName("TxtCantidad")).Text = cantidad.ToString();
                    ((Button)vista.FindName("BtnAgregarProducto")).RaiseEvent(
                        new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                }

                Agregar(2);   // quedan 6: no avisa
                Assert.Equal(Visibility.Collapsed, aviso.Visibility);

                Agregar(1);   // quedan 5: llega al mínimo
                Assert.Equal(Visibility.Visible, aviso.Visibility);
                Assert.Contains("quedan 5, mínimo 5", aviso.Text);
            }));
        }
    }
}
