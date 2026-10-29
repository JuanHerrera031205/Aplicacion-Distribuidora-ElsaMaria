using Microsoft.EntityFrameworkCore;
using Aplicacion_Distribuidora.Models;

namespace Aplicacion_Distribuidora.Data
{
    public class AppDbContext : DbContext
    {
        public DbSet<Cliente> Clientes { get; set; }
        public DbSet<Producto> Productos { get; set; }
        public DbSet<Pedido> Pedidos { get; set; }
        public DbSet<DetallePedido> DetallesPedido { get; set; }
        public DbSet<Vendedor> Vendedores { get; set; }
        public DbSet<Pago> Pagos { get; set; }

        public AppDbContext()
        {
        }

        // Permite usar otra base de datos (por ejemplo, la de las pruebas automáticas)
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        // Servidor, usuario y contraseña de MySQL: se leen de configuracion.json (también los usan las pruebas)
        public static string BaseDelPrograma => ConfiguracionApp.Cargada.BaseDeDatos;

        public static string Conexion(string baseDeDatos) => ConfiguracionApp.Cargada.CadenaConexion(baseDeDatos);

        // Base a la que se conectan las pantallas. Solo las pruebas automáticas la pueden cambiar (por la
        // base de pruebas, para no tocar nunca los datos reales): el resto del programa solo la lee.
        // Se arma recién cuando se usa: si falta la configuración, el error aparece al conectarse (con su mensaje).
        private static string _cadenaConexion;
        public static string CadenaConexion
        {
            get => _cadenaConexion ??= Conexion(BaseDelPrograma);
            internal set => _cadenaConexion = value;
        }

        // La versión de MySQL se averigua una sola vez (requiere conectarse al servidor),
        // en lugar de cada vez que se crea un AppDbContext
        private static readonly Lazy<ServerVersion> VersionServidor =
            new Lazy<ServerVersion>(() => ServerVersion.AutoDetect(CadenaConexion));

        // Cambios de la estructura de la base (migraciones) que esta versión del programa necesita y que la base
        // todavía no tiene. Con alguno pendiente las pantallas fallan (por ejemplo, "Unknown column"), así que
        // se controla al iniciar sesión y no se deja entrar hasta que la base esté actualizada.
        public static List<string> CambiosPendientes(AppDbContext db) =>
            db.Database.GetPendingMigrations()
                .Select(m => m.Contains('_') ? m[(m.IndexOf('_') + 1)..] : m)   // "20261028_Nombre" -> "Nombre"
                .ToList();

        protected override void OnConfiguring(DbContextOptionsBuilder options)
        {
            if (options.IsConfigured)
                return;

            options.UseMySql(CadenaConexion, VersionServidor.Value);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Borrar un cliente, un vendedor o un producto nunca borra pedidos ni pagos: la base lo impide.
            // (Antes todo se borraba en cascada.) Las líneas de un pedido sí se borran junto con el pedido.
            modelBuilder.Entity<Pedido>().HasOne(p => p.Cliente).WithMany(c => c.Pedidos).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Pedido>().HasOne(p => p.Vendedor).WithMany(v => v.Pedidos).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Pago>().HasOne(p => p.Pedido).WithMany(p => p.Pagos).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<DetallePedido>().HasOne(d => d.Producto).WithMany(p => p.Detalles).OnDelete(DeleteBehavior.Restrict);

            // Datos que no se pueden repetir. El programa ya lo controla; esto lo asegura también en la base.
            modelBuilder.Entity<Cliente>().Property(c => c.DNI).HasMaxLength(20);
            modelBuilder.Entity<Cliente>().HasIndex(c => c.DNI).IsUnique();

            modelBuilder.Entity<Producto>().Property(p => p.Codigo).HasMaxLength(40);
            modelBuilder.Entity<Producto>().HasIndex(p => p.Codigo).IsUnique();

            modelBuilder.Entity<Vendedor>().Property(v => v.Usuario).HasMaxLength(50);
            modelBuilder.Entity<Vendedor>().HasIndex(v => v.Usuario).IsUnique();
        }
    }
}
