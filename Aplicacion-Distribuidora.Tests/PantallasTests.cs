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
                        ProteccionDatosReales.CrearApp();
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
                    Assert.Equal(6, acciones.Count);
                    foreach (var accion in acciones)
                    {
                        accion.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        Assert.True(accion.DesiredSize.Width - accion.Margin.Left - accion.Margin.Right <= accion.ActualWidth + 0.5,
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

                // Arriba no se muestra el usuario sino "Administrador"
                Assert.Equal("Administrador", ((TextBlock)principal.FindName("TxtCuenta")).Text);

                // Cada módulo está en el grupo de su sección (el que se despliega al tocar el título)
                string Seccion(string boton) => ((FrameworkElement)((Button)principal.FindName(boton)).Parent).Name;
                var clientes = (Button)principal.FindName("BtnListaClientes");
                var stock = (Button)principal.FindName("BtnStock");

                Assert.Equal("👥 Clientes", clientes.Content);
                Assert.Equal("📊 Stock", stock.Content);
                Assert.Equal("GrupoClientes", Seccion("BtnListaClientes"));
                Assert.Equal("GrupoStock", Seccion("BtnStock"));
                Assert.Equal("GrupoPedidos", Seccion("BtnRegistrarPago"));
                Assert.Equal("GrupoStock", Seccion("BtnCompras"));
                Assert.Equal("GrupoAdministracion", Seccion("BtnReportes"));
                Assert.Equal("📈 Reportes de ventas", ((Button)principal.FindName("BtnReportes")).Content);
                // Módulos y secciones quitados
                Assert.Null(principal.FindName("BtnProveedores"));
                Assert.Null(principal.FindName("BtnCaja"));
                Assert.Null(principal.FindName("BtnVentas"));
                Assert.Null(principal.FindName("GrupoCompras"));
                Assert.Null(principal.FindName("GrupoPagos"));
                // Usuarios, Copias de seguridad y Cerrar sesión están en Configuración (arriba a la derecha)
                Assert.Equal("Configuración", ((System.Windows.Controls.Primitives.ToggleButton)principal.FindName("BtnConfiguracion")).ToolTip);
                var menuConfiguracion = principal.FindName("MenuConfiguracion");
                foreach (var nombre in new[] { "BtnUsuarios", "BtnCopias", "BtnCerrarSesion" })
                {
                    DependencyObject padre = (Button)principal.FindName(nombre);
                    while (padre != null && padre != menuConfiguracion)
                        padre = LogicalTreeHelper.GetParent(padre);
                    Assert.True(padre == menuConfiguracion, $"{nombre} tiene que estar en Configuración");
                }
                Assert.False(((Panel)principal.FindName("GrupoAdministracion")).Children.Contains((Button)principal.FindName("BtnUsuarios")));
                Assert.Equal("GrupoAdministracion", Seccion("BtnGanancias"));
                Assert.Null(principal.FindName("BtnCuentasCorrientes"));
                Assert.Null(principal.FindName("BtnConsultarStock"));
                Assert.Equal("📦 Registrar compra", ((Button)principal.FindName("BtnRegistrarProducto")).Content);

                // Módulos nuevos: Modificar pedido en PEDIDOS y Movimientos de stock en STOCK
                Assert.Equal("GrupoPedidos", Seccion("BtnModificarPedido"));
                Assert.Equal("GrupoStock", Seccion("BtnMovimientos"));

                principal.Close();
            });
        }

        [Fact]
        public void Reportes_LosSelectoresDeFechaUsanLaPlantillaOscuraYMuestranLaFecha()
        {
            EnHiloWpf(() => Mostrar(new VentasView(), vista =>
            {
                foreach (var nombre in new[] { "DpDesde", "DpHasta" })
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

                Mostrar(new VentasView(), vista =>
                {
                    // La venta elegida se abre con todos sus productos
                    var ventas = (DataGrid)vista.FindName("DgVentas");
                    Assert.Equal(DataGridRowDetailsVisibilityMode.VisibleWhenSelected, ventas.RowDetailsVisibilityMode);
                    Assert.NotNull(ventas.RowDetailsTemplate);

                    var encabezados = Encabezados(vista, "DgVentas");
                    Assert.Contains("Tipo de cliente", encabezados);
                    Assert.Contains("Pago", encabezados);
                    Assert.DoesNotContain("Forma de Pago", encabezados);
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
                    // (al lado de la etiqueta va la lista de precios del cliente)
                    Assert.Contains(Buscar<TextBlock>(padre), t => t.Text == "Tipo de Cliente");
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
                    new RegistrarProductoView(), new StockView(), new RegistrarPagoView(),
                    new UsuariosView(new Vendedor { Id = 1, Usuario = "admin" }),
                    new ModificarPedidoView(new Vendedor { Id = 1 }), new MovimientosStockView(),
                    new ComprasView(), new RentabilidadView(), new VentasView()
                };
                foreach (var vista in vistas)
                {
                    Assert.IsAssignableFrom<IVistaActualizable>(vista);
                    Mostrar(vista, v => ((IVistaActualizable)v).Actualizar());
                }
            });
        }

        // Abre una ventana fuera de la vista, sin esperar a que se cierre (como ShowDialog)
        private static void MostrarVentana(Window ventana, Action<Window> verificar = null)
        {
            ventana.Left = -20000; ventana.Top = -20000;
            ventana.WindowStartupLocation = WindowStartupLocation.Manual;
            ventana.ShowActivated = false;
            ventana.Show();
            ventana.UpdateLayout();
            verificar?.Invoke(ventana);
            ventana.Close();
        }

        [Fact]
        public void VentanasDeStock_SeAbrenConLosDatosDelProducto()
        {
            var producto = _bd.CrearProducto("P00001", 1500, 12);

            EnHiloWpf(() =>
            {
                MostrarVentana(new EditarProductoWindow(producto), v =>
                {
                    Assert.Equal(producto.Nombre, ((ComboBox)v.FindName("CmbNombre")).Text);
                    Assert.Equal("12", ((TextBlock)v.FindName("TxtStock")).Text.Split(' ')[2]);
                    // Cambiar el precio avisa que los pedidos ya registrados no cambian
                    var aviso = (TextBlock)v.FindName("TxtAvisoPrecio");
                    Assert.Equal(Visibility.Collapsed, aviso.Visibility);
                    ((TextBox)v.FindName("TxtPrecio")).Text = "1600";
                    Assert.Equal(Visibility.Visible, aviso.Visibility);
                });

                MostrarVentana(new AjustarStockWindow(producto, null), v =>
                {
                    ((TextBox)v.FindName("TxtCantidad")).Text = "2";
                    Assert.Contains("12 → 10", ((TextBlock)v.FindName("TxtResultado")).Text);

                    ((ComboBox)v.FindName("CmbTipo")).SelectedIndex = 2;   // conteo
                    Assert.Contains("12 → 2", ((TextBlock)v.FindName("TxtResultado")).Text);
                    var motivo = (ComboBox)v.FindName("CmbMotivo");
                    Assert.Equal(ServicioStock.MotivoConteo, motivo.SelectedItem);
                    Assert.False(motivo.IsEnabled);
                });

                MostrarVentana(new ActualizarPreciosWindow(), v =>
                {
                    var tabla = (DataGrid)v.FindName("DgPrecios");
                    Assert.False(((Button)v.FindName("BtnAplicar")).IsEnabled);
                    ((TextBox)v.FindName("TxtPorcentaje")).Text = "10";
                    var fila = Assert.Single(tabla.ItemsSource.Cast<FilaPrecio>());
                    Assert.Equal(1650, fila.PrecioNuevo);
                    Assert.True(((Button)v.FindName("BtnAplicar")).IsEnabled);
                });
            });
        }

        // Reportes de ventas: al elegir una venta se abre debajo con todos sus productos, cantidades y precios
        [Fact]
        public void ReportesDeVentas_AlElegirUnaVentaMuestraTodosSusProductos()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var agua = _bd.CrearProducto("A1", 100, 20);
            var soda = _bd.CrearProducto("S1", 50, 20);
            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, agua, 2);
            ServicioPedidos.AgregarProducto(lineas, soda, 3);
            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", lineas);

            EnHiloWpf(() => Mostrar(new VentasView(), vista =>
            {
                var tabla = (DataGrid)vista.FindName("DgVentas");
                var venta = tabla.ItemsSource.Cast<FilaVenta>().Single();
                Assert.Contains("y 1 más", venta.ProductosResumen);

                tabla.SelectedItem = venta;
                tabla.UpdateLayout();
                var detalle = Buscar<System.Windows.Controls.Primitives.DataGridDetailsPresenter>(tabla).Single(d => d.Visibility == Visibility.Visible);
                var textos = Buscar<TextBlock>(detalle).Select(t => t.Text).ToList();
                // Un renglón por producto: código, nombre, cantidad, precio y subtotal (el formato del importe
                // lo pone la tabla, por eso solo se miran los números)
                Assert.Equal(new[] { "Código", "Producto", "Cantidad", "Precio", "Subtotal" }, textos.Take(5));
                Assert.Equal(new[] { "A1", agua.NombreCompleto, "2" }, textos.Skip(5).Take(3));
                Assert.Contains("100", textos[8]);
                Assert.Contains("200", textos[9]);
                Assert.Equal(new[] { "S1", soda.NombreCompleto, "3" }, textos.Skip(10).Take(3));
                Assert.Contains("50", textos[13]);
                Assert.Contains("150", textos[14]);
                Assert.StartsWith("Total:", textos[15]);
                Assert.Contains("350", textos[15]);

                // Tocar otra vez la venta abierta la cierra; tocar sus productos no
                var vistaVentas = (VentasView)vista;
                Assert.False(vistaVentas.CerrarSiEstaAbierta(Buscar<TextBlock>(detalle).First()));
                Assert.Same(venta, tabla.SelectedItem);
                var celda = Buscar<DataGridCell>(tabla).First();
                Assert.True(vistaVentas.CerrarSiEstaAbierta(celda));
                Assert.Null(tabla.SelectedItem);
                Assert.False(vistaVentas.CerrarSiEstaAbierta(celda));   // ya cerrada: el clic la vuelve a abrir
            }));
        }

        [Fact]
        public void ActualizarPrecios_SePuedeCambiarUnSoloProducto()
        {
            var agua = _bd.CrearProducto("P00001", 1000, 5);
            var soda = _bd.CrearProducto("P00002", 2000, 5);

            EnHiloWpf(() =>
            {
                var ventana = new ActualizarPreciosWindow();
                MostrarVentana(ventana, v =>
                {
                    var tabla = (DataGrid)v.FindName("DgPrecios");
                    var aplicar = (Button)v.FindName("BtnAplicar");
                    var filas = () => tabla.ItemsSource.Cast<FilaPrecio>().ToList();
                    ((TextBox)v.FindName("TxtPorcentaje")).Text = "10";
                    Assert.Equal(2, filas().Count(f => f.Incluir));

                    // Buscando, queda solo ese producto en la lista
                    ((TextBox)v.FindName("TxtBuscar")).Text = "P00002";
                    Assert.Equal(soda.Id, Assert.Single(filas()).ProductoId);

                    // Desmarcado no se puede aplicar; marcado de nuevo, sí
                    ventana.MarcarVisibles(false);
                    Assert.False(aplicar.IsEnabled);
                    ventana.MarcarVisibles(true);
                    Assert.True(aplicar.IsEnabled);

                    // Desmarcar todos y marcar uno solo (como con su casilla)
                    ((TextBox)v.FindName("TxtBuscar")).Text = "";
                    ventana.MarcarVisibles(false);
                    Assert.Equal("No hay productos marcados.", ((TextBlock)v.FindName("TxtResumen")).Text);
                    filas().Single(f => f.ProductoId == agua.Id).Incluir = true;
                    Assert.StartsWith("1 producto(s) marcado(s)", ((TextBlock)v.FindName("TxtResumen")).Text);

                    // Lo desmarcado se recuerda aunque cambie el filtro
                    ((TextBox)v.FindName("TxtBuscar")).Text = "P0000";
                    Assert.False(filas().Single(f => f.ProductoId == soda.Id).Incluir);
                    Assert.True(filas().Single(f => f.ProductoId == agua.Id).Incluir);
                });
            });
        }

        [Fact]
        public void ModificarPedido_AbreElPedidoYMuestraElTotalNuevo()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 2);
            int pedidoId;
            using (var db = _bd.NuevoContexto())
                pedidoId = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Envio", detalles).Id;

            EnHiloWpf(() => Mostrar(new ModificarPedidoView(vendedor), vista =>
            {
                var pantalla = (ModificarPedidoView)vista;
                Assert.Single(((DataGrid)vista.FindName("DgPedidos")).ItemsSource.Cast<FilaPedido>());
                Assert.True(pantalla.CargarPedido(pedidoId));

                Assert.Equal(Visibility.Visible, ((FrameworkElement)vista.FindName("PanelEdicion")).Visibility);
                var guardar = (Button)vista.FindName("BtnGuardar");
                Assert.False(guardar.IsEnabled);   // todavía no cambió nada

                // Agregar 3 más del mismo producto: total 500
                var combo = (ComboBox)vista.FindName("CmbProductos");
                combo.SelectedItem = combo.ItemsSource.Cast<Producto>().Single();
                ((TextBox)vista.FindName("TxtCantidad")).Text = "3";
                ((Button)vista.FindName("BtnAgregarProducto")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                Assert.Contains("500", ((TextBlock)vista.FindName("TxtTotalNuevo")).Text);
                Assert.True(guardar.IsEnabled);
            }));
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
        public void VentanaPrincipal_AdministracionLaVenTodasLasCuentas()
        {
            EnHiloWpf(() =>
            {
                // Negocio familiar: también una cuenta vieja con rol "Vendedor" ve todo
                foreach (var rol in new[] { "Administrador", "Vendedor" })
                {
                    var principal = new MainWindow(new Vendedor { Id = 1, Usuario = "u", Rol = rol });
                    var seccion = (FrameworkElement)principal.FindName("SeccionAdministracion");
                    Assert.Equal(Visibility.Visible, seccion.Visibility);
                    Assert.NotNull(principal.FindName("BtnUsuarios"));
                    Assert.Null(principal.FindName("BtnMiContrasena"));   // cambiar la contraseña está en Usuarios

                    // "Cerrar sesión" es lo último del menú de Configuración
                    var cerrar = (Button)principal.FindName("BtnCerrarSesion");
                    var menu = (Panel)cerrar.Parent;
                    Assert.Same(cerrar, menu.Children[menu.Children.Count - 1]);
                    principal.Close();
                }
            });
        }

        // Configuración (arriba a la derecha): se despliega, abre Usuarios o Copias de seguridad y se vuelve a cerrar
        [Fact]
        public void Configuracion_AbreUsuariosYCopiasYSeCierraSola()
        {
            EnHiloWpf(() =>
            {
                var principal = new MainWindow(new Vendedor { Id = 1, Usuario = "admin", Rol = "Administrador" })
                {
                    Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false,
                    WindowState = WindowState.Normal, WindowStartupLocation = WindowStartupLocation.Manual
                };
                principal.Show();
                principal.UpdateLayout();

                var configuracion = (System.Windows.Controls.Primitives.ToggleButton)principal.FindName("BtnConfiguracion");
                var menu = (System.Windows.Controls.Primitives.Popup)principal.FindName("MenuConfiguracion");
                var contenido = (ContentControl)principal.FindName("ContenidoPrincipal");

                // Arriba a la derecha, a la altura de la hamburguesa
                var hamburguesa = (FrameworkElement)principal.FindName("BtnMenu");
                var barra = (FrameworkElement)configuracion.Parent;
                Assert.Equal(HorizontalAlignment.Right, configuracion.HorizontalAlignment);
                Assert.Equal(hamburguesa.TranslatePoint(new Point(0, hamburguesa.ActualHeight / 2), barra).Y,
                             configuracion.TranslatePoint(new Point(0, configuracion.ActualHeight / 2), barra).Y, 1);

                Assert.False(menu.IsOpen);
                configuracion.IsChecked = true;
                Assert.True(menu.IsOpen);

                ((Button)principal.FindName("BtnUsuarios")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.IsType<UsuariosView>(contenido.Content);
                Assert.False(menu.IsOpen);
                Assert.False(configuracion.IsChecked);

                configuracion.IsChecked = true;
                ((Button)principal.FindName("BtnCopias")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.IsType<CopiasSeguridadView>(contenido.Content);
                Assert.False(menu.IsOpen);

                // Al volver a un módulo del menú lateral, ese módulo queda marcado
                ((Button)principal.FindName("BtnStock")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.IsType<StockView>(contenido.Content);
                principal.Close();
            });
        }

        [Fact]
        public void VistaPrevia_SeAbreConElDocumento()
        {
            EnHiloWpf(() =>
            {
                var comprobante = new ComprobantePedido
                {
                    Id = 1, Fecha = DateTime.Now, FechaEntrega = DateTime.Today, Cliente = "Ana Gómez", Total = 100,
                    Lineas = { new LineaComprobante { Producto = "Agua", Cantidad = 1, PrecioUnitario = 100 } }
                };
                var negocio = new DatosNegocio { Nombre = "Distribuidora" };
                var ventana = new VistaPreviaWindow("Comprobante", () => DocumentosImpresos.Comprobante(comprobante, negocio))
                {
                    Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };
                ventana.Show();
                ventana.UpdateLayout();
                Assert.Equal("Comprobante", ((TextBlock)ventana.FindName("TxtTitulo")).Text);
                var visor = (FlowDocumentPageViewer)ventana.FindName("Visor");
                Assert.NotNull(visor.Document);
                Assert.Equal("⬇ Descargar", ((Button)ventana.FindName("BtnDescargar")).Content);
                Assert.Null(ventana.FindName("BtnImprimir"));

                // Sin barra de zoom: la plantilla propia no tiene ningún control deslizante
                Assert.Empty(Buscar<System.Windows.Controls.Primitives.RangeBase>(visor));
                // Con una sola página no se muestran las flechas para pasar de página
                var paginas = (FrameworkElement)visor.Template.FindName("PanelPaginas", visor);
                Assert.Equal(1, visor.PageCount);
                Assert.Equal(Visibility.Collapsed, paginas.Visibility);
                ventana.Close();
            });
        }

        [Fact]
        public void SeccionesDelMenu_SePlieganYDespliegan()
        {
            EnHiloWpf(() =>
            {
                var principal = new MainWindow(new Vendedor { Id = 1, Usuario = "admin", Rol = "Administrador" })
                {
                    Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false,
                    WindowState = WindowState.Normal, WindowStartupLocation = WindowStartupLocation.Manual
                };
                principal.Show();
                var titulo = (System.Windows.Controls.Primitives.ToggleButton)principal.FindName("TituloPedidos");
                var grupo = (FrameworkElement)principal.FindName("GrupoPedidos");
                // Lo que ocupa la sección en el menú: dónde empieza el título de la sección siguiente
                var siguiente = (FrameworkElement)principal.FindName("TituloClientes");
                double Debajo() => siguiente.TranslatePoint(new Point(0, 0), titulo).Y - titulo.ActualHeight;
                principal.UpdateLayout();
                Assert.Equal("PEDIDOS", titulo.Content);
                Assert.True(titulo.IsChecked);
                Assert.True(Debajo() > 50);

                // Plegada: los módulos no ocupan lugar
                titulo.IsChecked = false;
                MainWindow.MostrarSeccion(grupo, false, animar: false);
                principal.UpdateLayout();
                Assert.True(Debajo() < 15, $"La sección plegada todavía ocupa {Debajo():0} de alto");

                // Al abrir uno de sus módulos (por ejemplo desde el Inicio) la sección se despliega sola
                ((Button)principal.FindName("BtnRegistrarPago")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(titulo.IsChecked);
                principal.Close();
            });
        }

        [Fact]
        public void Confirmacion_NoMuestraDatosVaciosYAcumulaAvisos()
        {
            var c = new Confirmacion("Prueba").Dato("Cliente", "Ana").Dato("Teléfono", "  ").Aviso("uno").Aviso(null).Aviso("dos");
            Assert.Equal(new[] { "Cliente" }, c.Datos.Select(d => d.Etiqueta));
            Assert.Equal("uno\ndos", c.TextoAviso);

            // La ventana se arma sin errores
            EnHiloWpf(() =>
            {
                var ventana = new ConfirmarWindow(c.Lineas(new[] { "1 × Agua" }).Total("Total: $ 10"));
                MostrarVentana(ventana, v => Assert.Equal("Prueba", ((TextBlock)v.FindName("TxtTitulo")).Text));
            });
        }

        [Fact]
        public void RegistrarCliente_ConDatosInvalidosNoPideConfirmarYSiNoSeConfirmaNoGuarda()
        {
            EnHiloWpf(() => Mostrar(new RegistrarClienteView(), vista =>
            {
                var anterior = Confirmacion.Responder;
                try
                {
                    int preguntas = 0;
                    Confirmacion.Responder = _ => { preguntas++; return false; };
                    var guardar = (Button)vista.FindName("BtnGuardar");

                    guardar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // vacío: se marcan los errores
                    Assert.Equal(0, preguntas);

                    ((TextBox)vista.FindName("TxtNombre")).Text = "Ana";
                    ((TextBox)vista.FindName("TxtApellido")).Text = "Gómez";
                    ((TextBox)vista.FindName("TxtDNI")).Text = "30111222";
                    ((TextBox)vista.FindName("TxtArea")).Text = "381";
                    ((TextBox)vista.FindName("TxtTelNumero")).Text = "4567890";
                    ((TextBox)vista.FindName("TxtCalle")).Text = "Córdoba";
                    ((TextBox)vista.FindName("TxtAltura")).Text = "123";
                    ((TextBox)vista.FindName("TxtLocalidad")).Text = "San Miguel de Tucumán";
                    ((ComboBox)vista.FindName("CmbProvincia")).SelectedItem = "Tucumán";
                    ((ComboBox)vista.FindName("CmbFormaPago")).SelectedIndex = 0;

                    guardar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.Equal(1, preguntas);
                    Assert.Equal("30111222", Confirmacion.Ultima.Valor("DNI"));
                }
                finally
                {
                    Confirmacion.Responder = anterior;
                }
            }));

            using var db = _bd.NuevoContexto();
            Assert.Empty(db.Clientes);   // "Volver a revisar": no se guardó
        }

        [Fact]
        public void Hamburguesa_OcultaYMuestraElMenu()
        {
            EnHiloWpf(() =>
            {
                var principal = new MainWindow(new Vendedor { Id = 1, Usuario = "admin", Rol = "Administrador" })
                {
                    Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false,
                    WindowState = WindowState.Normal, WindowStartupLocation = WindowStartupLocation.Manual
                };
                principal.Show();
                var menu = (FrameworkElement)principal.FindName("PanelMenu");
                var contenido = (FrameworkElement)principal.FindName("ContenidoPrincipal");
                principal.UpdateLayout();
                double anchoConMenu = contenido.ActualWidth;
                Assert.True(principal.MenuVisible);
                Assert.Equal(MainWindow.AnchoMenu, menu.ActualWidth, 1);

                principal.MostrarMenu(false, animar: false);
                principal.UpdateLayout();
                Assert.False(principal.MenuVisible);
                Assert.Equal(0, menu.ActualWidth, 1);
                Assert.Equal(anchoConMenu + MainWindow.AnchoMenu, contenido.ActualWidth, 1);   // el contenido usa el espacio

                principal.MostrarMenu(true, animar: false);
                principal.UpdateLayout();
                Assert.Equal(MainWindow.AnchoMenu, menu.ActualWidth, 1);
                principal.Close();
            });
        }

        [Fact]
        public void Usuarios_TieneElCambioDeLaContrasenaPropia()
        {
            EnHiloWpf(() => Mostrar(new UsuariosView(new Vendedor { Id = 1, Usuario = "admin" }), vista =>
            {
                Assert.Contains("admin", ((TextBlock)vista.FindName("TxtTituloContrasena")).Text);
                Assert.NotNull(vista.FindName("TxtActual"));
                Assert.NotNull(vista.FindName("BtnCambiarContrasena"));
            }));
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
                var columnas = ((DataGrid)vista.FindName("DgProductos")).Columns;
                Assert.Equal("Acciones", columnas.Last().Header);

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

        // ---------- Inicio: todo entra en la pantalla, sin barra para subir y bajar ----------

        // Espacio del Inicio en la pantalla más chica (notebook 1366 × 768, ventana maximizada con la barra de
        // tareas): el área de contenido mide 1366 − 250 (menú) de ancho y unos 637 de alto. Se deja un margen.
        public const double AnchoInicio = EscalaPantalla.AnchoBase - 250;
        public const double AltoInicio = 630;

        // Un Inicio "lleno": todas las listas con sus 5 filas, nombres largos e importes grandes
        private static ResumenInicio ResumenLleno()
        {
            var hoy = DateTime.Today;
            return new ResumenInicio
            {
                VentasHoy = 1_234_567.89m, VentasAyer = 987_654.32m, EfectivoHoy = 834_567.89m, TransferenciaHoy = 400_000m,
                PedidosPorPreparar = 128, PedidosEnPreparacion = 64, PedidosNuevosHoy = 32, EntregasPendientes = 256,
                ClientesConDeuda = 512, DeudaTotal = 9_876_543.21m, ProductosStockBajo = 48, ProductosSinStock = 12,
                PedidosRecientes = Enumerable.Range(1, ServicioInicio.FilasPorLista).Select(i => new PedidoReciente
                {
                    Id = 10000 + i, Cliente = "María Florencia Fernández Gutiérrez", Fecha = DateTime.Now,
                    Total = 1_234_567.89m, Estado = "EnDistribucion", ColorEstado = "#8FAFC4"
                }).ToList(),
                EntregasProximas = Enumerable.Range(1, ServicioInicio.FilasPorLista).Select(i => new EntregaProxima
                {
                    PedidoId = 10000 + i, Cliente = "María Florencia Fernández Gutiérrez",
                    Direccion = "Av. Presidente Néstor Kirchner 12345, Barrio San Martín", Fecha = hoy.AddDays(i - 2),
                    Estado = "EnPreparacion", EsHoy = i == 2, Atrasada = i == 1, ColorEstado = "#D9C27E"
                }).ToList(),
                Tareas = new List<TareaPendiente>
                {
                    new TareaPendiente { Nombre = "Pedidos por preparar", Cantidad = 128 },
                    new TareaPendiente { Nombre = "Pedidos en distribución", Cantidad = 256 },
                    new TareaPendiente { Nombre = "Pedidos sin pagar", Cantidad = 1024 },
                    new TareaPendiente { Nombre = "Clientes con deuda", Cantidad = 512 },
                    new TareaPendiente { Nombre = "Productos con stock bajo", Cantidad = 48 }
                },
                Ventas = Enumerable.Range(0, ServicioInicio.DiasDelGrafico).Select(i => new VentaDia
                {
                    Dia = hoy.AddDays(i - ServicioInicio.DiasDelGrafico + 1), Importe = 1_234_567m * (i + 1) / 7,
                    EsHoy = i == ServicioInicio.DiasDelGrafico - 1
                }).ToList(),
                StockBajo = Enumerable.Range(1, ServicioInicio.FilasPorLista).Select(i => new ProductoStockBajo
                {
                    Nombre = "Agua mineral sin gas 2,25 L - Villavicencio", Stock = i, StockMinimo = 100
                }).ToList(),
                MayoresDeudores = Enumerable.Range(1, ServicioInicio.FilasPorLista).Select(i => new ClienteDeudor
                {
                    Id = i, Nombre = "María Florencia Fernández Gutiérrez", Debe = 1_234_567.89m
                }).ToList()
            };
        }

        // Muestra el Inicio lleno en el espacio de la pantalla más chica (con o sin el aviso de la copia de seguridad)
        private static void MostrarInicioLleno(bool conAvisoCopia, Action<InicioView, ScrollViewer> verificar)
        {
            var admin = new Vendedor { Nombre = "Admin", Apellido = "Sistema", Usuario = "admin", Rol = "Administrador" };
            var vista = new InicioView(admin) { Width = AnchoInicio, Height = AltoInicio };
            Mostrar(vista, v =>
            {
                var inicio = (InicioView)v;
                typeof(InicioView).GetMethod("Mostrar", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .Invoke(inicio, new object[] { ResumenLleno() });
                ((FrameworkElement)inicio.FindName("PanelError")).Visibility = Visibility.Collapsed;
                ((TextBlock)inicio.FindName("TxtAvisoCopia")).Text = "⚠ Hace 365 días sin copia de seguridad.";
                ((FrameworkElement)inicio.FindName("PanelAvisoCopia")).Visibility = conAvisoCopia ? Visibility.Visible : Visibility.Collapsed;
                inicio.UpdateLayout();
                verificar(inicio, Buscar<ScrollViewer>(inicio).First());
            });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Inicio_LlenoEntraEnLaPantallaSinBarraNiTextosCortados(bool conAvisoCopia)
        {
            EnHiloWpf(() => MostrarInicioLleno(conAvisoCopia, (inicio, scroll) =>
            {
                Assert.True(scroll.ScrollableHeight == 0,
                    $"El Inicio mide {scroll.ExtentHeight:0} de alto y entran {scroll.ViewportHeight:0}: sobran {scroll.ScrollableHeight:0}");
                Assert.Equal(0, scroll.ScrollableWidth);

                // Ningún texto se corta ni se mete debajo de otro: cada uno entra en el lugar que tiene
                // (los nombres largos de las listas se acortan con "…", eso sí está permitido)
                var contenido = (FrameworkElement)inicio.FindName("PanelContenido");
                foreach (var texto in Buscar<TextBlock>(contenido).Where(t => t.IsVisible && t.TextTrimming == TextTrimming.None
                                                                           && t.TextWrapping == TextWrapping.NoWrap))
                {
                    double ancho = texto.ActualWidth;
                    texto.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Assert.True(texto.DesiredSize.Width - texto.Margin.Left - texto.Margin.Right <= ancho + 0.5,
                        $"\"{texto.Text}\" necesita {texto.DesiredSize.Width:0} de ancho y tiene {ancho:0}");
                }
                // Los textos de varias líneas no se pasan del alto que tienen
                foreach (var texto in Buscar<TextBlock>(contenido).Where(t => t.IsVisible && t.TextWrapping != TextWrapping.NoWrap))
                {
                    double alto = texto.ActualHeight;
                    texto.Measure(new Size(texto.ActualWidth + texto.Margin.Left + texto.Margin.Right, double.PositiveInfinity));
                    Assert.True(texto.DesiredSize.Height - texto.Margin.Top - texto.Margin.Bottom <= alto + 0.5,
                        $"\"{texto.Text}\" necesita {texto.DesiredSize.Height:0} de alto y tiene {alto:0}");
                }
                // Los botones (accesos y "Ver todos") se ven enteros
                foreach (var boton in Buscar<Button>(inicio).Where(b => b.IsVisible))
                {
                    double ancho = boton.ActualWidth;
                    boton.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Assert.True(boton.DesiredSize.Width - boton.Margin.Left - boton.Margin.Right <= ancho + 0.5,
                        $"\"{boton.Content}\" necesita {boton.DesiredSize.Width:0} y tiene {ancho:0}");
                }
            }));
        }

        // ---------- Todas las pantallas del menú en la notebook (1366 × 768) ----------

        private static UserControl CrearPantalla(string nombre) => nombre switch
        {
            "RegistrarPedido" => new RegistrarPedidoView(new Vendedor { Id = 1 }),
            "ModificarPedido" => new ModificarPedidoView(new Vendedor { Id = 1 }),
            "EstadoPedidos" => new ConsultarEstadoPedidoView(),
            "RegistrarPago" => new RegistrarPagoView(),
            "RegistrarCliente" => new RegistrarClienteView(),
            "Clientes" => new ClientesView(),
            "RegistrarCompra" => new RegistrarProductoView(),
            "Stock" => new StockView(),
            "Movimientos" => new MovimientosStockView(),
            "Compras" => new ComprasView(),
            "ReportesDeVentas" => new VentasView(),
            "Ganancias" => new RentabilidadView(),
            "Usuarios" => new UsuariosView(new Vendedor { Id = 1, Usuario = "admin" }),
            "Copias" => new CopiasSeguridadView(),
            _ => throw new ArgumentException(nombre)
        };

        // Textos que no entran en su lugar (sin contar el contenido de las celdas de las tablas,
        // que se acorta con "…" o se ve al ensanchar la columna)
        private static List<string> TextosCortados(FrameworkElement raiz)
        {
            var cortados = new List<string>();
            foreach (var texto in Buscar<TextBlock>(raiz).Where(t => t.IsVisible && t.TextTrimming == TextTrimming.None
                                                                    && t.TextWrapping == TextWrapping.NoWrap && t.Text.Length > 0))
            {
                DependencyObject padre = texto;
                bool enCelda = false;
                while (padre != null && padre != raiz)
                {
                    if (padre is DataGridCell || padre is ComboBox || padre is DatePicker) { enCelda = true; break; }
                    padre = System.Windows.Media.VisualTreeHelper.GetParent(padre);
                }
                if (enCelda)
                    continue;
                double ancho = texto.ActualWidth;
                texto.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double necesita = texto.DesiredSize.Width - texto.Margin.Left - texto.Margin.Right;
                if (necesita > ancho + 0.5)
                    cortados.Add($"\"{texto.Text}\" ({necesita:0} > {ancho:0})");
            }
            return cortados;
        }

        [Theory]
        [InlineData("RegistrarPedido")]
        [InlineData("ModificarPedido")]
        [InlineData("EstadoPedidos")]
        [InlineData("RegistrarPago")]
        [InlineData("RegistrarCliente")]
        [InlineData("Clientes")]
        [InlineData("RegistrarCompra")]
        [InlineData("Stock")]
        [InlineData("Movimientos")]
        [InlineData("Compras")]
        [InlineData("ReportesDeVentas")]
        [InlineData("Ganancias")]
        [InlineData("Usuarios")]
        [InlineData("Copias")]
        public void Pantalla_EnLaNotebookNoCortaTextos(string nombre)
        {
            EnHiloWpf(() =>
            {
                var vista = CrearPantalla(nombre);
                vista.Width = AnchoInicio;
                vista.Height = AltoInicio;
                Mostrar(vista, v =>
                {
                    var cortados = TextosCortados(v);
                    Assert.True(cortados.Count == 0, $"{nombre}: " + string.Join("; ", cortados));
                });
            });
        }

        // Los formularios y las pantallas con tablas entran sin barra para subir y bajar
        [Theory]
        [InlineData("RegistrarPedido")]
        [InlineData("ModificarPedido")]
        [InlineData("EstadoPedidos")]
        [InlineData("RegistrarPago")]
        [InlineData("RegistrarCliente")]
        [InlineData("Clientes")]
        [InlineData("RegistrarCompra")]
        [InlineData("Stock")]
        [InlineData("Movimientos")]
        [InlineData("Compras")]
        [InlineData("ReportesDeVentas")]
        [InlineData("Ganancias")]
        [InlineData("Copias")]
        public void Pantalla_EnLaNotebookEntraSinBarra(string nombre)
        {
            EnHiloWpf(() =>
            {
                var vista = CrearPantalla(nombre);
                vista.Width = AnchoInicio;
                vista.Height = AltoInicio;
                Mostrar(vista, v =>
                {
                    // Registrar pedido con un cliente de contado: también se ve "Cobro"
                    if (v.FindName("PanelCobro") is FrameworkElement cobro)
                    {
                        cobro.Visibility = Visibility.Visible;
                        v.UpdateLayout();
                    }
                    if (v.Content is ScrollViewer scroll)
                        Assert.True(scroll.ScrollableHeight == 0,
                            $"{nombre} mide {scroll.ExtentHeight:0} de alto y entran {scroll.ViewportHeight:0}: sobran {scroll.ScrollableHeight:0}");
                });
            });
        }
    }
}
