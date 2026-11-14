using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Aplicacion_Distribuidora.Services;

namespace Aplicacion_Distribuidora.Views
{
    // Lista de todos los clientes, con lo que debe cada uno. Reemplaza a "Cuentas corrientes"
    // (con el filtro "Cuenta corriente" se ven solo esas cuentas) y a la lista que había en Registrar cliente.
    public partial class ClientesView : UserControl, IVistaActualizable
    {
        private List<FilaCliente> _clientes = new List<FilaCliente>();

        // Al tocar "Modificar": la ventana principal abre el formulario de Registrar cliente con sus datos
        public event Action<Cliente> ModificarCliente;

        // Al tocar "Ficha" (o doble clic en la fila): la ventana principal abre el estado de cuenta del cliente
        public event Action<Cliente> VerFicha;

        public ClientesView()
        {
            InitializeComponent();
            CargarClientes();
        }

        // Al volver a esta pantalla se leen otra vez los clientes y lo que deben, sin borrar los filtros
        public void Actualizar() => CargarClientes();

        private void CargarClientes()
        {
            try
            {
                using (var db = new AppDbContext())
                {
                    var deudas = ServicioPagos.DeudaPorCliente(db);

                    // Se leen también los dados de baja: se muestran solo si se marca "Mostrar dados de baja".
                    // Los compradores anónimos no: sus ventas se ven en "Registro de ventas".
                    _clientes = db.Clientes
                        .Where(c => !c.Anonimo)
                        .OrderBy(c => c.Nombre)
                        .ThenBy(c => c.Apellido)
                        .ToList()
                        .Select(c => new FilaCliente(c, deudas.GetValueOrDefault(c.Id)))
                        .ToList();
                }
            }
            catch (Exception ex)
            {
                _clientes = new List<FilaCliente>();
                Errores.Mostrar(ex, "cargar clientes");
            }

            Filtrar();
        }

        private void Filtro_Cambio(object sender, RoutedEventArgs e)
        {
            Filtrar();
        }

        // Cada palabra buscada tiene que aparecer en el nombre, el apellido o el DNI (sin importar tildes)
        private void Filtrar()
        {
            // Durante InitializeComponent el ComboBox avisa su primera selección antes de que exista la tabla
            if (DgClientes == null || TxtListaVacia == null)
                return;

            bool verBajas = ChkVerBajas.IsChecked == true;
            bool soloDeudores = ChkSoloDeudores.IsChecked == true;
            string tipo = (CmbTipo.SelectedItem as ComboBoxItem)?.Tag as string;

            var visibles = _clientes
                .Where(f => f.Activo || verBajas)
                .Where(f => !soloDeudores || f.Debe > 0)
                .Where(f => string.IsNullOrEmpty(tipo) || f.FormaDePago == tipo)
                .Where(f => TextoPantalla.Coincide(TxtBuscar.Text, f.Nombre, f.Apellido, f.DNI))
                .ToList();

            DgClientes.ItemsSource = visibles;
            TxtListaVacia.Visibility = visibles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtTotalDeuda.Text = $"Deben en total: {visibles.Sum(f => f.Debe):C}";
        }

        private void BtnFicha_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is FilaCliente fila)
                VerFicha?.Invoke(fila.Cliente);
        }

        private void DgClientes_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // Solo si el doble clic fue sobre una fila (no sobre el encabezado ni sobre un botón)
            if (e.OriginalSource is DependencyObject origen && BuscarPadre<Button>(origen) == null
                && BuscarPadre<DataGridRow>(origen)?.Item is FilaCliente fila)
                VerFicha?.Invoke(fila.Cliente);
        }

        private static T BuscarPadre<T>(DependencyObject elemento) where T : DependencyObject
        {
            while (elemento != null && elemento is not T)
                elemento = System.Windows.Media.VisualTreeHelper.GetParent(elemento);
            return elemento as T;
        }

        private void BtnModificar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is FilaCliente fila)
                ModificarCliente?.Invoke(fila.Cliente);
        }

        private void BtnReactivar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is not FilaCliente fila)
                return;

            try
            {
                using (var db = new AppDbContext())
                {
                    ServicioClientes.Reactivar(db, fila.Cliente.Id);
                }
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "reactivar");
            }

            CargarClientes();
        }

        private void BtnEliminar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is not FilaCliente fila)
                return;
            var cliente = fila.Cliente;

            try
            {
                using (var db = new AppDbContext())
                {
                    int pedidos = ServicioClientes.CantidadDePedidos(db, cliente.Id);
                    if (pedidos > 0)
                    {
                        // Borrarlo borraría su historial: se ofrece darlo de baja, igual que con los productos
                        var respuesta = MessageBox.Show(
                            $"{cliente.NombreCompleto} tiene {pedidos} pedido(s) registrado(s), así que no se puede " +
                            "borrar sin perder ese historial.\n\n" +
                            "¿Querés darlo de baja? Dejará de aparecer en las listas y no se le podrán registrar pedidos. " +
                            "Si más adelante se registra un cliente con su DNI, se vuelve a activar.",
                            "Dar de baja cliente", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);

                        if (respuesta != MessageBoxResult.Yes)
                            return;

                        ServicioClientes.DarDeBaja(db, cliente.Id);
                    }
                    else
                    {
                        var respuesta = MessageBox.Show(
                            $"¿Eliminar definitivamente a {cliente.NombreCompleto} (DNI {cliente.DNI})?\n\n" +
                            "Esta acción no se puede deshacer.",
                            "Eliminar cliente", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);

                        if (respuesta != MessageBoxResult.Yes)
                            return;

                        ServicioClientes.Eliminar(db, cliente.Id);
                    }
                }
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "No se puede eliminar", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "eliminar");
            }

            CargarClientes();
        }
    }

    // Una fila de la lista de clientes: el cliente y lo que debe
    public class FilaCliente
    {
        public FilaCliente(Cliente cliente, decimal debe)
        {
            Cliente = cliente;
            Debe = debe;
        }

        public Cliente Cliente { get; }
        public decimal Debe { get; }

        public string Nombre => Cliente.Nombre;
        public string Apellido => Cliente.Apellido;
        public string DNI => Cliente.DNI;
        public string Telefono => Cliente.Telefono;
        public string Direccion => Cliente.Direccion;
        public string FormaDePago => Cliente.FormaDePago;
        public string ListaPrecios => Cliente.ListaPrecios;
        public bool Activo => Cliente.Activo;
    }
}
