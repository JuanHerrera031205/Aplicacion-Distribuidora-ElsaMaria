using System.IO;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Aplicacion_Distribuidora.Views;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Gastos, apertura y cierre de caja
    [Collection("BaseDeDatos")]
    public class ArqueoDeCajaTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public ArqueoDeCajaTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private void Cobro(decimal importe, string metodo)
        {
            var vendedor = _bd.CrearVendedor("v" + Guid.NewGuid().ToString("N")[..8]);
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("P" + Guid.NewGuid().ToString("N")[..8], importe, 10);
            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, producto, 1);
            using var db = _bd.NuevoContexto();
            ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", lineas, metodo);
        }

        private static DatosGasto Gasto(decimal importe, string metodo = "Efectivo", string categoria = "Alquiler") =>
            new DatosGasto { Dia = DateTime.Today, Categoria = categoria, Importe = importe, MetodoPago = metodo };

        [Fact]
        public void LosGastosSeRestanDelSaldoPeroNoDeLasVentas()
        {
            Cobro(1000, "Efectivo");
            Cobro(500, "Transferencia");
            using (var db = _bd.NuevoContexto())
            {
                ServicioCaja.RegistrarGasto(db, Gasto(300), null);
                ServicioCaja.RegistrarGasto(db, Gasto(100, "Transferencia", ServicioCaja.PagoProveedor), null);
            }

            using var verificar = _bd.NuevoContexto();
            var caja = CajaDelDia.Armar(verificar, DateTime.Today);
            Assert.Equal(1500, caja.Neto());               // ventas (lo que muestra el gráfico del Inicio)
            Assert.Equal(400, caja.Gastado());
            Assert.Equal(0, caja.Devuelto());
            Assert.Equal(1100, caja.Saldo());
            Assert.Equal(700, caja.Saldo("Efectivo"));
            Assert.Equal(2, caja.Movimientos.Count(m => m.EsGasto));
            Assert.All(caja.Movimientos.Where(m => m.EsGasto), m => Assert.Null(m.PedidoId));
        }

        [Fact]
        public void Cierre_CalculaLaDiferenciaConElEfectivoInicial()
        {
            Cobro(1000, "Efectivo");
            using (var db = _bd.NuevoContexto())
            {
                ServicioCaja.RegistrarGasto(db, Gasto(200), null);
                ServicioCaja.Abrir(db, DateTime.Today, 5000, null);
            }

            CajaDelDia caja;
            using (var db = _bd.NuevoContexto())
                caja = ServicioCaja.Cerrar(db, DateTime.Today, 5750, "faltó cambio", null);

            Assert.Equal(5800, caja.EfectivoEsperado);   // 5000 + 1000 - 200
            Assert.Equal(-50, caja.Diferencia);
            Assert.True(caja.Cerrada);
            Assert.Equal("faltó cambio", caja.Apertura.Observacion);

            // Cerrada: no se cargan gastos ni se vuelve a cerrar
            using (var db = _bd.NuevoContexto())
            {
                Assert.Contains("cerrada", Assert.Throws<InvalidOperationException>(() => ServicioCaja.RegistrarGasto(db, Gasto(10), null)).Message);
                Assert.Throws<InvalidOperationException>(() => ServicioCaja.Cerrar(db, DateTime.Today, 1, "", null));
                ServicioCaja.Reabrir(db, DateTime.Today);
                ServicioCaja.RegistrarGasto(db, Gasto(10), null);
            }

            using var verificar = _bd.NuevoContexto();
            Assert.False(CajaDelDia.Armar(verificar, DateTime.Today).Cerrada);
        }

        [Fact]
        public void ElEfectivoInicialSugeridoEsLoQueSeContoAlCerrarElDiaAnterior()
        {
            var ayer = DateTime.Today.AddDays(-1);
            using (var db = _bd.NuevoContexto())
            {
                Assert.Equal(0, ServicioCaja.EfectivoInicialSugerido(db, DateTime.Today));
                ServicioCaja.Abrir(db, ayer, 1000, null);
                ServicioCaja.Cerrar(db, ayer, 3200, "", null);
                Assert.Equal(3200, ServicioCaja.EfectivoInicialSugerido(db, DateTime.Today));

                // Cerrar sin haber abierto: se abre sola con lo sugerido
                var hoy = ServicioCaja.Cerrar(db, DateTime.Today, 3200, "", null);
                Assert.Equal(3200, hoy.EfectivoInicial);
                Assert.Equal(0, hoy.Diferencia);
            }
        }

        [Theory]
        [InlineData("", 100, "Efectivo")]            // sin categoría
        [InlineData("Otro", 100, "Efectivo")]        // "Otro" sin descripción
        [InlineData("Alquiler", 0, "Efectivo")]      // sin importe
        [InlineData("Alquiler", 100, "Cheque")]      // método desconocido
        public void Gasto_DatosInvalidos(string categoria, decimal importe, string metodo)
        {
            using var db = _bd.NuevoContexto();
            Assert.Throws<InvalidOperationException>(() =>
                ServicioCaja.RegistrarGasto(db, new DatosGasto { Categoria = categoria, Importe = importe, MetodoPago = metodo }, null));
            Assert.Empty(db.Gastos);
        }

        [Fact]
        public void GastoDeUnDiaAnterior_QuedaEnEseDiaYSePuedeEliminar()
        {
            var ayer = DateTime.Today.AddDays(-1);
            Gasto gasto;
            using (var db = _bd.NuevoContexto())
                gasto = ServicioCaja.RegistrarGasto(db,
                    new DatosGasto { Dia = ayer, Categoria = "Otro", Descripcion = "Cerrajero", Importe = 900, MetodoPago = "Efectivo" }, null);

            using (var db = _bd.NuevoContexto())
            {
                Assert.Equal(900, CajaDelDia.Armar(db, ayer).Gastado());
                Assert.Equal(0, CajaDelDia.Armar(db, DateTime.Today).Gastado());
                Assert.Equal("Otro: Cerrajero", CajaDelDia.Armar(db, ayer).Movimientos.Single().Cliente);
                ServicioCaja.EliminarGasto(db, gasto.Id);
            }
            using var verificar = _bd.NuevoContexto();
            Assert.Empty(verificar.Gastos);
        }
    }

    // Ganancias: venta menos costo, menos gastos del negocio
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
        public void Ganancia_PorProductoSinCanceladosYConGastos()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var agua = Producto("A1", 100, 60);
            var soda = Producto("B1", 50, 0);      // sin costo cargado

            Vender(agua, 3, vendedor, cliente);
            Vender(soda, 2, vendedor, cliente);
            int cancelado = Vender(agua, 10, vendedor, cliente);
            using (var db = _bd.NuevoContexto())
            {
                ServicioPedidos.Cancelar(db, cancelado);
                ServicioCaja.RegistrarGasto(db, new DatosGasto { Categoria = "Alquiler", Importe = 40, MetodoPago = "Efectivo" }, null);
                // No son gastos del negocio: no se restan
                ServicioCaja.RegistrarGasto(db, new DatosGasto { Categoria = ServicioCaja.PagoProveedor, Importe = 999, MetodoPago = "Efectivo" }, null);
                ServicioCaja.RegistrarGasto(db, new DatosGasto { Categoria = ServicioCaja.RetiroDueno, Importe = 999, MetodoPago = "Efectivo" }, null);
            }

            using var verificar = _bd.NuevoContexto();
            var r = ServicioRentabilidad.Calcular(verificar, DateTime.Today, DateTime.Today);

            Assert.Equal(400, r.Ventas);           // 3 × 100 + 2 × 50
            Assert.Equal(180, r.Costo);            // 3 × 60
            Assert.Equal(220, r.Ganancia);
            Assert.Equal(55, r.Margen);
            Assert.Equal(40, r.Gastos);
            Assert.Equal(180, r.Resultado);
            Assert.Equal(1, r.ProductosSinCosto);

            var filaAgua = r.Productos.Single(p => p.ProductoId == agua.Id);
            Assert.Equal(3, filaAgua.Unidades);
            Assert.Equal(120, filaAgua.Ganancia);
            Assert.Equal(40, filaAgua.Margen);
            Assert.True(r.Productos.Single(p => p.ProductoId == soda.Id).SinCosto);

            // Por categoría: sin gastos (son del negocio entero)
            var otra = ServicioRentabilidad.Calcular(verificar, DateTime.Today, DateTime.Today, "Bebidas");
            Assert.Empty(otra.Productos);
            Assert.Equal(0, otra.Gastos);

            // Otro período: nada
            Assert.Empty(ServicioRentabilidad.Calcular(verificar, DateTime.Today.AddDays(-10), DateTime.Today.AddDays(-5)).Productos);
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
