using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Listas de precios (minorista / mayorista / por cantidad) y costo de lo vendido
    [Collection("BaseDeDatos")]
    public class ListasDePreciosTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public ListasDePreciosTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private Producto ProductoConMayorista(decimal precio, decimal? mayorista, int? desde, decimal costo = 0, int stock = 100)
        {
            var producto = _bd.CrearProducto("A1", precio, stock);
            using var db = _bd.NuevoContexto();
            var p = db.Productos.Find(producto.Id);
            p.PrecioMayorista = mayorista;
            p.CantidadMayorista = desde;
            p.Costo = costo;
            db.SaveChanges();
            return p;
        }

        private Cliente Cliente(string lista)
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            using var db = _bd.NuevoContexto();
            db.Clientes.Find(cliente.Id).ListaPrecios = lista;
            db.SaveChanges();
            return db.Clientes.Find(cliente.Id);
        }

        [Theory]
        [InlineData(false, 1, 100)]    // minorista, poca cantidad: precio de lista
        [InlineData(false, 6, 80)]     // minorista que llega a la cantidad mayorista
        [InlineData(true, 1, 80)]      // cliente mayorista: siempre mayorista
        public void Precio_SegunListaYCantidad(bool mayorista, int cantidad, decimal esperado)
        {
            var p = new Producto { Precio = 100, PrecioMayorista = 80, CantidadMayorista = 6 };
            Assert.Equal(esperado, ServicioPrecios.Precio(p, mayorista, cantidad));
        }

        [Fact]
        public void SinPrecioMayorista_TodosPaganElDeLista()
        {
            var p = new Producto { Precio = 100, CantidadMayorista = 6 };
            Assert.Equal(100, ServicioPrecios.Precio(p, true, 50));
        }

        [Fact]
        public void AlSumarUnidades_PasaAPrecioMayoristaYAlCambiarDeCliente_SeRecalcula()
        {
            var p = new Producto { Id = 1, Nombre = "Agua", Marca = "X", Precio = 100, PrecioMayorista = 80, CantidadMayorista = 6, Stock = 50 };
            var lineas = new List<DetallePedidoTemp>();

            ServicioPedidos.AgregarProducto(lineas, p, 4);
            Assert.Equal(100, lineas[0].PrecioUnitario);
            ServicioPedidos.AgregarProducto(lineas, p, 2);          // llega a 6
            Assert.Equal(80, lineas[0].PrecioUnitario);
            Assert.Equal(480, lineas[0].Subtotal);
            Assert.True(lineas[0].EsPrecioMayorista);

            ServicioPedidos.CambiarCantidad(lineas, 1, 3, 50);       // vuelve a menos de 6
            Assert.Equal(100, lineas[0].PrecioUnitario);

            ServicioPrecios.Recalcular(lineas, clienteMayorista: true);
            Assert.Equal(80, lineas[0].PrecioUnitario);
            Assert.Equal(240, lineas[0].Subtotal);
        }

        [Fact]
        public void Registrar_ClienteMayoristaPagaMayoristaYSeGuardaElCosto()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = Cliente(ListasPrecios.Mayorista);
            var producto = ProductoConMayorista(100, 80, null, costo: 55);

            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, producto, 2, clienteMayorista: true);
            int id;
            using (var db = _bd.NuevoContexto())
                id = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", lineas).Id;

            using var verificar = _bd.NuevoContexto();
            var detalle = verificar.DetallesPedido.Single(d => d.PedidoId == id);
            Assert.Equal(80, detalle.PrecioUnitario);
            Assert.Equal(55, detalle.CostoUnitario);
            Assert.Equal(160, verificar.Pedidos.Find(id).Total);
        }

        [Fact]
        public void Registrar_SiLaPantallaArmoElPrecioDeOtraLista_AvisaConElPrecioCorrecto()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = Cliente(ListasPrecios.Minorista);
            var producto = ProductoConMayorista(100, 80, null);

            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, producto, 2, clienteMayorista: true);   // armado como mayorista

            using var db = _bd.NuevoContexto();
            var error = Assert.Throws<InvalidOperationException>(() =>
                ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", lineas));
            Assert.Contains("Cambió el precio", error.Message);
            Assert.Equal(100, lineas[0].PrecioUnitario);
        }

        [Fact]
        public void ElCostoDeUnaVentaViejaNoCambiaSiDespuesSubeElCosto()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = Cliente(ListasPrecios.Minorista);
            var producto = ProductoConMayorista(100, null, null, costo: 60);
            var lineas = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(lineas, producto, 1);
            int id;
            using (var db = _bd.NuevoContexto())
                id = ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", lineas).Id;

            using (var db = _bd.NuevoContexto())
            {
                db.Productos.Find(producto.Id).Costo = 90;
                db.SaveChanges();
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(60, verificar.DetallesPedido.Single(d => d.PedidoId == id).CostoUnitario);
        }

        [Fact]
        public void EditarProducto_ValidaElPrecioMayorista()
        {
            var producto = _bd.CrearProducto("A1", 100, 5);
            DatosProducto Datos(decimal? mayorista, int? desde) => new DatosProducto
            {
                Nombre = producto.Nombre, Marca = producto.Marca, Categoria = "Otro", Precio = 100,
                PrecioMayorista = mayorista, CantidadMayorista = desde, Costo = 50
            };

            using (var db = _bd.NuevoContexto())
            {
                Assert.Throws<InvalidOperationException>(() => ServicioProductos.Editar(db, producto.Id, Datos(120, null)));   // mayor que el de lista
                Assert.Throws<InvalidOperationException>(() => ServicioProductos.Editar(db, producto.Id, Datos(null, 6)));    // cantidad sin precio
                Assert.Throws<InvalidOperationException>(() => ServicioProductos.Editar(db, producto.Id, Datos(80, 1)));      // cantidad < 2
                ServicioProductos.Editar(db, producto.Id, Datos(80, 6));
            }

            using var verificar = _bd.NuevoContexto();
            var guardado = verificar.Productos.Find(producto.Id);
            Assert.Equal(80, guardado.PrecioMayorista);
            Assert.Equal(6, guardado.CantidadMayorista);
            Assert.Equal(50, guardado.Costo);
        }

        [Fact]
        public void ActualizarPrecios_TambienCambiaElMayorista()
        {
            var producto = ProductoConMayorista(1000, 800, 6);
            using (var db = _bd.NuevoContexto())
                ServicioProductos.ActualizarPrecios(db, new[] { producto.Id }, 10, 0);

            using var verificar = _bd.NuevoContexto();
            var p = verificar.Productos.Find(producto.Id);
            Assert.Equal(1100, p.Precio);
            Assert.Equal(880, p.PrecioMayorista);
        }

        [Fact]
        public void Cliente_GuardaSuListaDePrecios()
        {
            var datos = new DatosCliente
            {
                Nombre = "Ana", Apellido = "Gómez", DNI = "30111222",
                Telefono = new Telefono { CodigoArea = "381", Numero = "4567890" },
                Direccion = new Direccion { Calle = "San Martín", Numero = "100", Localidad = "San Miguel de Tucumán", Provincia = "Tucumán" },
                TipoDeCliente = "Contado", ListaPrecios = ListasPrecios.Mayorista
            };

            Cliente cliente;
            using (var db = _bd.NuevoContexto())
                cliente = ServicioClientes.Registrar(db, datos);

            using (var db = _bd.NuevoContexto())
                Assert.Equal(ListasPrecios.Mayorista, db.Clientes.Find(cliente.Id).ListaPrecios);

            datos.ListaPrecios = "Cualquiera";
            using (var db = _bd.NuevoContexto())
                Assert.Contains("Lista", Assert.Throws<DatosClienteInvalidos>(() => ServicioClientes.Modificar(db, cliente.Id, datos)).Errores.Keys);
        }
    }

    // Proveedores y compras
    [Collection("BaseDeDatos")]
    public class ComprasTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public ComprasTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private Proveedor Proveedor(string nombre = "Distribuidora Norte")
        {
            using var db = _bd.NuevoContexto();
            return ServicioProveedores.Registrar(db, new DatosProveedor { Nombre = nombre, Telefono = "381 555-1234" });
        }

        private static IngresoProductoTemp Linea(string nombre, int cantidad, decimal costo, decimal precio = 1000) =>
            new IngresoProductoTemp { Nombre = nombre, Marca = "Marca", Categoria = "Agua", Precio = precio, Cantidad = cantidad, Costo = costo };

        [Fact]
        public void Compra_QuedaRegistradaConProveedorCostoYMovimientos()
        {
            var vendedor = _bd.CrearVendedor("v");
            var proveedor = Proveedor();

            List<Producto> productos;
            using (var db = _bd.NuevoContexto())
                productos = ServicioProductos.RegistrarIngreso(db,
                    new List<IngresoProductoTemp> { Linea("Agua", 24, 400), Linea("Soda", 12, 300) },
                    vendedor.Id, proveedor.Id, "  A-0001-123  ");

            using var verificar = _bd.NuevoContexto();
            var compra = verificar.Compras.Include(c => c.Detalles).Single();
            Assert.Equal(proveedor.Id, compra.ProveedorId);
            Assert.Equal("A-0001-123", compra.Comprobante);
            Assert.Equal(24 * 400 + 12 * 300, compra.Total);
            Assert.Equal(2, compra.Detalles.Count);
            Assert.Equal(vendedor.Id, compra.VendedorId);

            var agua = verificar.Productos.Single(p => p.Nombre == "Agua");
            Assert.Equal(400, agua.Costo);
            Assert.Equal(24, agua.Stock);
            Assert.All(verificar.MovimientosStock.ToList(), m => Assert.Equal(compra.Id, m.CompraId));

            var fila = Assert.Single(ServicioProveedores.Compras(verificar, null, null, proveedor.Id));
            Assert.Equal(36, fila.Unidades);
            Assert.Equal("Distribuidora Norte", fila.ProveedorTexto);
        }

        [Fact]
        public void CompraSinCosto_NoBorraElCostoQueTenia()
        {
            using (var db = _bd.NuevoContexto())
                ServicioProductos.RegistrarIngreso(db, new List<IngresoProductoTemp> { Linea("Agua", 10, 400) });
            using (var db = _bd.NuevoContexto())
                ServicioProductos.RegistrarIngreso(db, new List<IngresoProductoTemp> { Linea("Agua", 5, 0) });

            using var verificar = _bd.NuevoContexto();
            var agua = verificar.Productos.Single();
            Assert.Equal(400, agua.Costo);
            Assert.Equal(15, agua.Stock);
            Assert.Null(verificar.Compras.First().ProveedorId);
        }

        [Fact]
        public void ProveedorDadoDeBaja_NoSePuedeUsarEnUnaCompra()
        {
            var proveedor = Proveedor();
            using (var db = _bd.NuevoContexto())
                ServicioProveedores.CambiarActivo(db, proveedor.Id, false);

            using var db2 = _bd.NuevoContexto();
            Assert.Throws<InvalidOperationException>(() =>
                ServicioProductos.RegistrarIngreso(db2, new List<IngresoProductoTemp> { Linea("Agua", 1, 10) }, null, proveedor.Id));
            Assert.Empty(db2.Productos);
        }

        [Fact]
        public void Proveedor_ValidaNombreRepetidoYCuit()
        {
            Proveedor("Distribuidora Norte");
            using var db = _bd.NuevoContexto();
            Assert.Contains("Ya hay", Assert.Throws<InvalidOperationException>(() =>
                ServicioProveedores.Registrar(db, new DatosProveedor { Nombre = "distribuidora  NORTE" })).Message);
            Assert.Contains("CUIT", Assert.Throws<InvalidOperationException>(() =>
                ServicioProveedores.Registrar(db, new DatosProveedor { Nombre = "Otro", Cuit = "123" })).Message);
            ServicioProveedores.Registrar(db, new DatosProveedor { Nombre = "Otro", Cuit = "30-12345678-9" });
            Assert.Throws<InvalidOperationException>(() => ServicioProveedores.Registrar(db, new DatosProveedor { Nombre = " " }));
        }

        [Fact]
        public void ProveedorConCompras_NoSeBorraPeroSinComprasSi()
        {
            var conCompras = Proveedor("Con compras");
            var sinCompras = Proveedor("Sin compras");
            using (var db = _bd.NuevoContexto())
                ServicioProductos.RegistrarIngreso(db, new List<IngresoProductoTemp> { Linea("Agua", 1, 10) }, null, conCompras.Id);

            using (var db = _bd.NuevoContexto())
            {
                Assert.Throws<InvalidOperationException>(() => ServicioProveedores.Eliminar(db, conCompras.Id));
                ServicioProveedores.Eliminar(db, sinCompras.Id);
                var resumen = ServicioProveedores.Resumen(db);
                Assert.Equal(1, resumen[conCompras.Id].Compras);
                Assert.Equal(10, resumen[conCompras.Id].Total);
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(new[] { "Con compras" }, verificar.Proveedores.Select(p => p.Nombre));
        }

        [Fact]
        public void EliminarUnProductoCargadoPorError_LoSacaDeLaCompra()
        {
            List<Producto> productos;
            using (var db = _bd.NuevoContexto())
                productos = ServicioProductos.RegistrarIngreso(db,
                    new List<IngresoProductoTemp> { Linea("Agua", 2, 100), Linea("Error", 1, 50) });

            using (var db = _bd.NuevoContexto())
                ServicioProductos.Eliminar(db, productos.Single(p => p.Nombre == "Error").Id);

            using (var db = _bd.NuevoContexto())
            {
                var compra = db.Compras.Include(c => c.Detalles).Single();
                Assert.Equal(200, compra.Total);
                Assert.Single(compra.Detalles);
            }

            // Si era el único producto de la compra, la compra se borra
            using (var db = _bd.NuevoContexto())
                ServicioProductos.Eliminar(db, productos.Single(p => p.Nombre == "Agua").Id);
            using var verificar = _bd.NuevoContexto();
            Assert.Empty(verificar.Compras);
        }
    }
}
