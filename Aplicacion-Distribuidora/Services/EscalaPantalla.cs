using System;
using System.Windows;
using System.Windows.Media;

namespace Aplicacion_Distribuidora.Services
{
    // Agranda o achica toda la interfaz según el espacio disponible, para que en una pantalla grande
    // las letras, las tablas y los botones crezcan juntos en lugar de dejar espacios vacíos.
    // Las pantallas están diseñadas para AnchoBase × AltoBase (la ventana de una notebook de 1366 × 768).
    public static class EscalaPantalla
    {
        public const double AnchoBase = 1366;
        public const double AltoBase = 700;
        public const double EscalaMinima = 0.75;
        public const double EscalaMaxima = 3;

        // De a pasos, para que no se redibuje todo por cada píxel al cambiar el tamaño de la ventana
        private const double Paso = 0.05;

        // Manda el lado que menos sobra: así el contenido siempre entra sin cortarse
        public static double Calcular(double ancho, double alto)
        {
            double escala = Math.Min(ancho / AnchoBase, alto / AltoBase);
            return Math.Clamp(Math.Floor(escala / Paso) * Paso, EscalaMinima, EscalaMaxima);
        }

        // Para la ventana principal: la escala acompaña al tamaño de la ventana
        public static void Seguir(Window ventana)
        {
            var escala = new ScaleTransform();
            ((FrameworkElement)ventana.Content).LayoutTransform = escala;
            ventana.SizeChanged += (s, e) =>
                escala.ScaleX = escala.ScaleY = Calcular(ventana.ActualWidth, ventana.ActualHeight);
        }

        // Para ventanas de tamaño fijo: se agrandan una sola vez al abrirse, sin salirse de la pantalla.
        // Se llama con el Owner ya asignado, si lo tiene, para usar la pantalla donde está esa ventana.
        public static void AjustarDialogo(Window ventana)
        {
            var dueño = ventana.Owner;
            double ancho = dueño?.ActualWidth ?? SystemParameters.WorkArea.Width;
            double alto = dueño?.ActualHeight ?? SystemParameters.WorkArea.Height;

            double escala = Calcular(ancho, alto);
            ventana.Width = Math.Min(ventana.Width * escala, ancho);
            ventana.Height = Math.Min(ventana.Height * escala, alto);
            ((FrameworkElement)ventana.Content).LayoutTransform = new ScaleTransform(escala, escala);
        }
    }
}
