using System;
using System.Windows;
using System.Windows.Threading;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Cartel de bienvenida que aparece después de iniciar sesión y se cierra solo
    public partial class BienvenidaWindow : Window
    {
        public static readonly TimeSpan Duracion = TimeSpan.FromSeconds(2);

        private readonly Action _alTerminar;

        // alTerminar: lo que se hace cuando el cartel se cierra (abrir la ventana principal)
        public BienvenidaWindow(Vendedor vendedor, Action alTerminar)
        {
            InitializeComponent();
            EscalaPantalla.AjustarDialogo(this);
            _alTerminar = alTerminar;
            TxtBienvenida.Text = $"Bienvenido, {vendedor.Nombre} {vendedor.Apellido}";

            var temporizador = new DispatcherTimer { Interval = Duracion };
            temporizador.Tick += (s, e) =>
            {
                temporizador.Stop();
                _alTerminar?.Invoke();
                Close();
            };
            temporizador.Start();
        }
    }
}
