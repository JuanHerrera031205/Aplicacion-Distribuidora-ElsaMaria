using System.IO;
using System.Windows;
using Aplicacion_Distribuidora.Services;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Crea una base de datos SEPARADA para las pruebas (DBDistribuidora_Pruebas) en el mismo
    // servidor MySQL. Nunca toca DBDistribuidora. Se borra al terminar las pruebas.
    public class BaseDeDatosPruebas : IDisposable
    {
        // Mismo servidor que el programa (ver AppDbContext), otra base de datos
        private static readonly string ConnectionString = AppDbContext.Conexion("DBDistribuidora_Pruebas");

        private readonly DbContextOptions<AppDbContext> _opciones;

        public BaseDeDatosPruebas()
        {
            // Las pantallas crean su propio AppDbContext: también tienen que usar la base de pruebas
            AppDbContext.CadenaConexion = ConnectionString;

            // Las pantallas piden confirmar antes de guardar: en las pruebas se confirma solo (sin abrir ventanas)
            Aplicacion_Distribuidora.Views.Confirmacion.Responder = _ => true;

            _opciones = new DbContextOptionsBuilder<AppDbContext>()
                .UseMySql(ConnectionString, ServerVersion.AutoDetect(ConnectionString))
                .Options;

            using var db = NuevoContexto();
            db.Database.EnsureDeleted();
            db.Database.EnsureCreated();
        }

        public AppDbContext NuevoContexto() => new AppDbContext(_opciones);

        // Deja las tablas vacías para que cada prueba empiece de cero
        public void Limpiar()
        {
            using var db = NuevoContexto();
            db.MovimientosStock.ExecuteDelete();
            db.Pagos.ExecuteDelete();
            db.DetallesPedido.ExecuteDelete();
            db.Pedidos.ExecuteDelete();
            db.DetallesCompra.ExecuteDelete();
            db.Compras.ExecuteDelete();
            db.Clientes.ExecuteDelete();
            db.Productos.ExecuteDelete();
            db.Vendedores.ExecuteDelete();
        }

        public Vendedor CrearVendedor(string usuario)
        {
            using var db = NuevoContexto();
            var vendedor = new Vendedor
            {
                Nombre = usuario, Apellido = "Prueba", DNI = "1", Usuario = usuario,
                Contrasena = "x", Rol = "Vendedor"
            };
            db.Vendedores.Add(vendedor);
            db.SaveChanges();
            return vendedor;
        }

        // El DNI no se puede repetir en la base: cada cliente de prueba recibe uno distinto
        private int _ultimoDni;

        public Cliente CrearCliente(string nombre, string formaDePago, decimal saldo = 0)
        {
            using var db = NuevoContexto();
            var cliente = new Cliente
            {
                Nombre = nombre, Apellido = "Prueba", Direccion = "Calle 1", Telefono = "123",
                DNI = (++_ultimoDni).ToString(), FormaDePago = formaDePago, Saldo = saldo
            };
            db.Clientes.Add(cliente);
            db.SaveChanges();
            return cliente;
        }

        public Producto CrearProducto(string codigo, decimal precio, int stock)
        {
            using var db = NuevoContexto();
            var producto = new Producto
            {
                Codigo = codigo, Nombre = $"Producto {codigo}", Marca = "Marca",
                Categoria = "Otro", Precio = precio, Stock = stock, Activo = true
            };
            db.Productos.Add(producto);
            db.SaveChanges();
            return producto;
        }

        public void Dispose()
        {
            using var db = NuevoContexto();
            db.Database.EnsureDeleted();
        }
    }

    // Todas las clases que usan la base de prueba van en esta colección,
    // así xUnit no las corre en paralelo sobre las mismas tablas
    // Se ejecuta apenas se cargan las pruebas, antes que cualquiera de ellas: las copias de seguridad que se
    // hagan durante las pruebas van a una carpeta temporal, nunca a la carpeta de copias de verdad
    internal static class ProteccionDatosReales
    {
        public static readonly string CarpetaCopias =
            Path.Combine(Path.GetTempPath(), "distribuidora-pruebas-copias-" + Environment.ProcessId);

        [System.Runtime.CompilerServices.ModuleInitializer]
        internal static void Proteger()
        {
            // Las pruebas ven los importes igual que el programa ("$ 1.234,56"), sea cual sea el idioma de Windows
            Cultura.Aplicar();
            ServicioCopias.CarpetaFija = CarpetaCopias;
            AppDomain.CurrentDomain.ProcessExit += (s, e) =>
            {
                try { if (Directory.Exists(CarpetaCopias)) Directory.Delete(CarpetaCopias, true); }
                catch (IOException) { }
            };
        }

        // La App del programa con sus estilos (su arranque no hace nada dentro de las pruebas: ver App.EsElPrograma)
        public static void CrearApp()
        {
            if (Application.Current != null)
                return;
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
        }
    }

    [CollectionDefinition("BaseDeDatos")]
    public class ColeccionBaseDeDatos : ICollectionFixture<BaseDeDatosPruebas>
    {
    }
}
