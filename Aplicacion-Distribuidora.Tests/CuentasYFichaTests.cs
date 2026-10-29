using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    public class ContrasenasTests
    {
        [Fact]
        public void Cifrar_NoGuardaLaContrasenaYSePuedeVerificar()
        {
            string guardada = ServicioContrasenas.Cifrar("secreta123");

            Assert.DoesNotContain("secreta123", guardada);
            Assert.True(ServicioContrasenas.EstaCifrada(guardada));
            Assert.True(ServicioContrasenas.Verificar("secreta123", guardada));
            Assert.False(ServicioContrasenas.Verificar("Secreta123", guardada));
            Assert.False(ServicioContrasenas.Verificar("", guardada));
        }

        // Cada vez se usa una sal distinta: la misma contraseña no queda igual guardada dos veces
        [Fact]
        public void Cifrar_DosVecesDaResultadosDistintos()
        {
            Assert.NotEqual(ServicioContrasenas.Cifrar("abc123"), ServicioContrasenas.Cifrar("abc123"));
        }

        // Las cuentas viejas tienen la contraseña sin cifrar: se siguen aceptando
        [Fact]
        public void Verificar_AceptaContrasenasViejasSinCifrar()
        {
            Assert.False(ServicioContrasenas.EstaCifrada("1234"));
            Assert.True(ServicioContrasenas.Verificar("1234", "1234"));
            Assert.False(ServicioContrasenas.Verificar("12345", "1234"));
        }

        [Theory]
        [InlineData("", "", "Ingresá")]
        [InlineData("abc", "abc", "al menos 6")]
        [InlineData("abcdef", "abcdeg", "no coinciden")]
        public void ValidarNueva_RechazaContrasenasInvalidas(string nueva, string repetida, string motivo)
        {
            Assert.Contains(motivo, ServicioContrasenas.ValidarNueva(nueva, repetida));
        }
    }

    [Collection("BaseDeDatos")]
    public class CuentasTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public CuentasTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        private static DatosVendedor Datos(string usuario = "juan.perez", string rol = Roles.Vendedor,
            string contrasena = "clave123", string repetida = null) => new DatosVendedor
        {
            Nombre = "juan", Apellido = "pérez", DNI = "30111222", Usuario = usuario, Rol = rol,
            Contrasena = contrasena, ContrasenaRepetida = repetida ?? contrasena
        };

        private Vendedor Crear(string usuario, string rol = Roles.Vendedor)
        {
            using var db = _bd.NuevoContexto();
            return ServicioVendedores.Registrar(db, Datos(usuario, rol));
        }

        [Fact]
        public void Registrar_GuardaLaContrasenaCifradaYPuedeIniciarSesion()
        {
            var cuenta = Crear("juan.perez");

            using var db = _bd.NuevoContexto();
            var guardada = db.Vendedores.Find(cuenta.Id);
            Assert.True(ServicioContrasenas.EstaCifrada(guardada.Contrasena));
            Assert.Equal("Juan", guardada.Nombre);   // se guarda prolijo, como los clientes
            Assert.Equal("Pérez", guardada.Apellido);

            Assert.Equal(cuenta.Id, ServicioVendedores.Autenticar(db, "juan.perez", "clave123").Id);
            Assert.Null(ServicioVendedores.Autenticar(db, "juan.perez", "otra"));
            Assert.Null(ServicioVendedores.Autenticar(db, "nadie", "clave123"));
        }

        // Una cuenta vieja con la contraseña sin cifrar puede entrar, y en ese momento se cifra
        [Fact]
        public void Autenticar_CifraLaContrasenaDeUnaCuentaVieja()
        {
            var vieja = _bd.CrearVendedor("viejo");   // contraseña "x", sin cifrar

            using (var db = _bd.NuevoContexto())
                Assert.NotNull(ServicioVendedores.Autenticar(db, "viejo", "x"));

            using var verificar = _bd.NuevoContexto();
            var guardada = verificar.Vendedores.Find(vieja.Id).Contrasena;
            Assert.True(ServicioContrasenas.EstaCifrada(guardada));
            Assert.NotNull(ServicioVendedores.Autenticar(verificar, "viejo", "x"));
        }

        [Fact]
        public void Validar_RechazaDatosInvalidosYUsuarioRepetido()
        {
            Crear("juan.perez");

            using var db = _bd.NuevoContexto();
            var errores = ServicioVendedores.Validar(db, new DatosVendedor
            {
                Nombre = "", Apellido = "123", DNI = "12", Usuario = "juan.perez", Rol = "", Contrasena = "abc", ContrasenaRepetida = "abc"
            });
            Assert.Equal(new[] { "Apellido", "Contrasena", "DNI", "Nombre", "Rol", "Usuario" }, errores.Keys.OrderBy(k => k));
            Assert.Contains("Ya hay una cuenta", errores["Usuario"]);

            Assert.Contains("Usuario", ServicioVendedores.Validar(db, Datos(usuario: "con espacio")).Keys);
        }

        // Al modificar, la contraseña vacía no se cambia
        [Fact]
        public void Modificar_SinContrasenaNoLaCambia()
        {
            var cuenta = Crear("juan.perez");

            using (var db = _bd.NuevoContexto())
                ServicioVendedores.Modificar(db, cuenta.Id, Datos(usuario: "juan.p", contrasena: ""));

            using var verificar = _bd.NuevoContexto();
            Assert.NotNull(ServicioVendedores.Autenticar(verificar, "juan.p", "clave123"));
        }

        [Fact]
        public void DarDeBaja_NoPuedeEntrarYSePuedeReactivar()
        {
            var admin = Crear("admin1", Roles.Administrador);
            var cuenta = Crear("juan.perez");

            using (var db = _bd.NuevoContexto())
                ServicioVendedores.DarDeBaja(db, cuenta.Id, admin.Id);

            using (var db = _bd.NuevoContexto())
            {
                var error = Assert.Throws<InvalidOperationException>(() => ServicioVendedores.Autenticar(db, "juan.perez", "clave123"));
                Assert.Contains("dada de baja", error.Message);
            }

            using (var db = _bd.NuevoContexto())
                ServicioVendedores.Reactivar(db, cuenta.Id);
            using (var db = _bd.NuevoContexto())
                Assert.NotNull(ServicioVendedores.Autenticar(db, "juan.perez", "clave123"));
        }

        [Fact]
        public void NoSePuedeDarDeBajaLaPropiaCuenta()
        {
            var admin = Crear("admin1", Roles.Administrador);
            Crear("admin2", Roles.Administrador);

            using var db = _bd.NuevoContexto();
            Assert.Contains("propia", Assert.Throws<InvalidOperationException>(
                () => ServicioVendedores.DarDeBaja(db, admin.Id, admin.Id)).Message);
        }

        // Siempre tiene que quedar un administrador activo
        [Fact]
        public void ElUnicoAdministrador_NoSePuedeBajarNiPasarAVendedor()
        {
            var admin = Crear("admin1", Roles.Administrador);
            var vendedor = Crear("vendedor1");

            using (var db = _bd.NuevoContexto())
            {
                Assert.Contains("único administrador", Assert.Throws<InvalidOperationException>(
                    () => ServicioVendedores.DarDeBaja(db, admin.Id, vendedor.Id)).Message);
                Assert.Contains("único administrador", Assert.Throws<InvalidOperationException>(
                    () => ServicioVendedores.Modificar(db, admin.Id, Datos("admin1", Roles.Vendedor, ""))).Message);
            }

            // Con otro administrador, sí
            Crear("admin2", Roles.Administrador);
            using (var db = _bd.NuevoContexto())
                ServicioVendedores.Modificar(db, admin.Id, Datos("admin1", Roles.Vendedor, ""));
        }

        [Fact]
        public void CambiarContrasena_PideLaActual()
        {
            var cuenta = Crear("juan.perez");

            using (var db = _bd.NuevoContexto())
            {
                Assert.Contains("actual", Assert.Throws<InvalidOperationException>(
                    () => ServicioVendedores.CambiarContrasena(db, cuenta.Id, "mal", "nueva123", "nueva123")).Message);
                ServicioVendedores.CambiarContrasena(db, cuenta.Id, "clave123", "nueva123", "nueva123");
            }

            using var verificar = _bd.NuevoContexto();
            Assert.Null(ServicioVendedores.Autenticar(verificar, "juan.perez", "clave123"));
            Assert.NotNull(ServicioVendedores.Autenticar(verificar, "juan.perez", "nueva123"));
        }

        [Fact]
        public void SoloElAdministradorVeLaAdministracion()
        {
            Assert.True(new Vendedor { Rol = "Administrador" }.EsAdministrador);
            Assert.False(new Vendedor { Rol = "Vendedor" }.EsAdministrador);
            Assert.False(new Vendedor { Rol = "Admin" }.EsAdministrador);   // un rol mal escrito no ve nada de más
        }
    }

    [Collection("BaseDeDatos")]
    public class FichaClienteTests
    {
        private readonly BaseDeDatosPruebas _bd;

        public FichaClienteTests(BaseDeDatosPruebas bd)
        {
            _bd = bd;
            _bd.Limpiar();
        }

        [Fact]
        public void Ficha_MuestraPedidosPagosYTotales()
        {
            var vendedor = _bd.CrearVendedor("v");
            var cliente = _bd.CrearCliente("Ana", "CuentaCorriente");
            var otro = _bd.CrearCliente("Luis", "Contado");
            var producto = _bd.CrearProducto("A1", 100, 50);

            int Pedido(Cliente c)
            {
                var detalles = new List<DetallePedidoTemp>();
                ServicioPedidos.AgregarProducto(detalles, producto, 1);
                using var db = _bd.NuevoContexto();
                return ServicioPedidos.Registrar(db, c.Id, vendedor.Id, "Retiro", detalles).Id;
            }

            int pagado = Pedido(cliente), parcial = Pedido(cliente), sinPagar = Pedido(cliente), cancelado = Pedido(cliente);
            Pedido(otro);   // de otro cliente: no aparece

            using (var db = _bd.NuevoContexto())
            {
                ServicioPagos.Registrar(db, pagado, "Efectivo");
                ServicioPagos.Registrar(db, parcial, "Transferencia", 30);
                ServicioPagos.Registrar(db, cancelado, "Efectivo");
                ServicioPedidos.Cancelar(db, cancelado);   // su pago queda anulado
            }

            using var verificar = _bd.NuevoContexto();
            var ficha = FichaCliente.Armar(verificar, cliente.Id);

            Assert.Equal(4, ficha.Pedidos.Count);
            Assert.Equal(300, ficha.Comprado);   // el cancelado no cuenta
            Assert.Equal(130, ficha.Pagado);     // 100 + 30 (el pago anulado no cuenta)
            Assert.Equal(170, ficha.Debe);       // 70 del parcial + 100 del que no pagó
            Assert.Equal(ficha.Debe, verificar.Clientes.Find(cliente.Id).Saldo);   // coincide con su saldo

            var porId = ficha.Pedidos.ToDictionary(p => p.Id);
            Assert.Equal("Pagado", porId[pagado].PagoTexto);
            Assert.Equal("Parcial", porId[parcial].PagoTexto);
            Assert.Equal(70, porId[parcial].Falta);
            Assert.Equal("Sin pagar", porId[sinPagar].PagoTexto);
            Assert.Equal(0, porId[cancelado].Falta);

            Assert.Equal(3, ficha.Pagos.Count);
            Assert.Single(ficha.Pagos, pg => pg.Anulado && pg.PedidoId == cancelado);
        }
    }
}
