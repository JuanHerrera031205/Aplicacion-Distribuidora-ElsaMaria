using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aplicacion_Distribuidora.Services;
using Xunit;

namespace Aplicacion_Distribuidora.Tests
{
    // Tamaño de la interfaz según la ventana (medidas en unidades de WPF, ya con la escala de Windows aplicada)
    public class EscalaPantallaTests
    {
        // WPF necesita un hilo STA para crear ventanas
        private static void EnSta(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() => { try { accion(); } catch (Exception ex) { error = ex; } });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null)
                throw new Exception("Falló en el hilo STA", error);
        }

        [Theory]
        [InlineData(1382, 744, 1.0)]    // notebook de 1366 × 768
        [InlineData(1936, 1048, 1.4)]   // monitor Full HD
        [InlineData(2576, 1408, 1.85)]  // monitor 2K
        [InlineData(3856, 2128, 2.8)]   // monitor 4K
        public void Calcular_CreceConLaPantalla(double ancho, double alto, double esperada)
        {
            Assert.Equal(esperada, EscalaPantalla.Calcular(ancho, alto), 2);
        }

        // En una pantalla ultra ancha manda el alto, para que no se corte el contenido
        [Fact]
        public void Calcular_UsaElLadoQueMenosSobra()
        {
            Assert.Equal(2.0, EscalaPantalla.Calcular(5000, 1400), 2);
        }

        [Theory]
        [InlineData(300, 200, EscalaPantalla.EscalaMinima)]
        [InlineData(20000, 20000, EscalaPantalla.EscalaMaxima)]
        public void Calcular_RespetaLosTopes(double ancho, double alto, double esperada)
        {
            Assert.Equal(esperada, EscalaPantalla.Calcular(ancho, alto), 2);
        }

        [Fact]
        public void AjustarDialogo_NoSeSaleDeLaPantalla()
        {
            EnSta(() =>
            {
                var ventana = new Window { Width = 900, Height = 5000, Content = new Grid() };

                EscalaPantalla.AjustarDialogo(ventana);

                Assert.True(ventana.Height <= SystemParameters.WorkArea.Height);
                Assert.IsType<ScaleTransform>(((FrameworkElement)ventana.Content).LayoutTransform);
            });
        }
    }
}
