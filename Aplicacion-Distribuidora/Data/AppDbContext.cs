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
        public DbSet<MovimientoStock> MovimientosStock { get; set; }
        public DbSet<Proveedor> Proveedores { get; set; }
        public DbSet<Compra> Compras { get; set; }
        public DbSet<DetalleCompra> DetallesCompra { get; set; }
        public DbSet<Gasto> Gastos { get; set; }
        public DbSet<CierreCaja> CierresCaja { get; set; }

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

            // Historial de stock. Se borra solo junto con su producto (que se elimina únicamente si nunca se
            // vendió, o sea, si se registró por error). Pedidos y cuentas no se borran: la base lo impide.
            var movimiento = modelBuilder.Entity<MovimientoStock>();
            movimiento.HasOne(m => m.Producto).WithMany().HasForeignKey(m => m.ProductoId).OnDelete(DeleteBehavior.Cascade);
            movimiento.HasOne(m => m.Pedido).WithMany().HasForeignKey(m => m.PedidoId).OnDelete(DeleteBehavior.Restrict);
            movimiento.HasOne(m => m.Vendedor).WithMany().HasForeignKey(m => m.VendedorId).OnDelete(DeleteBehavior.Restrict);
            movimiento.Property(m => m.Tipo).HasMaxLength(30);
            movimiento.Property(m => m.Motivo).HasMaxLength(60);
            movimiento.Property(m => m.Observacion).HasMaxLength(200);
            movimiento.HasIndex(m => m.Fecha);
            movimiento.HasOne(m => m.Compra).WithMany().HasForeignKey(m => m.CompraId).OnDelete(DeleteBehavior.Restrict);

            // Listas de precios y fecha de entrega
            modelBuilder.Entity<Cliente>().Property(c => c.ListaPrecios).HasMaxLength(20).HasDefaultValue(ListasPrecios.Minorista);
            // Proveedores y compras. Un proveedor o un producto con compras no se borra (se da de baja);
            // las líneas de una compra sí se borran con la compra.
            modelBuilder.Entity<Proveedor>().Property(p => p.Nombre).HasMaxLength(100);
            modelBuilder.Entity<Proveedor>().Property(p => p.Telefono).HasMaxLength(40);
            modelBuilder.Entity<Proveedor>().Property(p => p.Cuit).HasMaxLength(20);
            modelBuilder.Entity<Proveedor>().Property(p => p.Observaciones).HasMaxLength(300);
            modelBuilder.Entity<Compra>().HasOne(c => c.Proveedor).WithMany(p => p.Compras).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Compra>().HasOne(c => c.Vendedor).WithMany().OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Compra>().Property(c => c.Comprobante).HasMaxLength(50);
            modelBuilder.Entity<Compra>().HasIndex(c => c.Fecha);
            modelBuilder.Entity<Compra>().HasOne(c => c.Pago).WithMany().HasForeignKey(c => c.GastoId).OnDelete(DeleteBehavior.SetNull);
            modelBuilder.Entity<DetalleCompra>().HasOne(d => d.Compra).WithMany(c => c.Detalles).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<DetalleCompra>().HasOne(d => d.Producto).WithMany().OnDelete(DeleteBehavior.Restrict);

            // Caja: gastos y apertura / cierre (uno por día)
            modelBuilder.Entity<Gasto>().Property(g => g.Categoria).HasMaxLength(60);
            modelBuilder.Entity<Gasto>().Property(g => g.Descripcion).HasMaxLength(200);
            modelBuilder.Entity<Gasto>().Property(g => g.MetodoPago).HasMaxLength(20);
            modelBuilder.Entity<Gasto>().HasOne(g => g.Vendedor).WithMany().OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Gasto>().HasIndex(g => g.Fecha);
            modelBuilder.Entity<CierreCaja>().HasIndex(c => c.Dia).IsUnique();
            modelBuilder.Entity<CierreCaja>().Property(c => c.Observacion).HasMaxLength(200);
            modelBuilder.Entity<CierreCaja>().HasOne(c => c.Vendedor).WithMany().OnDelete(DeleteBehavior.Restrict);
        }
    }
}
