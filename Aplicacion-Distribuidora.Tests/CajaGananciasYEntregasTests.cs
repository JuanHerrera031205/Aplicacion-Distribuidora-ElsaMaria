using System.IO;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Aplicacion_Distribuidora.Views;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Ganancias: venta menos costo
    [Collection("BaseDeDatos")]
    public class GananciasTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public GananciasTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private Producto Producto(string codigo, decimal precio, decimal costo)
        {
            var producto = _bd.CrearProducto(codigo, precio, 100);
            using var db = _bd.NuevoContexto();
            db.Productos.Find(producto.Id).Costo = costo;
            db.SaveChanges();
            return db.Productos.Find(producto.Id);
        }

        private int Vender(Producto producto, int cantidad, Vendedor vendedor, Cliente cliente)
        {
            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, producto, cantidad);
            using var db = _bd.NuevoContexto();
            return ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", lineas).Id;
        }

        [Fact]
        public void Ganancia_PorProductoSinCancelados()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var agua = Producto("A1", 100, 60);
            var soda = Producto("B1", 50, 0);      // sin costo cargado

            Vender(agua, 3, vendedor, cliente);
            Vender(soda, 2, vendedor, cliente);
            int cancelado = Vender(agua, 10, vendedor, cliente);
            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Cancelar(db, cancelado);

            using var verificar = _bd.NuevoContexto();
            var r = ServicioRentabilidad.Calcular(verificar, DateTime.Today, DateTime.Today);

            Assert.Equal(400, r.Ventas);           // 3 × 100 + 2 × 50
            Assert.Equal(180, r.Costo);            // 3 × 60
            Assert.Equal(220, r.Ganancia);
            Assert.Equal(55, r.Margen);
            Assert.Equal(1, r.ProductosSinCosto);

            var filaAgua = r.Productos.Single(p => p.ProductoId == agua.Id);
            Assert.Equal(3, filaAgua.Unidades);
            Assert.Equal(120, filaAgua.Ganancia);
            Assert.Equal(40, filaAgua.Margen);
            Assert.True(r.Productos.Single(p => p.ProductoId == soda.Id).SinCosto);

            // Por categoría
            var otra = ServicioRentabilidad.Calcular(verificar, DateTime.Today, DateTime.Today, "Bebidas");
            Assert.Empty(otra.Productos);

            // Otro período: nada
            Assert.Empty(ServicioRentabilidad.Calcular(verificar, DateTime.Today.AddDays(-10), DateTime.Today.AddDays(-5)).Productos);
        }
    }

    // Ganancias: un producto vendido sin costo deja de aparecer "sin costo" cuando se le carga el costo después
    [Collection("BaseDeDatos")]
    public class CostoCargadoDespuesTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public CostoCargadoDespuesTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private void Vender(Producto producto, int cantidad)
        {
            var vendedor = _bd.CrearVendedor("v" + Guid.NewGuid().ToString("N")[..8]);
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, producto, cantidad);
            using var db = _bd.NuevoContexto();
            ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", lineas);
        }

        private Rentabilidad Hoy()
        {
            using var db = _bd.NuevoContexto();
            return ServicioRentabilidad.Calcular(db, DateTime.Today, DateTime.Today);
        }

        [Fact]
        public void AlEditarElCosto_SeCompletaEnLasVentasQueNoLoTenian()
        {
            var agua = _bd.CrearProducto("A1", 100, 50);   // sin costo
            Vender(agua, 3);
            Vender(agua, 2);
            Assert.Equal(1, Hoy().ProductosSinCosto);

            using (var db = _bd.NuevoContexto())
                ServicioProductos.Editar(db, agua.Id, new DatosProducto
                {
                    Nombre = agua.Nombre, Marca = agua.Marca, Categoria = agua.Categoria,
                    Precio = 100, StockMinimo = 5, Costo = 60
                });

            var r = Hoy();
            Assert.Equal(0, r.ProductosSinCosto);    // el aviso desaparece
            Assert.Equal(300, r.Costo);              // 5 × 60
            Assert.Equal(200, r.Ganancia);

            // Un aumento de costo posterior no cambia lo que ya se vendió con costo
            using (var db = _bd.NuevoContexto())
                ServicioProductos.Editar(db, agua.Id, new DatosProducto
                {
                    Nombre = agua.Nombre, Marca = agua.Marca, Categoria = agua.Categoria,
                    Precio = 100, StockMinimo = 5, Costo = 80
                });
            Assert.Equal(300, Hoy().Costo);
        }

        [Fact]
        public void AlComprarConCosto_SeCompletaEnLasVentasQueNoLoTenian()
        {
            List<Producto> productos;
            using (var db = _bd.NuevoContexto())
                productos = ServicioProductos.RegistrarIngreso(db, new List<IngresoProductoTemp>
                {
                    new IngresoProductoTemp { Nombre = "Soda", Marca = "X", Categoria = "Otro", Precio = 50, Cantidad = 10, Costo = 0 }
                });
            Vender(productos.Single(), 4);
            Assert.Equal(1, Hoy().ProductosSinCosto);

            using (var db = _bd.NuevoContexto())
                ServicioProductos.RegistrarIngreso(db, new List<IngresoProductoTemp>
                {
                    new IngresoProductoTemp { Nombre = "Soda", Marca = "X", Categoria = "Otro", Precio = 50, Cantidad = 6, Costo = 30 }
                });

            var r = Hoy();
            Assert.Equal(0, r.ProductosSinCosto);
            Assert.Equal(120, r.Costo);              // 4 × 30
        }
    }

    // Fecha de entrega programada
    [Collection("BaseDeDatos")]
    public class FechaDeEntregaTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public FechaDeEntregaTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private int Registrar(DateTime? entrega)
        {
            var vendedor = _bd.CrearVendedor("v" + Guid.NewGuid().ToString("N")[..8]);
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var producto = _bd.CrearProducto("P" + Guid.NewGuid().ToString("N")[..8], 100, 10);
            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, producto, 1);
            using var db = _bd.NuevoContexto();
            return ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Envio", lineas, null, entrega).Id;
        }

        [Fact]
        public void PorDefectoSeEntregaHoyYNoPuedeSerUnDiaPasado()
        {
            int id = Registrar(null);
            using (var db = _bd.NuevoContexto())
                Assert.Equal(DateTime.Today, db.Pedidos.Find(id).FechaEntrega);

            Assert.Contains("anterior a hoy", Assert.Throws<InvalidOperationException>(() => Registrar(DateTime.Today.AddDays(-1))).Message);
        }

        [Fact]
        public void SeGuardaSoloElDiaYSePuedeCambiarAlModificar()
        {
            int id = Registrar(DateTime.Today.AddDays(2).AddHours(15));
            using (var db = _bd.NuevoContexto())
                Assert.Equal(DateTime.Today.AddDays(2), db.Pedidos.Find(id).FechaEntrega);

            using (var db = _bd.NuevoContexto())
            {
                var pedido = db.Pedidos.Include(p => p.Detalles).ThenInclude(d => d.Producto).Single(p => p.Id == id);
                var lineas = ServicioPedidos.LineasDelPedido(pedido);
                // Solo cambiar la fecha ya es un cambio
                ServicioPedidos.Modificar(db, id, "Envio", lineas, null, DateTime.Today.AddDays(5));
            }
            using (var db = _bd.NuevoContexto())
                Assert.Equal(DateTime.Today.AddDays(5), db.Pedidos.Find(id).FechaEntrega);
        }

        // La dirección de entrega es opcional y solo se guarda en los envíos
        [Theory]
        [InlineData("Envio", "  Belgrano 450  ", "Belgrano 450")]
        [InlineData("Envio", "   ", null)]
        [InlineData("Envio", null, null)]
        [InlineData("Retiro", "Belgrano 450", null)]
        public void DireccionDeEntrega_EsOpcionalYSoloParaEnvios(string tipoEntrega, string escrita, string guardada)
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 1);
            int id;
            using (var db = _bd.NuevoContexto())
                id = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, tipoEntrega, detalles, direccionEntrega: escrita).Id;

            using var verificar = _bd.NuevoContexto();
            var pedido = verificar.Pedidos.Include(p => p.Cliente).Single(p => p.Id == id);
            Assert.Equal(guardada, pedido.DireccionEntrega);
            // Sin dirección propia, el envío va a la del cliente
            Assert.Equal(guardada ?? cliente.Direccion, pedido.DireccionDeEnvio);
        }

        [Fact]
        public void ElInicioOrdenaLasEntregasPorDiaYMarcaLasAtrasadas()
        {
            int manana = Registrar(DateTime.Today.AddDays(1));
            int hoy = Registrar(DateTime.Today);
            int atrasado = Registrar(DateTime.Today);
            using (var db = _bd.NuevoContexto())
            {
                db.Pedidos.Find(atrasado).FechaEntrega = DateTime.Today.AddDays(-2);
                db.SaveChanges();
            }

            using var verificar = _bd.NuevoContexto();
            var entregas = ServicioInicio.EntregasProximas(verificar, DateTime.Today);
            Assert.Equal(new[] { atrasado, hoy, manana }, entregas.Select(e => e.PedidoId));
            Assert.True(entregas[0].Atrasada);
            Assert.StartsWith("Atrasado", entregas[0].FechaTexto);
            Assert.Equal("Hoy", entregas[1].FechaTexto);

            var fila = new FilaPedido { Estado = "Registrado", FechaEntrega = DateTime.Today.AddDays(-1) };
            Assert.True(fila.EntregaAtrasada);
            Assert.False(new FilaPedido { Estado = "Entregado", FechaEntrega = DateTime.Today.AddDays(-1) }.EntregaAtrasada);
        }
    }

    // Copias de seguridad automáticas (en una carpeta temporal, nunca en la de verdad)
    [Collection("BaseDeDatos")]
    public class CopiasAutomaticasTests : IDisposable
    {
        private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "copias-automaticas-" + Guid.NewGuid().ToString("N"));

        public CopiasAutomaticasTests(BaseDeDatosPruebas bd)
        {
            bd.Limpiar();
        }

        public void Dispose()
        {
            if (Directory.Exists(_carpeta))
                Directory.Delete(_carpeta, true);
        }

        [Fact]
        public void SinActivarNoHaceNada()
        {
            Assert.False(ServicioCopias.AutomaticasActivadas);   // las pruebas nunca hacen copias solas
            Assert.Null(ServicioCopias.CopiaAutomatica(false, _carpeta));
            Assert.False(Directory.Exists(_carpeta));
        }

        [Fact]
        public void HaceLaCopiaYSoloSiHaceFaltaNoRepite()
        {
            string primera = ServicioCopias.CopiaAutomatica(false, _carpeta, forzar: true);
            Assert.NotNull(primera);
            Assert.True(ServicioCopias.EsCopiaDelPrograma(primera));
            Assert.Contains(ServicioCopias.SufijoAutomatica, Path.GetFileName(primera));

            // Hay una copia reciente: al iniciar sesión no se hace otra
            Assert.Null(ServicioCopias.CopiaAutomatica(true, _carpeta, forzar: true));
            // Al cerrar, sí
            Assert.NotNull(ServicioCopias.CopiaAutomatica(false, _carpeta, forzar: true));
        }

        [Fact]
        public void GuardaSoloLasUltimasAutomaticasYNuncaBorraLasManuales()
        {
            Directory.CreateDirectory(_carpeta);
            string manual = Path.Combine(_carpeta, "copia-manual.sql");
            File.WriteAllText(manual, ServicioCopias.Marca);
            File.SetLastWriteTime(manual, DateTime.Now.AddYears(-1));
            for (int i = 0; i < ServicioCopias.CopiasAutomaticasAGuardar + 5; i++)
            {
                string ruta = Path.Combine(_carpeta, $"copia-{i:D3}{ServicioCopias.SufijoAutomatica}.sql");
                File.WriteAllText(ruta, ServicioCopias.Marca);
                File.SetLastWriteTime(ruta, DateTime.Now.AddDays(-100 + i));
            }

            ServicioCopias.BorrarAutomaticasViejas(_carpeta);

            var quedan = ServicioCopias.Listar(_carpeta);
            Assert.Equal(ServicioCopias.CopiasAutomaticasAGuardar, quedan.Count(ServicioCopias.EsAutomatica));
            Assert.True(File.Exists(manual));
            Assert.DoesNotContain(quedan, c => c.Archivo == "copia-000-automatica.sql");   // las más viejas se borran
        }
    }
}
