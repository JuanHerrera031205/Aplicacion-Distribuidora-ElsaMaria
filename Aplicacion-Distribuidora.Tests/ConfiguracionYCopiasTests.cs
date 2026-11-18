using System.IO;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    public class ConfiguracionTests : IDisposable
    {
        private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "PruebasConfig_" + Guid.NewGuid().ToString("N"));

        public ConfiguracionTests() => Directory.CreateDirectory(_carpeta);

        public void Dispose() => Directory.Delete(_carpeta, true);

        private string Archivo(string contenido)
        {
            var ruta = Path.Combine(_carpeta, ConfiguracionApp.NombreArchivo);
            File.WriteAllText(ruta, contenido);
            return ruta;
        }

        [Fact]
        public void Leer_AceptaComentariosYArmaLaCadenaDeConexion()
        {
            var configuracion = ConfiguracionApp.Leer(Archivo(@"
                // comentario
                { ""Servidor"": ""pc-caja"", ""Puerto"": 3307, ""Usuario"": ""ventas"",
                  ""Contrasena"": ""a;b'c"", ""BaseDeDatos"": ""Mi_Base"", }"));

            var cadena = new MySqlConnectionStringBuilder(configuracion.CadenaConexion());
            Assert.Equal("pc-caja", cadena.Server);
            Assert.Equal(3307u, cadena.Port);
            Assert.Equal("ventas", cadena.UserID);
            Assert.Equal("a;b'c", cadena.Password);   // una contraseña con ; no rompe la cadena
            Assert.Equal("Mi_Base", cadena.Database);
            Assert.Equal("Otra", new MySqlConnectionStringBuilder(configuracion.CadenaConexion("Otra")).Database);
        }

        [Fact]
        public void Leer_SinArchivo_ExplicaQueHayQueCrearlo()
        {
            var ex = Assert.Throws<ConfiguracionInvalidaException>(() =>
                ConfiguracionApp.Leer(Path.Combine(_carpeta, "no-existe.json")));
            Assert.Contains("configuracion.ejemplo.json", ex.Message);
        }

        [Theory]
        [InlineData(@"{ ""Servidor"": ""x"", ""Usuario"": ""u"" ", "error de escritura")]
        [InlineData(@"{ ""Servidor"": ""x"" }", "falta \"Usuario\"")]
        [InlineData(@"{ ""Servidor"": ""x"", ""Usuario"": ""u"", ""Puerto"": 0 }", "Puerto")]
        [InlineData(@"{ ""Servidor"": ""x"", ""Usuario"": ""u"", ""BaseDeDatos"": ""a; DROP"" }", "BaseDeDatos")]
        public void Leer_DatosInvalidos_DiceQueCorregir(string contenido, string esperado)
        {
            var ex = Assert.Throws<ConfiguracionInvalidaException>(() => ConfiguracionApp.Leer(Archivo(contenido)));
            Assert.Contains(esperado, ex.Message);
        }

        [Fact]
        public void Errores_ExplicaLosProblemasDeConfiguracionYDejaElDetalleDelResto()
        {
            var configuracion = new InvalidOperationException("envoltorio",
                new ConfiguracionInvalidaException("Falta el archivo X"));
            Assert.Equal("No se pudo cargar la caja: Falta el archivo X", Errores.Mensaje(configuracion, "cargar la caja"));

            var otro = new InvalidOperationException("algo raro");
            Assert.Null(Errores.Causa(otro));
            Assert.Contains("Detalle: algo raro", Errores.Mensaje(otro, "guardar"));
        }
    }

    [Collection("BaseDeDatos")]
    public class CopiasSeguridadTests : IDisposable
    {
        private readonly BaseDeDatosPruebas _bd;
        private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "PruebasCopias_" + Guid.NewGuid().ToString("N"));

        public CopiasSeguridadTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        public void Dispose()
        {
            if (Directory.Exists(_carpeta))
                Directory.Delete(_carpeta, true);
        }

        // Textos que podrían romper el archivo .sql si no se escaparan bien
        private const string NombreDificil = "O'Brien \\ \"Ñandú\" 😀";
        private const string DireccionDificil = "Calle 1;\nPiso 2\r\n-- no es comentario";

        private int CrearDatos()
        {
            var vendedor = _bd.CrearVendedor("vende");
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var producto = _bd.CrearProducto("P1", 1234.56m, 10);
            using var db = _bd.NuevoContexto();

            var c = db.Clientes.Single(x => x.Id == cliente.Id);
            c.Apellido = NombreDificil;
            c.Direccion = DireccionDificil;
            db.SaveChanges();

            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 3);
            var pedido = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Envio", detalles);
            ServicioPagos.Registrar(db, pedido.Id, "Efectivo", 100.25m);
            return pedido.Id;
        }

        [Fact]
        public void CopiaYRestauracion_DevuelvenExactamenteLosMismosDatos()
        {
            int pedidoId = CrearDatos();
            Pedido antes;
            using (var db = _bd.NuevoContexto())
                antes = db.Pedidos.Include(p => p.Cliente).Include(p => p.Detalles).Include(p => p.Pagos)
                    .AsNoTracking().Single(p => p.Id == pedidoId);

            string copia = ServicioCopias.Crear(_carpeta);
            Assert.True(ServicioCopias.EsCopiaDelPrograma(copia));
            Assert.Single(ServicioCopias.Listar(_carpeta));

            // Se pierden los datos...
            _bd.Limpiar();
            using (var db = _bd.NuevoContexto())
                Assert.Empty(db.Pedidos);

            // ...y se recuperan con la copia
            string previa = ServicioCopias.Restaurar(copia, _carpeta);
            Assert.True(File.Exists(previa));
            Assert.Equal(2, ServicioCopias.Listar(_carpeta).Count);

            using (var db = _bd.NuevoContexto())
            {
                var despues = db.Pedidos.Include(p => p.Cliente).Include(p => p.Detalles).Include(p => p.Pagos)
                    .Single(p => p.Id == pedidoId);
                Assert.Equal(NombreDificil, despues.Cliente.Apellido);
                Assert.Equal(DireccionDificil, despues.Cliente.Direccion);
                Assert.Equal(antes.Cliente.Saldo, despues.Cliente.Saldo);
                Assert.Equal(antes.Total, despues.Total);
                Assert.Equal(antes.Fecha, despues.Fecha);
                Assert.Equal(1234.56m, despues.Detalles.Single().PrecioUnitario);
                var pago = despues.Pagos.Single();
                Assert.Equal(100.25m, pago.Importe);
                Assert.False(pago.Anulado);
                Assert.Null(pago.FechaAnulacion);
                Assert.Equal(7, db.Productos.Single().Stock);
            }

            // La copia previa tiene la base vacía: restaurarla deja todo como estaba antes de restaurar
            ServicioCopias.Restaurar(previa, _carpeta);
            using (var db = _bd.NuevoContexto())
                Assert.Empty(db.Pedidos);
        }

        // El administrador abre Copias de seguridad desde el menú; el vendedor ni siquiera ve la sección
        [Fact]
        public void PantallaDeCopias_SeAbreDesdeElMenuDeAdministracion()
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    lock (typeof(System.Windows.Application))
                        ProteccionDatosReales.CrearApp();

                    var principal = new MainWindow(new Vendedor { Id = 1, Usuario = "admin", Rol = "Administrador" });
                    var boton = (System.Windows.Controls.Button)principal.FindName("BtnCopias");
                    boton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    var contenido = (System.Windows.Controls.ContentControl)principal.FindName("ContenidoPrincipal");
                    Assert.IsType<Aplicacion_Distribuidora.Views.CopiasSeguridadView>(contenido.Content);
                    principal.Close();

                    var vendedor = new MainWindow(new Vendedor { Id = 1, Usuario = "ven", Rol = "Vendedor" });
                    Assert.Equal(System.Windows.Visibility.Visible,
                        ((System.Windows.FrameworkElement)vendedor.FindName("SeccionAdministracion")).Visibility);
                    vendedor.Close();
                }
                catch (Exception ex) { error = ex; }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null)
                throw new Exception("Falló en el hilo de WPF", error);
        }

        [Fact]
        public void Restaurar_UnArchivoQueNoEsCopia_NoTocaLosDatos()
        {
            int pedidoId = CrearDatos();
            Directory.CreateDirectory(_carpeta);
            var otro = Path.Combine(_carpeta, "otro.sql");
            File.WriteAllText(otro, "DROP TABLE Pedidos;");

            Assert.Throws<InvalidOperationException>(() => ServicioCopias.Restaurar(otro, _carpeta));

            using var db = _bd.NuevoContexto();
            Assert.True(db.Pedidos.Any(p => p.Id == pedidoId));
        }
    
    // Las pruebas nunca escriben en la carpeta de copias de verdad ni encienden las copias automáticas
    public class ProteccionDeCopiasTests
    {
        [Fact]
        public void LasPruebasUsanUnaCarpetaDeCopiasTemporal()
        {
            Assert.Equal(ProteccionDatosReales.CarpetaCopias, ServicioCopias.Carpeta);
            Assert.StartsWith(Path.GetTempPath(), ServicioCopias.Carpeta);
            Assert.NotEqual(ServicioCopias.CarpetaPorDefecto, ServicioCopias.Carpeta);
            Assert.False(App.EsElPrograma);
        }
    }
}
}
