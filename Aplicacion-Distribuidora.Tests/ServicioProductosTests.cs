using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    public class ListaDeIngresoTests
    {
        private static IngresoProductoTemp Ingreso(string nombre, string marca, int cantidad, decimal precio = 100) =>
            new IngresoProductoTemp { Nombre = nombre, Marca = marca, Categoria = "Gaseosa", Precio = precio, Cantidad = cantidad };

        [Fact]
        public void VariosProductosDistintos_VanEnLineasSeparadas()
        {
            var lista = new List<IngresoProductoTemp>();
            ServicioProductos.AgregarALista(lista, Ingreso("Coca Cola 2L", "Coca-Cola", 10));
            ServicioProductos.AgregarALista(lista, Ingreso("Sprite 2L", "Coca-Cola", 5));
            ServicioProductos.AgregarALista(lista, Ingreso("Fanta 2L", "Coca-Cola", 8));

            Assert.Equal(3, lista.Count);
        }

        [Fact]
        public void MismoProductoDosVeces_SeSumaEnLaMismaLinea()
        {
            var lista = new List<IngresoProductoTemp>();
            ServicioProductos.AgregarALista(lista, Ingreso("Sprite 2L", "Coca-Cola", 5, 100));
            ServicioProductos.AgregarALista(lista, Ingreso("  sprite   2l ", "COCA-COLA", 3, 120));

            var linea = Assert.Single(lista);
            Assert.Equal(8, linea.Cantidad);
            Assert.Equal(120, linea.Precio);
            Assert.Equal("Sprite 2L", linea.Nombre);
        }

        [Theory]
        [InlineData("", "Marca", 100, 1)]
        [InlineData("Nombre", "  ", 100, 1)]
        [InlineData("Nombre", "Marca", 0, 1)]
        [InlineData("Nombre", "Marca", 100, 0)]
        [InlineData("Nombre", "Marca", 100, -5)]
        public void DatosInvalidos_SeRechazan(string nombre, string marca, int precio, int cantidad)
        {
            var lista = new List<IngresoProductoTemp>();
            Assert.Throws<InvalidOperationException>(() =>
                ServicioProductos.AgregarALista(lista, Ingreso(nombre, marca, cantidad, precio)));
            Assert.Empty(lista);
        }

        [Fact]
        public void CategoriaVacia_SeRechaza()
        {
            var lista = new List<IngresoProductoTemp>();
            var ingreso = Ingreso("Sprite", "Coca-Cola", 1);
            ingreso.Categoria = " ";
            Assert.Throws<InvalidOperationException>(() => ServicioProductos.AgregarALista(lista, ingreso));
        }

        [Theory]
        [InlineData(1, "P00001")]
        [InlineData(42, "P00042")]
        [InlineData(123456, "P123456")]
        public void FormatoDelCodigo(int id, string esperado)
        {
            Assert.Equal(esperado, ServicioProductos.GenerarCodigo(id));
        }
    }

    [Collection("BaseDeDatos")]
    public class IngresoDeProductosTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public IngresoDeProductosTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private static IngresoProductoTemp Ingreso(string nombre, string marca, int cantidad, decimal precio = 100) =>
            new IngresoProductoTemp { Nombre = nombre, Marca = marca, Categoria = "Gaseosa", Precio = precio, Cantidad = cantidad };

        private List<Producto> Registrar(params IngresoProductoTemp[] ingresos)
        {
            var lista = new List<IngresoProductoTemp>();
            foreach (var ingreso in ingresos)
                ServicioProductos.AgregarALista(lista, ingreso);

            using var db = _bd.NuevoContexto();
            return ServicioProductos.RegistrarIngreso(db, lista);
        }

        [Fact]
        public void VariosProductosNuevos_CadaUnoConSuCodigoUnico()
        {
            var guardados = Registrar(
                Ingreso("Coca Cola 2L", "Coca-Cola", 10),
                Ingreso("Sprite 2L", "Coca-Cola", 5),
                Ingreso("Fanta 2L", "Coca-Cola", 8));

            using var db = _bd.NuevoContexto();
            var productos = db.Productos.OrderBy(p => p.Id).ToList();
            Assert.Equal(3, productos.Count);
            foreach (var p in productos)
                Assert.Equal(ServicioProductos.GenerarCodigo(p.Id), p.Codigo);
            Assert.Equal(3, productos.Select(p => p.Codigo).Distinct().Count());
            Assert.DoesNotContain(productos, p => p.Codigo.StartsWith("TMP-"));
            Assert.Equal(new[] { 10, 5, 8 }, productos.Select(p => p.Stock));
        }

        // Ingresar un producto que ya existe suma stock en lugar de crear un duplicado
        [Fact]
        public void ProductoExistente_SumaStockYMantieneElCodigo()
        {
            var original = Registrar(Ingreso("Sprite 2L", "Coca-Cola", 5, 100)).Single();

            Registrar(Ingreso("sprite 2l", "coca-cola", 7, 150));

            using var db = _bd.NuevoContexto();
            var producto = db.Productos.Single();
            Assert.Equal(original.Codigo, producto.Codigo);
            Assert.Equal(12, producto.Stock);
            Assert.Equal(150, producto.Precio);
        }

        [Fact]
        public void MismoNombreConOtraMarca_EsOtroProducto()
        {
            Registrar(Ingreso("Agua 2L", "Villavicencio", 5), Ingreso("Agua 2L", "Glaciar", 5));

            using var db = _bd.NuevoContexto();
            Assert.Equal(2, db.Productos.Count());
        }

        [Fact]
        public void ProductoDadoDeBaja_SeReactivaAlVolverAIngresar()
        {
            var producto = Registrar(Ingreso("Sprite 2L", "Coca-Cola", 5)).Single();
            using (var db = _bd.NuevoContexto())
                ServicioProductos.DarDeBaja(db, producto.Id);

            Registrar(Ingreso("Sprite 2L", "Coca-Cola", 3));

            using var verificar = _bd.NuevoContexto();
            var guardado = verificar.Productos.Single();
            Assert.True(guardado.Activo);
            Assert.Equal(8, guardado.Stock);
        }

        // "Nunca se repite": aunque se borre un producto, el siguiente no reutiliza su código
        [Fact]
        public void CodigoDeProductoEliminado_NoSeReutiliza()
        {
            var primero = Registrar(Ingreso("Producto A", "Marca", 1)).Single();
            using (var db = _bd.NuevoContexto())
                ServicioProductos.Eliminar(db, primero.Id);

            var segundo = Registrar(Ingreso("Producto B", "Marca", 1)).Single();

            Assert.NotEqual(primero.Codigo, segundo.Codigo);
        }

        [Fact]
        public void Eliminar_BorraElProductoYSuCodigo()
        {
            var producto = Registrar(Ingreso("Mal cargado", "Marca", 1)).Single();

            using (var db = _bd.NuevoContexto())
                ServicioProductos.Eliminar(db, producto.Id);

            using var verificar = _bd.NuevoContexto();
            Assert.Empty(verificar.Productos);
            Assert.False(verificar.Productos.Any(p => p.Codigo == producto.Codigo));
        }

        // Borrar un producto vendido borraría en cascada las líneas de los pedidos
        [Fact]
        public void ProductoVendido_NoSePuedeEliminarPeroSiDarDeBaja()
        {
            var producto = Registrar(Ingreso("Sprite 2L", "Coca-Cola", 10)).Single();
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 2);
            using (var db = _bd.NuevoContexto())
                ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles);

            using (var db = _bd.NuevoContexto())
            {
                Assert.True(ServicioProductos.TieneVentas(db, producto.Id));
                Assert.Throws<InvalidOperationException>(() => ServicioProductos.Eliminar(db, producto.Id));
            }
            using (var db = _bd.NuevoContexto())
                ServicioProductos.DarDeBaja(db, producto.Id);

            using var verificar = _bd.NuevoContexto();
            Assert.False(verificar.Productos.Find(producto.Id).Activo);
            Assert.Single(verificar.DetallesPedido);
            Assert.Single(verificar.Pedidos.Include(p => p.Detalles).Single().Detalles);
        }

        [Fact]
        public void ListaVacia_SeRechaza()
        {
            using var db = _bd.NuevoContexto();
            Assert.Throws<InvalidOperationException>(() =>
                ServicioProductos.RegistrarIngreso(db, new List<IngresoProductoTemp>()));
        }

        [Fact]
        public void OpcionesDeLosComboBox()
        {
            Registrar(
                Ingreso("Sprite 2L", "Coca-Cola", 1),
                Ingreso("Coca Cola 2L", "Coca-Cola", 1),
                new IngresoProductoTemp { Nombre = "Quilmes 1L", Marca = "Quilmes", Categoria = "Vino", Precio = 1, Cantidad = 1 });

            using var db = _bd.NuevoContexto();
            Assert.Equal(new[] { "Coca Cola 2L", "Quilmes 1L", "Sprite 2L" }, ServicioProductos.NombresRegistrados(db));
            Assert.Equal(new[] { "Coca-Cola", "Quilmes" }, ServicioProductos.MarcasRegistradas(db));

            var categorias = ServicioProductos.Categorias(db);
            Assert.Contains("Vino", categorias);           // una categoría nueva escrita por el usuario
            Assert.Single(categorias, c => c == "Gaseosa"); // sin repetidos
            Assert.Equal("Otro", categorias.Last());
            Assert.Contains("Bebidas alcohólicas", categorias);
            Assert.DoesNotContain("Cerveza", categorias);
        }

        // El caso reportado: "Coca Cola 2L" se había vendido, así que al eliminarla se dio de baja,
        // y seguía apareciendo en las sugerencias de nombre y marca
        [Fact]
        public void ProductoDadoDeBaja_NoApareceEnLasSugerencias()
        {
            var cocaCola = Registrar(Ingreso("Coca Cola 2L", "Coca Cola", 10)).Single();
            Registrar(Ingreso("Sprite 2L", "The Coca-Cola Company", 10));
            var fanta = Registrar(new IngresoProductoTemp
            {
                Nombre = "Fanta 2L", Marca = "The Coca-Cola Company", Categoria = "Jugo", Precio = 1, Cantidad = 1
            }).Single();

            using (var db = _bd.NuevoContexto())
            {
                ServicioProductos.DarDeBaja(db, cocaCola.Id);
                ServicioProductos.DarDeBaja(db, fanta.Id);
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(new[] { "Sprite 2L" }, ServicioProductos.NombresRegistrados(verificar));
            // La marca de Fanta sigue porque Sprite (activa) es de la misma marca; la de Coca Cola desaparece
            Assert.Equal(new[] { "The Coca-Cola Company" }, ServicioProductos.MarcasRegistradas(verificar));
            // "Jugo" queda porque es una de las categorías de siempre
            Assert.Contains("Jugo", ServicioProductos.Categorias(verificar));
        }

        [Fact]
        public void ProductoEliminado_NoApareceEnLasSugerencias()
        {
            var producto = Registrar(Ingreso("Mal cargado", "Marca rara", 1)).Single();
            using (var db = _bd.NuevoContexto())
                ServicioProductos.Eliminar(db, producto.Id);

            using var verificar = _bd.NuevoContexto();
            Assert.Empty(ServicioProductos.NombresRegistrados(verificar));
            Assert.Empty(ServicioProductos.MarcasRegistradas(verificar));
        }

        // Si se vuelve a escribir un producto dado de baja, se reactiva en lugar de crear uno repetido
        [Fact]
        public void ProductoDadoDeBaja_SiSeVuelveAIngresarSeReactivaSinDuplicarse()
        {
            var cocaCola = Registrar(Ingreso("Coca Cola 2L", "Coca Cola", 10)).Single();
            using (var db = _bd.NuevoContexto())
                ServicioProductos.DarDeBaja(db, cocaCola.Id);

            Registrar(Ingreso("Coca Cola 2L", "Coca Cola", 5));

            using var verificar = _bd.NuevoContexto();
            var producto = verificar.Productos.Single();
            Assert.True(producto.Activo);
            Assert.Equal(cocaCola.Codigo, producto.Codigo);
            Assert.Contains("Coca Cola 2L", ServicioProductos.NombresRegistrados(verificar));
        }
    }
}
