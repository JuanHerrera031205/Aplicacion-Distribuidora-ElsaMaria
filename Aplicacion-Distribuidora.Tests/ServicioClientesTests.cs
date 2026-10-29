using Aplicacion_Distribuidora.Services;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    [Collection("BaseDeDatos")]
    public class ServicioClientesTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public ServicioClientesTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private void CrearCliente(string nombre, string apellido, string dni)
        {
            using var db = _bd.NuevoContexto();
            db.Clientes.Add(new Models.Cliente
            {
                Nombre = nombre, Apellido = apellido, DNI = dni, Direccion = "Calle 1",
                Telefono = "123", FormaDePago = "Contado"
            });
            db.SaveChanges();
        }

        private List<string> Buscar(string texto)
        {
            using var db = _bd.NuevoContexto();
            return ServicioClientes.Buscar(db, texto).Select(c => $"{c.Nombre} {c.Apellido}").ToList();
        }

        // El error reportado: buscar por nombre y apellido decía "no registrado"
        [Theory]
        [InlineData("Juan Cruz Mercado Vicentin")]
        [InlineData("Juan Mercado")]
        [InlineData("mercado juan")]
        [InlineData("  JUAN   cruz  ")]
        [InlineData("Vicentin")]
        [InlineData("30111222")]
        public void EncuentraPorNombreApellidoODni(string texto)
        {
            CrearCliente("Juan Cruz", "Mercado Vicentin", "30111222");
            CrearCliente("María", "González", "28999888");

            Assert.Equal(new[] { "Juan Cruz Mercado Vicentin" }, Buscar(texto));
        }

        [Fact]
        public void NoDistingueTildes()
        {
            CrearCliente("María", "González", "28999888");

            Assert.Single(Buscar("maria gonzalez"));
        }

        // Las sugerencias: al escribir "Juan" aparecen todos los Juan, ordenados
        [Fact]
        public void DevuelveTodosLosQueCoinciden()
        {
            CrearCliente("Juan Cruz", "Mercado", "1");
            CrearCliente("Juan", "Pérez", "2");
            CrearCliente("Juana", "López", "3");
            CrearCliente("Pedro", "Gómez", "4");

            Assert.Equal(new[] { "Juan Pérez", "Juan Cruz Mercado", "Juana López" }, Buscar("juan"));
        }

        [Fact]
        public void NombreQueNoExiste_NoDevuelveNada()
        {
            CrearCliente("Juan", "Pérez", "2");

            Assert.Empty(Buscar("Juan Gómez"));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        public void TextoVacio_NoDevuelveNada(string texto)
        {
            CrearCliente("Juan", "Pérez", "2");

            Assert.Empty(Buscar(texto));
        }

        [Fact]
        public void RespetaElMaximoDeResultados()
        {
            for (int i = 0; i < 15; i++)
                CrearCliente("Juan", $"Apellido{i:00}", i.ToString());

            using var db = _bd.NuevoContexto();
            Assert.Equal(10, ServicioClientes.Buscar(db, "juan").Count);
        }
    }
}
