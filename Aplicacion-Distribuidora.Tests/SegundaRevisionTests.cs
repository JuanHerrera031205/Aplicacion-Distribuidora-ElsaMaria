using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Correcciones de la segunda revisión del programa
    [Collection("BaseDeDatos")]
    public class SegundaRevisionTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public SegundaRevisionTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private static IngresoProductoTemp Ingreso(string nombre, int cantidad) => new IngresoProductoTemp
        {
            Nombre = nombre, Marca = "Villavicencio", Categoria = "Agua", Precio = 100, Cantidad = cantidad
        };

        // Antes: "Agua Mineral" y "Água mineral" quedaban en dos líneas y se creaban dos productos
        [Fact]
        public void Ingreso_ConYSinTilde_EsElMismoProducto()
        {
            var lista = new List<IngresoProductoTemp>();
            ServicioProductos.AgregarALista(lista, Ingreso("Agua Mineral", 5));
            ServicioProductos.AgregarALista(lista, Ingreso("Água  mineral", 3));
            Assert.Equal(8, Assert.Single(lista).Cantidad);

            // Aunque lleguen dos líneas al guardar, se crea un solo producto
            var dosLineas = new List<IngresoProductoTemp> { Ingreso("Agua Mineral", 5), Ingreso("Água mineral", 3) };
            using (var db = _bd.NuevoContexto())
                Assert.Single(ServicioProductos.RegistrarIngreso(db, dosLineas));

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(8, Assert.Single(verificar.Productos).Stock);
        }

        // Si el precio cambia mientras se arma el pedido, no se cobra el viejo sin avisar
        [Fact]
        public void Pedido_ConPrecioCambiado_SeActualizaYPideConfirmar()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);

            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 2);

            using (var db = _bd.NuevoContexto())
            {
                db.Productos.Find(producto.Id).Precio = 150;
                db.SaveChanges();
            }

            using (var db = _bd.NuevoContexto())
            {
                var error = Assert.Throws<InvalidOperationException>(() =>
                    ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles));
                Assert.Contains("Cambió el precio", error.Message);
            }

            // La lista quedó con el precio nuevo y no se guardó nada ni se descontó stock
            Assert.Equal(150, detalles[0].PrecioUnitario);
            Assert.Equal(300, detalles[0].Subtotal);
            using (var db = _bd.NuevoContexto())
            {
                Assert.Empty(db.Pedidos);
                Assert.Equal(10, db.Productos.Find(producto.Id).Stock);
            }

            // Al confirmar de nuevo se registra con el precio nuevo
            using (var db = _bd.NuevoContexto())
                Assert.Equal(300, ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles).Total);
        }

        // La base ya no permite dos pagos del mismo pedido
        [Fact]
        public void NoSePuedePagarMasQueElTotal()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 1);

            Pedido pedido;
            using (var db = _bd.NuevoContexto())
            {
                pedido = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles);
                ServicioPagos.Registrar(db, pedido.Id, "Efectivo");
            }

            // Con pagos parciales puede haber varios pagos por pedido, pero nunca más que el total
            using var otro = _bd.NuevoContexto();
            Assert.Throws<InvalidOperationException>(() => ServicioPagos.Registrar(otro, pedido.Id, "Efectivo", 1));
            Assert.Single(otro.Pagos);
        }

        // La base ya no borra en cascada: borrar un vendedor con pedidos no se permite
        [Fact]
        public void Base_NoBorraPedidosAlBorrarUnVendedor()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 1);
            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles);

            using (var db = _bd.NuevoContexto())
            {
                db.Vendedores.Remove(db.Vendedores.Find(vendedor.Id));
                Assert.Throws<DbUpdateException>(() => db.SaveChanges());
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Single(verificar.Pedidos);
        }

        [Fact]
        public void ClienteDadoDeBaja_NoApareceYSeReactivaConSuDni()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 1);
            using (var db = _bd.NuevoContexto())
            {
                // Para darlo de baja no puede deber nada ni esperar pedidos: se paga y se entrega
                var pedido = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles, cobrarCon: "Efectivo");
                ServicioPedidos.AvanzarEstado(db, pedido.Id);
                ServicioPedidos.AvanzarEstado(db, pedido.Id);
            }

            using (var db = _bd.NuevoContexto())
                ServicioClientes.DarDeBaja(db, cliente.Id);

            using (var db = _bd.NuevoContexto())
            {
                Assert.Empty(ServicioClientes.Buscar(db, "Ana"));
                Assert.Throws<InvalidOperationException>(() =>
                    ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles));
            }

            // Registrar a alguien con su DNI lo vuelve a activar, sin crear otro y conservando sus pedidos
            var datos = new DatosCliente
            {
                Nombre = "Ana", Apellido = "López", DNI = cliente.DNI.PadLeft(7, '3'),
                Telefono = new Telefono { CodigoArea = "381", Numero = "4567890" },
                Direccion = new Direccion { Calle = "Mitre", Numero = "123", Localidad = "Tucumán", Provincia = "Tucumán" },
                TipoDeCliente = "Contado"
            };
            using (var db = _bd.NuevoContexto())
            {
                db.Clientes.Find(cliente.Id).DNI = datos.DNI;
                db.SaveChanges();
            }
            using (var db = _bd.NuevoContexto())
                Assert.Equal(cliente.Id, ServicioClientes.Registrar(db, datos).Id);

            using var verificar = _bd.NuevoContexto();
            var reactivado = Assert.Single(verificar.Clientes);
            Assert.True(reactivado.Activo);
            Assert.Equal("López", reactivado.Apellido);
            Assert.Single(verificar.Pedidos);
        }

        [Fact]
        public void ClienteConSaldo_NoSePuedeDarDeBaja()
        {
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente", saldo: 500);
            using var db = _bd.NuevoContexto();
            Assert.Throws<InvalidOperationException>(() => ServicioClientes.DarDeBaja(db, cliente.Id));
        }

        // Tercera revisión: un cliente de contado con pedidos sin pagar, o con pedidos sin entregar,
        // no se puede dar de baja (antes desaparecía de las listas y su deuda quedaba escondida)
        [Fact]
        public void ClienteDeContadoConDeudaOPedidosSinEntregar_NoSePuedeDarDeBaja()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 1);

            Pedido pedido;
            using (var db = _bd.NuevoContexto())
                pedido = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles);

            using (var db = _bd.NuevoContexto())
                Assert.Contains("sin pagar", Assert.Throws<InvalidOperationException>(() => ServicioClientes.DarDeBaja(db, cliente.Id)).Message);

            using (var db = _bd.NuevoContexto())
                ServicioPagos.Registrar(db, pedido.Id, "Efectivo");

            using (var db = _bd.NuevoContexto())
                Assert.Contains("sin entregar", Assert.Throws<InvalidOperationException>(() => ServicioClientes.DarDeBaja(db, cliente.Id)).Message);
        }

        // Pagar al registrar el pedido (contado): el pedido queda pagado en un solo paso
        [Fact]
        public void PedidoDeContado_SePuedeCobrarAlRegistrarlo()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 2);

            using (var db = _bd.NuevoContexto())
            {
                var pedido = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles, cobrarCon: "Transferencia");
                Assert.True(ServicioPagos.EstaPagado(db, pedido));
            }

            using var verificar = _bd.NuevoContexto();
            var pago = Assert.Single(verificar.Pagos);
            Assert.Equal(200, pago.Importe);
            Assert.Equal("Transferencia", pago.MetodoPago);
            Assert.Equal(0, ServicioPagos.Deuda(verificar, "Contado"));
        }

        // El saldo de cuenta corriente se calcula con la misma regla que la deuda de contado
        [Fact]
        public void SaldoDeCuentaCorriente_EsSiempreLaSumaDeSusPedidosSinPagar()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var producto = _bd.CrearProducto("A1", 100, 10);

            int[] pedidos = new int[3];
            for (int i = 0; i < 3; i++)
            {
                var detalles = new List<DetallePedidoTemp>();
                ServicioPedidos.AgregarProducto(detalles, producto, 1);
                using var db = _bd.NuevoContexto();
                pedidos[i] = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles).Id;
            }

            decimal Saldo() { using var db = _bd.NuevoContexto(); return db.Clientes.Find(cliente.Id).Saldo; }
            decimal Deuda() { using var db = _bd.NuevoContexto(); return ServicioPagos.Deuda(db, "CuentaCorriente", cliente.Id); }

            Assert.Equal(300, Saldo());
            using (var db = _bd.NuevoContexto()) ServicioPagos.Registrar(db, pedidos[0], "Efectivo");
            Assert.Equal(200, Saldo());
            using (var db = _bd.NuevoContexto()) ServicioPedidos.Cancelar(db, pedidos[1]);
            Assert.Equal(100, Saldo());
            Assert.Equal(Deuda(), Saldo());
        }

        [Fact]
        public void ClienteYProductoDadosDeBaja_SePuedenReactivar()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);
            using (var db = _bd.NuevoContexto())
            {
                ServicioClientes.DarDeBaja(db, cliente.Id);
                ServicioProductos.DarDeBaja(db, producto.Id);
            }
            using (var db = _bd.NuevoContexto())
            {
                ServicioClientes.Reactivar(db, cliente.Id);
                ServicioProductos.Reactivar(db, producto.Id);
            }

            using var verificar = _bd.NuevoContexto();
            Assert.True(verificar.Clientes.Find(cliente.Id).Activo);
            Assert.True(verificar.Productos.Find(producto.Id).Activo);
        }

        // Al iniciar sesión se controla que la base tenga todas las migraciones. La base de pruebas se crea
        // directamente con el modelo (sin historial de migraciones), así que acá figuran todas como pendientes.
        [Fact]
        public void CambiosPendientes_ListaLasMigracionesQueFaltanConNombreLegible()
        {
            using var db = _bd.NuevoContexto();
            var pendientes = AppDbContext.CambiosPendientes(db);

            Assert.Contains("PagosParcialesYLimpieza", pendientes);
            Assert.Contains("ClientesActivosYRestricciones", pendientes);
            Assert.All(pendientes, nombre => Assert.False(char.IsDigit(nombre[0]), $"\"{nombre}\" conserva la fecha"));
        }

        [Fact]
        public void OrdenEstado_SigueElRecorridoDelPedido()
        {
            var estados = new[] { "Cancelado", "Entregado", "Registrado", "EnDistribucion", "EnPreparacion" };
            Assert.Equal(new[] { "Registrado", "EnPreparacion", "EnDistribucion", "Entregado", "Cancelado" },
                estados.OrderBy(ServicioPedidos.OrdenEstado));
        }
    }
}
