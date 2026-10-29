using Aplicacion_Distribuidora.Services;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Problema 1: los precios con punto se guardaban mal por el idioma de Windows (es-AR)
    public class ConversorNumerosTests
    {
        [Theory]
        [InlineData("1500", 1500)]
        [InlineData("1500,50", 1500.50)]
        [InlineData("1500.50", 1500.50)]
        [InlineData("1500.5", 1500.5)]
        [InlineData("3.500", 3500)]
        [InlineData("1.500,50", 1500.50)]
        [InlineData("1,500.50", 1500.50)]
        [InlineData("1.500.000", 1500000)]
        [InlineData("  250,75  ", 250.75)]
        [InlineData("0,99", 0.99)]
        public void ConvierteFormatosValidos(string texto, double esperado)
        {
            Assert.True(ConversorNumeros.TryParseDecimal(texto, out decimal valor));
            Assert.Equal((decimal)esperado, valor);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("abc")]
        [InlineData("12a")]
        [InlineData("1.500,50,3")]
        public void RechazaTextosInvalidos(string texto)
        {
            Assert.False(ConversorNumeros.TryParseDecimal(texto, out _));
        }
    }
}
