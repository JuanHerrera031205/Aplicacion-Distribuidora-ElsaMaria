using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    public class AgregarProductoTests
    {
        private static Producto Producto(int id, int stock) =>
            new Producto { Id = id, Nombre = $"P{id}", Precio = 100, Stock = stock };

        // Problema 3: agregar el mismo producto dos veces no debe superar el stock
        [Fact]
        public void MismoProductoDosVeces_NoPuedeSuperarElStock()
        {
            var detalles = new List<DetallePedidoTemp>();
            var producto = Producto(1, 6);

            ServicioPedidos.AgregarProducto(detalles, producto, 5);
            var error = Assert.Throws<InvalidOperationException>(
                () => ServicioPedidos.AgregarProducto(detalles, producto, 5));

            Assert.Contains("ya agregaste 5", error.Message);
            Assert.Single(detalles);
            Assert.Equal(5, detalles[0].Cantidad);
        }

        [Fact]
        public void MismoProductoDosVeces_SeSumaEnLaMismaLinea()
        {
            var detalles = new List<DetallePedidoTemp>();
            var producto = Producto(1, 10);

            ServicioPedidos.AgregarProducto(detalles, producto, 3);
            ServicioPedidos.AgregarProducto(detalles, producto, 4);

            Assert.Single(detalles);
            Assert.Equal(7, detalles[0].Cantidad);
            Assert.Equal(700, detalles[0].Subtotal);
        }

        [Fact]
        public void ProductosDistintos_VanEnLineasSeparadas()
        {
            var detalles = new List<DetallePedidoTemp>();

            ServicioPedidos.AgregarProducto(detalles, Producto(1, 10), 2);
            ServicioPedidos.AgregarProducto(detalles, Producto(2, 10), 3);

            Assert.Equal(2, detalles.Count);
        }

        [Fact]
        public void ExactamenteElStockDisponible_SePermite()
        {
            var detalles = new List<DetallePedidoTemp>();
            var producto = Producto(1, 6);

            ServicioPedidos.AgregarProducto(detalles, producto, 4);
            ServicioPedidos.AgregarProducto(detalles, producto, 2);

            Assert.Equal(6, detalles[0].Cantidad);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void CantidadInvalida_SeRechaza(int cantidad)
        {
            var detalles = new List<DetallePedidoTemp>();
            Assert.Throws<InvalidOperationException>(
                () => ServicioPedidos.AgregarProducto(detalles, Producto(1, 10), cantidad));
            Assert.Empty(detalles);
        }
    }

    [Collection("BaseDeDatos")]
    public class RegistrarPedidoTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public RegistrarPedidoTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private static List<DetallePedidoTemp> Lineas(Producto producto, int cantidad)
        {
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, cantidad);
            return detalles;
        }

        // Problema 2: el pedido debe quedar a nombre del vendedor que inició sesión
        [Fact]
        public void GuardaElVendedorQueInicioSesion()
        {
            _bd.CrearVendedor("primero");
            var vendedor = _bd.CrearVendedor("segundo");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);

            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", Lineas(producto, 1));

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(vendedor.Id, verificar.Pedidos.Single().VendedorId);
        }

        [Fact]
        public void GuardaPedidoDetallesYDescuentaStock()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var p1 = _bd.CrearProducto("A1", 100, 10);
            var p2 = _bd.CrearProducto("B2", 250, 5);

            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, p1, 3);
            ServicioPedidos.AgregarProducto(detalles, p2, 2);

            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Envio", detalles);

            using var verificar = _bd.NuevoContexto();
            var pedido = verificar.Pedidos.Include(p => p.Detalles).Single();
            Assert.Equal(800, pedido.Total);
            Assert.Equal("Registrado", pedido.Estado);
            Assert.Equal(2, pedido.Detalles.Count);
            Assert.Equal(7, verificar.Productos.Find(p1.Id).Stock);
            Assert.Equal(3, verificar.Productos.Find(p2.Id).Stock);
        }

        // El tipo del pedido no se elige: se toma siempre del cliente
        [Fact]
        public void ClienteDeCuentaCorriente_ElPedidoVaASuCuentaYSumaDeuda()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var producto = _bd.CrearProducto("A1", 100, 10);

            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", Lineas(producto, 3));

            using var verificar = _bd.NuevoContexto();
            Assert.Equal("CuentaCorriente", verificar.Pedidos.Single().FormaDePago);
            Assert.Equal(300, verificar.Clientes.Find(cliente.Id).Saldo);
        }

        [Fact]
        public void ClienteDeContado_ElPedidoEsDeContadoYNoGeneraDeuda()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 10);

            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", Lineas(producto, 3));

            using var verificar = _bd.NuevoContexto();
            Assert.Equal("Contado", verificar.Pedidos.Single().FormaDePago);
            Assert.Equal(0, verificar.Clientes.Find(cliente.Id).Saldo);
        }

        // Problema 7: si algo falla, no debe quedar nada guardado a medias
        [Fact]
        public void SiFaltaStockAlConfirmar_NoSeGuardaNada()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var conStock = _bd.CrearProducto("A1", 100, 10);
            var sinStock = _bd.CrearProducto("B2", 100, 5);

            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, conStock, 2);
            ServicioPedidos.AgregarProducto(detalles, sinStock, 5);

            // Mientras se armaba el pedido, otra venta se llevó parte del stock
            using (var db = _bd.NuevoContexto())
            {
                db.Productos.Find(sinStock.Id).Stock = 1;
                db.SaveChanges();
            }

            using (var db = _bd.NuevoContexto())
            {
                var error = Assert.Throws<InvalidOperationException>(() =>
                    ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles));
                Assert.Contains("Stock disponible: 1", error.Message);
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Empty(verificar.Pedidos);
            Assert.Empty(verificar.DetallesPedido);
            Assert.Equal(10, verificar.Productos.Find(conStock.Id).Stock);
            Assert.Equal(1, verificar.Productos.Find(sinStock.Id).Stock);
            Assert.Equal(0, verificar.Clientes.Find(cliente.Id).Saldo);
        }

        [Fact]
        public void PedidoSinProductos_SeRechaza()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");

            using var db = _bd.NuevoContexto();
            Assert.Throws<InvalidOperationException>(() =>
                ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", new List<DetallePedidoTemp>()));
        }
    }
}
