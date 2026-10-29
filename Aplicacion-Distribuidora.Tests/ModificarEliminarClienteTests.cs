using Aplicacion_Distribuidora.Services;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    [Collection("BaseDeDatos")]
    public class ModificarEliminarClienteTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public ModificarEliminarClienteTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        // Datos válidos de un cliente; cada prueba cambia lo que necesita
        public static DatosCliente Datos(string nombre = "Ana", string apellido = "Prueba",
            string dni = "30111222", string tipo = "Contado") => new DatosCliente
        {
            Nombre = nombre,
            Apellido = apellido,
            DNI = dni,
            Telefono = new Telefono { Celular = true, CodigoArea = "381", Numero = "4567890" },
            Direccion = new Direccion { Calle = "Córdoba", Numero = "123", Localidad = "San Miguel de Tucumán", Provincia = "Tucumán" },
            TipoDeCliente = tipo
        };

        private Models.Cliente Leer(int id)
        {
            using var db = _bd.NuevoContexto();
            return db.Clientes.Find(id);
        }

        private void Modificar(int id, DatosCliente datos)
        {
            using var db = _bd.NuevoContexto();
            ServicioClientes.Modificar(db, id, datos);
        }

        // Pedido en cuenta corriente de 3 x $100 = $300
        private void CrearPedidoEnCuentaCorriente(Models.Cliente cliente)
        {
            var vendedor = _bd.CrearVendedor("v");
            var producto = _bd.CrearProducto("A1", 100, 10);
            var detalles = new List<DetallePedidoTemp>();
            ServicioPedidos.AgregarProducto(detalles, producto, 3);
            using var db = _bd.NuevoContexto();
            ServicioPedidos.Registrar(db, cliente.Id, vendedor.Id, "Retiro", detalles);
        }

        [Fact]
        public void Registrar_GuardaLosDatosProlijos()
        {
            var datos = Datos(nombre: "  ana   maría ", apellido: "de la fuente");
            datos.Direccion = new Direccion
            {
                Calle = "av. 25 de mayo", Numero = "1500", Piso = "2", Depto = "b",
                Localidad = "san miguel de tucumán", Provincia = "Tucumán"
            };

            int id;
            using (var db = _bd.NuevoContexto())
                id = ServicioClientes.Registrar(db, datos).Id;

            var guardado = Leer(id);
            Assert.Equal("Ana María", guardado.Nombre);
            Assert.Equal("De la Fuente", guardado.Apellido);
            Assert.Equal("30111222", guardado.DNI);
            Assert.Equal("+54 9 381 456-7890", guardado.Telefono);
            Assert.Equal("Av. 25 de Mayo 1500, Piso 2 Dpto B, San Miguel de Tucumán, Tucumán", guardado.Direccion);
            Assert.Equal("Contado", guardado.FormaDePago);
            Assert.Equal(0, guardado.Saldo);
        }

        // El caso reportado: datos al azar no se tienen que poder guardar
        [Fact]
        public void Registrar_DatosAlAzar_SeRechazaYNoSeGuardaNada()
        {
            var datos = new DatosCliente
            {
                Nombre = "asd123", Apellido = "!!", DNI = "abc",
                Telefono = new Telefono { CodigoArea = "0381", Numero = "12" },
                Direccion = new Direccion { Calle = ",,,", Numero = "x", Localidad = "123", Provincia = "Narnia" },
                TipoDeCliente = ""
            };

            using (var db = _bd.NuevoContexto())
            {
                var errores = ServicioClientes.Validar(db, datos);
                Assert.Equal(
                    new[] { "Apellido", "Area", "Calle", "DNI", "Localidad", "Nombre", "Numero", "Provincia", "Tipo" },
                    errores.Keys.OrderBy(k => k));

                Assert.Throws<DatosClienteInvalidos>(() => ServicioClientes.Registrar(db, datos));
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Empty(verificar.Clientes);
        }

        // Dos personas distintas pueden llamarse igual; lo que no se puede repetir es el DNI
        [Fact]
        public void DniRepetido_SeRechaza_PeroNombreRepetidoNo()
        {
            using (var db = _bd.NuevoContexto())
            {
                ServicioClientes.Registrar(db, Datos(nombre: "Juan", apellido: "Pérez", dni: "30111222"));
                ServicioClientes.Registrar(db, Datos(nombre: "Juan", apellido: "Pérez", dni: "28999888"));

                var errores = ServicioClientes.Validar(db, Datos(nombre: "Otro", dni: "30111222"));
                Assert.Contains("Juan Pérez", errores["DNI"]);
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Equal(2, verificar.Clientes.Count());
        }

        [Fact]
        public void Modificar_GuardaTodosLosDatos()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");
            var datos = Datos(nombre: "Ana Laura", apellido: "López", tipo: "CuentaCorriente");
            datos.Telefono = new Telefono { Celular = false, CodigoArea = "11", Numero = "45678901" };

            Modificar(cliente.Id, datos);

            var guardado = Leer(cliente.Id);
            Assert.Equal("Ana Laura", guardado.Nombre);
            Assert.Equal("López", guardado.Apellido);
            Assert.Equal("+54 11 4567-8901", guardado.Telefono);
            Assert.Equal("Córdoba 123, San Miguel de Tucumán, Tucumán", guardado.Direccion);
            Assert.Equal("CuentaCorriente", guardado.FormaDePago);
        }

        [Fact]
        public void Modificar_ConservaElSaldo()
        {
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            CrearPedidoEnCuentaCorriente(cliente);

            Modificar(cliente.Id, Datos(nombre: "Ana Laura", tipo: "CuentaCorriente"));

            Assert.Equal(300, Leer(cliente.Id).Saldo);
        }

        // Modificar sin cambiar el DNI no lo toma como repetido (es el mismo cliente)
        [Fact]
        public void Modificar_ConSuPropioDni_NoEsDuplicado()
        {
            int id;
            using (var db = _bd.NuevoContexto())
                id = ServicioClientes.Registrar(db, Datos(dni: "30111222")).Id;

            Modificar(id, Datos(dni: "30111222", apellido: "Gómez"));

            Assert.Equal("Gómez", Leer(id).Apellido);
        }

        [Fact]
        public void Modificar_ConElDniDeOtroCliente_SeRechaza()
        {
            int otro, ana;
            using (var db = _bd.NuevoContexto())
            {
                otro = ServicioClientes.Registrar(db, Datos(nombre: "Juan", dni: "28999888")).Id;
                ana = ServicioClientes.Registrar(db, Datos(nombre: "Ana", dni: "30111222")).Id;
            }

            Assert.Throws<DatosClienteInvalidos>(() => Modificar(ana, Datos(nombre: "Ana", dni: "28999888")));
            Assert.Equal("30111222", Leer(ana).DNI);
        }

        // Si pasara a contado con deuda, la deuda dejaría de aparecer en Cuentas corrientes
        [Fact]
        public void ClienteConDeuda_NoPuedePasarAContado()
        {
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            CrearPedidoEnCuentaCorriente(cliente);

            Assert.Throws<InvalidOperationException>(() => Modificar(cliente.Id, Datos(tipo: "Contado")));
            Assert.Equal("CuentaCorriente", Leer(cliente.Id).FormaDePago);
        }

        [Fact]
        public void ClienteSinDeuda_PuedePasarAContado()
        {
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");

            Modificar(cliente.Id, Datos(tipo: "Contado"));

            Assert.Equal("Contado", Leer(cliente.Id).FormaDePago);
        }

        [Fact]
        public void Eliminar_ClienteSinPedidos_LoBorra()
        {
            var cliente = _bd.CrearCliente("Ana", "Contado");

            using (var db = _bd.NuevoContexto())
                ServicioClientes.Eliminar(db, cliente.Id);

            Assert.Null(Leer(cliente.Id));
        }

        // La base borra en cascada los pedidos y pagos del cliente: no se debe permitir
        [Fact]
        public void Eliminar_ClienteConPedidos_SeRechazaYNoSeBorraNada()
        {
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            CrearPedidoEnCuentaCorriente(cliente);

            using (var db = _bd.NuevoContexto())
            {
                var error = Assert.Throws<InvalidOperationException>(() => ServicioClientes.Eliminar(db, cliente.Id));
                Assert.Contains("1 pedido", error.Message);
            }

            Assert.NotNull(Leer(cliente.Id));
            using var verificar = _bd.NuevoContexto();
            Assert.Single(verificar.Pedidos);
        }
    }
}
