using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Lo que se le muestra al usuario antes de guardar una acción importante (registrar un pedido, un pago,
    // una compra, un cliente, modificarlos...). Uso:
    //   var c = new Confirmacion("Registrar pago").Dato("Pedido", "N° 12").Total("$ 5.000");
    //   if (!c.Pedir(this)) return;
    public class Confirmacion
    {
        public string Titulo { get; }
        public List<DatoConfirmacion> Datos { get; } = new List<DatoConfirmacion>();
        public List<string> Detalle { get; } = new List<string>();
        public string TextoTotal { get; private set; }
        public string TextoAviso { get; private set; }
        public string TextoBoton { get; private set; } = "✔ Confirmar";

        // Para las pruebas automáticas: responde en lugar de abrir la ventana (null = se abre la ventana)
        public static Func<Confirmacion, bool> Responder { get; set; }

        // La última confirmación que se pidió (para que las pruebas revisen qué se mostró)
        public static Confirmacion Ultima { get; private set; }

        public Confirmacion(string titulo) => Titulo = titulo;

        // Un dato vacío no se muestra (así no hace falta preguntar por cada campo opcional)
        public Confirmacion Dato(string etiqueta, string valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
                Datos.Add(new DatoConfirmacion { Etiqueta = etiqueta, Valor = valor });
            return this;
        }

        public Confirmacion Lineas(IEnumerable<string> lineas)
        {
            Detalle.AddRange(lineas);
            return this;
        }

        public Confirmacion Total(string total)
        {
            TextoTotal = total;
            return this;
        }

        // Advertencia (en amarillo): no impide confirmar, pero conviene leerla
        public Confirmacion Aviso(string aviso)
        {
            if (!string.IsNullOrWhiteSpace(aviso))
                TextoAviso = TextoAviso == null ? aviso : TextoAviso + "\n" + aviso;
            return this;
        }

        public Confirmacion Boton(string texto)
        {
            TextoBoton = texto;
            return this;
        }

        public string Valor(string etiqueta) => Datos.FirstOrDefault(d => d.Etiqueta == etiqueta)?.Valor;

        // Muestra el resumen. Devuelve true si el usuario confirmó.
        public bool Pedir(DependencyObject desde)
        {
            Ultima = this;
            if (Responder != null)
                return Responder(this);

            var ventana = new ConfirmarWindow(this) { Owner = Window.GetWindow(desde) };
            if (ventana.Owner != null)
                EscalaPantalla.AjustarDialogo(ventana);
            return ventana.ShowDialog() == true;
        }
    }

    public class DatoConfirmacion
    {
        public string Etiqueta { get; set; }
        public string Valor { get; set; }
    }

    public partial class ConfirmarWindow : Window
    {
        public ConfirmarWindow(Confirmacion confirmacion)
        {
            InitializeComponent();
            Title = confirmacion.Titulo;
            TxtTitulo.Text = confirmacion.Titulo;
            LstDatos.ItemsSource = confirmacion.Datos;
            BtnConfirmar.Content = confirmacion.TextoBoton;

            LstDetalle.ItemsSource = confirmacion.Detalle;
            PanelDetalle.Visibility = confirmacion.Detalle.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            TxtTotal.Text = confirmacion.TextoTotal;
            TxtTotal.Visibility = confirmacion.TextoTotal != null ? Visibility.Visible : Visibility.Collapsed;

            TxtAviso.Text = confirmacion.TextoAviso != null ? "⚠ " + confirmacion.TextoAviso : null;
            TxtAviso.Visibility = confirmacion.TextoAviso != null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnConfirmar_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
