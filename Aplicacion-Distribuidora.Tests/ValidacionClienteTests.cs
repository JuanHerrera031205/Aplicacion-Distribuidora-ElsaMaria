using Aplicacion_Distribuidora.Services;
using Aplicacion_Distribuidora.Views;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    public class ValidacionClienteTests
    {
        private static Dictionary<string, string> Errores(Action<DatosCliente> cambiar)
        {
            var datos = ModificarEliminarClienteTests.Datos();
            cambiar(datos);
            return ValidacionCliente.Validar(datos);
        }

        [Fact]
        public void DatosCorrectos_NoTienenErrores()
        {
            Assert.Empty(ValidacionCliente.Validar(ModificarEliminarClienteTests.Datos()));
        }

        [Theory]
        [InlineData("Juan")]
        [InlineData("María José")]
        [InlineData("O'Connor")]
        [InlineData("Pérez-Gil")]
        [InlineData("Ñandú")]
        public void Nombres_Validos(string nombre)
        {
            Assert.False(Errores(d => d.Nombre = nombre).ContainsKey("Nombre"));
        }

        [Theory]
        [InlineData("Juan2", "no puede tener números")]
        [InlineData("123", "no puede tener números")]
        [InlineData("", "Ingresá")]
        [InlineData("   ", "Ingresá")]
        [InlineData("J", "entre 2 y 50")]
        [InlineData("Juan!", "solo puede tener letras")]
        [InlineData("--", "solo puede tener letras")]
        public void Nombres_Invalidos(string nombre, string mensaje)
        {
            Assert.Contains(mensaje, Errores(d => d.Nombre = nombre)["Nombre"]);
            Assert.Contains(mensaje, Errores(d => d.Apellido = nombre)["Apellido"]);
        }

        [Theory]
        [InlineData("1234567", true)]
        [InlineData("30111222", true)]
        [InlineData("123456", false)]       // muy corto
        [InlineData("123456789", false)]    // muy largo
        [InlineData("30.111.222", false)]   // con puntos
        [InlineData("3011122A", false)]     // con letras
        [InlineData("", false)]
        public void Dni(string dni, bool valido)
        {
            Assert.Equal(valido, !Errores(d => d.DNI = dni).ContainsKey("DNI"));
        }

        // Argentina: código de área + número = 10 dígitos, y el guion depende del largo del área
        [Theory]
        [InlineData("11", "45678901", "+54 9 11 4567-8901")]
        [InlineData("381", "4567890", "+54 9 381 456-7890")]
        [InlineData("3865", "456789", "+54 9 3865 45-6789")]
        public void TelefonoArgentino_FormatoSegunCodigoDeArea(string area, string numero, string esperado)
        {
            var telefono = new Telefono { Celular = true, CodigoArea = area, Numero = numero };
            Assert.Empty(Errores(d => d.Telefono = telefono));
            Assert.Equal(esperado, telefono.ToString());
        }

        [Fact]
        public void TelefonoFijo_NoLlevaEl9()
        {
            var telefono = new Telefono { Celular = false, CodigoArea = "381", Numero = "4567890" };
            Assert.Equal("+54 381 456-7890", telefono.ToString());
        }

        [Theory]
        [InlineData("0381", "4567890", "Area", "sin el 0")]
        [InlineData("", "4567890", "Area", "código de área")]
        [InlineData("1", "4567890", "Area", "de 2 a 4")]
        [InlineData("381", "456789", "Telefono", "7 dígitos")]
        [InlineData("381", "45678901", "Telefono", "7 dígitos")]
        [InlineData("381", "154567890", "Telefono", "sin el 15")]
        [InlineData("381", "", "Telefono", "Ingresá")]
        public void TelefonoArgentino_Invalido(string area, string numero, string campo, string mensaje)
        {
            var errores = Errores(d => d.Telefono = new Telefono { CodigoArea = area, Numero = numero });
            Assert.Contains(mensaje, errores[campo]);
        }

        // Todos los teléfonos se guardan con el código de Argentina y el guion
        [Theory]
        [InlineData(true, "11", "45678901")]
        [InlineData(false, "381", "4567890")]
        [InlineData(true, "3865", "456789")]
        public void Telefono_SiempreSeGuardaConElCodigoDeArgentina(bool celular, string area, string numero)
        {
            string guardado = new Telefono { Celular = celular, CodigoArea = area, Numero = numero }.ToString();
            Assert.StartsWith("+54 ", guardado);
            Assert.Contains("-", guardado);
        }

        [Theory]
        [InlineData("+54 9 381 456-7890", true, "381", "4567890")]
        [InlineData("+54 11 4567-8901", false, "11", "45678901")]
        [InlineData("3814567890", true, "381", "4567890")]     // formato viejo, sin código de país
        [InlineData("1145678901", true, "11", "45678901")]     // formato viejo de Buenos Aires
        public void Telefono_SeLeeDesdeLoGuardado(string guardado, bool celular, string area, string numero)
        {
            var t = Telefono.Leer(guardado);
            Assert.Equal(celular, t.Celular);
            Assert.Equal(area, t.CodigoArea);
            Assert.Equal(numero, t.Numero);
        }

        [Theory]
        [InlineData("Córdoba", "123", "", "", "Córdoba 123, San Miguel de Tucumán, Tucumán")]
        [InlineData("Av. 9 de Julio", "1500", "2", "B", "Av. 9 de Julio 1500, Piso 2 Dpto B, San Miguel de Tucumán, Tucumán")]
        [InlineData("Calle 25", "40", "", "4A", "Calle 25 40, Dpto 4A, San Miguel de Tucumán, Tucumán")]
        public void Direccion_SeGuardaYSeVuelveALeer(string calle, string numero, string piso, string depto, string texto)
        {
            var dir = new Direccion
            {
                Calle = calle, Numero = numero, Piso = piso, Depto = depto,
                Localidad = "San Miguel de Tucumán", Provincia = "Tucumán"
            };
            Assert.Equal(texto, dir.ToString());

            var leida = Direccion.Leer(texto);
            Assert.Equal(calle, leida.Calle);
            Assert.Equal(numero, leida.Numero);
            Assert.Equal(piso, leida.Piso);
            Assert.Equal(depto, leida.Depto);
            Assert.Equal("San Miguel de Tucumán", leida.Localidad);
            Assert.Equal("Tucumán", leida.Provincia);
        }

        [Fact]
        public void DireccionVieja_SeSeparaEnCalleYNumero()
        {
            var dir = Direccion.Leer("Av. Mitre 123");
            Assert.Equal("Av. Mitre", dir.Calle);
            Assert.Equal("123", dir.Numero);
            Assert.Equal("", dir.Localidad);
        }

        [Theory]
        [InlineData("Calle", "", "La calle", "Ingresá la calle")]
        [InlineData("Numero", "abc", "", "solo lleva números")]
        [InlineData("Piso", "2B", "", "solo lleva números")]
        [InlineData("Localidad", "Tucumán 2", "", "solo puede tener letras")]
        [InlineData("Provincia", "Narnia", "", "Elegí la provincia")]
        public void Direccion_Invalida(string campo, string valor, string _, string mensaje)
        {
            var errores = Errores(d =>
            {
                switch (campo)
                {
                    case "Calle": d.Direccion.Calle = valor; break;
                    case "Numero": d.Direccion.Numero = valor; break;
                    case "Piso": d.Direccion.Piso = valor; break;
                    case "Localidad": d.Direccion.Localidad = valor; break;
                    case "Provincia": d.Direccion.Provincia = valor; break;
                }
            });
            Assert.Contains(mensaje, errores[campo]);
        }

        [Theory]
        [InlineData("juan  cruz", "Juan Cruz")]
        [InlineData("maría de los ángeles", "María de los Ángeles")]
        [InlineData("av. 25 de mayo", "Av. 25 de Mayo")]
        [InlineData("DE LA FUENTE", "DE la FUENTE")]   // las mayúsculas escritas se respetan, salvo en conectores
        public void Capitalizar(string texto, string esperado)
        {
            Assert.Equal(esperado, ValidacionCliente.Capitalizar(texto));
        }

        // Qué se puede escribir en cada tipo de campo
        [Theory]
        [InlineData(TipoEntrada.Letras, "Ana María O'Connor-Pérez", "1@,")]
        [InlineData(TipoEntrada.Digitos, "0123456789", "a -.")]
        [InlineData(TipoEntrada.Alfanumerico, "4B", " -.")]
        [InlineData(TipoEntrada.Calle, "Av. 9 de Julio", ",;@")]
        public void FiltroDeEntrada(TipoEntrada tipo, string permitidos, string bloqueados)
        {
            Assert.All(permitidos, c => Assert.True(FiltroEntrada.Permitido(c, tipo), $"'{c}' debería poder escribirse"));
            Assert.All(bloqueados, c => Assert.False(FiltroEntrada.Permitido(c, tipo), $"'{c}' no debería poder escribirse"));
        }
    }
}
