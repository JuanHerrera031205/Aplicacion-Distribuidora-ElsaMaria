using System;
using System.Windows;
using System.Windows.Controls;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Estado de cuenta de un cliente: datos, totales, pedidos y pagos. Se abre desde Clientes ("Ficha").
    public partial class FichaClienteView : UserControl, IVistaActualizable
    {
        private readonly int _clienteId;

        // Al tocar "Volver a Clientes"
        public event Action Volver;

        public FichaClienteView(int clienteId)
        {
            InitializeComponent();
            _clienteId = clienteId;
            Cargar();
        }

        public void Actualizar() => Cargar();

        private void Cargar()
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    var ficha = FichaCliente.Armar(db, _clienteId);
                    var c = ficha.Cliente;

                    TxtTitulo.Text = c.NombreCompleto;
                    TxtDni.Text = c.DNI;
                    TxtTelefono.Text = c.Telefono;
                    TxtDireccion.Text = c.Direccion;
                    TxtTipo.Text = TextoPantalla.Mostrar(c.FormaDePago);
                    TxtActivo.Text = c.Activo ? "Activo" : "Dado de baja";

                    TxtComprado.Text = $"{ficha.Comprado:C}";
                    int cancelados = ficha.Pedidos.Count(p => p.Estado == "Cancelado");
                    TxtCantidadPedidos.Text = $"{ficha.Pedidos.Count - cancelados} pedido(s)" +
                                              (cancelados > 0 ? $" + {cancelados} cancelado(s)" : "");
                    TxtPagado.Text = $"{ficha.Pagado:C}";
                    TxtDebe.Text = $"{ficha.Debe:C}";

                    DgPedidos.ItemsSource = ficha.Pedidos;
                    TxtSinPedidos.Visibility = ficha.Pedidos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                    DgPagos.ItemsSource = ficha.Pagos;
                    TxtSinPagos.Visibility = ficha.Pagos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "cargar la ficha del cliente");
            }
        }

        private void BtnVolver_Click(object sender, RoutedEventArgs e)
        {
            Volver?.Invoke();
        }
    }
}
