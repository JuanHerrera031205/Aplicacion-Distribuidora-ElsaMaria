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
    public partial class ProveedoresView : UserControl, IVistaActualizable
    {
        private int? _editandoId;
        private List<FilaProveedor> _proveedores = new List<FilaProveedor>();

        // "Compras" de un proveedor: la ventana principal abre el historial de compras filtrado por él
        public event Action<int> VerCompras;

        public ProveedoresView()
        {
            InitializeComponent();
            Cargar();
        }

        public void Actualizar() => Cargar();

        private void Cargar()
        {
            try
            {
                using var db = new AppDbContext();
                var resumen = ServicioProveedores.Resumen(db);
                _proveedores = db.Proveedores
                    .OrderByDescending(p => p.Activo).ThenBy(p => p.Nombre)
                    .ToList()
                    .Select(p => new FilaProveedor(p, resumen.TryGetValue(p.Id, out var r) ? r : (0, 0m, (DateTime?)null)))
                    .ToList();
            }
            catch (Exception ex)
            {
                _proveedores = new List<FilaProveedor>();
                Errores.Mostrar(ex, "cargar los proveedores");
            }
            Filtrar();
        }

        private void Filtrar()
        {
            var visibles = _proveedores.Where(p => p.Activo || ChkVerBajas.IsChecked == true).ToList();
            DgProveedores.ItemsSource = visibles;
            TxtListaVacia.Visibility = visibles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ChkVerBajas_Cambio(object sender, RoutedEventArgs e) => Filtrar();

        private DatosProveedor LeerFormulario() => new DatosProveedor
        {
            Nombre = TxtNombre.Text,
            Telefono = TxtTelefono.Text,
            Cuit = TxtCuit.Text,
            Observaciones = TxtObservaciones.Text
        };

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            TxtMensaje.Visibility = Visibility.Collapsed;
            if (string.IsNullOrWhiteSpace(TxtNombre.Text))
            {
                TxtMensaje.Text = "Ingresá el nombre del proveedor.";
                TxtMensaje.Visibility = Visibility.Visible;
                return;
            }
            var confirmacion = new Confirmacion(_editandoId == null ? "Agregar proveedor" : "Guardar cambios del proveedor")
                .Dato("Nombre", TextoPantalla.Normalizar(TxtNombre.Text))
                .Dato("Teléfono", TxtTelefono.Text.Trim())
                .Dato("CUIT", TxtCuit.Text.Trim())
                .Dato("Observaciones", TxtObservaciones.Text.Trim())
                .Boton(_editandoId == null ? "✔ Agregar proveedor" : "✔ Guardar cambios");
            if (!confirmacion.Pedir(this))
                return;

            try
            {
                using var db = new AppDbContext();
                if (_editandoId is int id)
                    ServicioProveedores.Modificar(db, id, LeerFormulario());
                else
                    ServicioProveedores.Registrar(db, LeerFormulario());
            }
            catch (InvalidOperationException ex)
            {
                TxtMensaje.Text = ex.Message;
                TxtMensaje.Visibility = Visibility.Visible;
                return;
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "guardar el proveedor");
                return;
            }

            Limpiar();
            Cargar();
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e) => Limpiar();

        private void Limpiar()
        {
            _editandoId = null;
            TxtNombre.Text = TxtTelefono.Text = TxtCuit.Text = TxtObservaciones.Text = "";
            TxtMensaje.Visibility = Visibility.Collapsed;
            TxtTituloFormulario.Text = "Nuevo proveedor";
            BtnGuardar.Content = "✔ Agregar proveedor";
            BtnCancelar.Content = "Limpiar";
        }

        private void BtnModificar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is not FilaProveedor fila)
                return;
            Limpiar();
            _editandoId = fila.Id;
            TxtNombre.Text = fila.Nombre;
            TxtTelefono.Text = fila.Telefono ?? "";
            TxtCuit.Text = fila.Cuit ?? "";
            TxtObservaciones.Text = fila.Observaciones ?? "";
            TxtTituloFormulario.Text = $"Modificar proveedor: {fila.Nombre}";
            BtnGuardar.Content = "✔ Guardar cambios";
            BtnCancelar.Content = "Cancelar";
            TxtNombre.Focus();
        }

        private void BtnCompras_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is FilaProveedor fila)
                VerCompras?.Invoke(fila.Id);
        }

        private void BtnEliminar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is not FilaProveedor fila)
                return;

            bool conCompras = fila.Compras > 0;
            var respuesta = MessageBox.Show(conCompras
                    ? $"\"{fila.Nombre}\" tiene compras registradas, así que no se puede borrar.\n\n¿Darlo de baja? No aparecerá al registrar compras nuevas; sus compras se conservan."
                    : $"¿Eliminar el proveedor \"{fila.Nombre}\"?",
                conCompras ? "Dar de baja proveedor" : "Eliminar proveedor",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (respuesta != MessageBoxResult.Yes)
                return;

            Ejecutar(db =>
            {
                if (conCompras) ServicioProveedores.CambiarActivo(db, fila.Id, false);
                else ServicioProveedores.Eliminar(db, fila.Id);
            });
            if (_editandoId == fila.Id)
                Limpiar();
        }

        private void BtnReactivar_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.DataContext is FilaProveedor fila)
                Ejecutar(db => ServicioProveedores.CambiarActivo(db, fila.Id, true));
        }

        private void Ejecutar(Action<AppDbContext> accion)
        {
            try
            {
                using var db = new AppDbContext();
                accion(db);
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                Errores.Mostrar(ex, "actualizar el proveedor");
            }
            Cargar();
        }
    }

    public class FilaProveedor
    {
        public FilaProveedor(Proveedor proveedor, (int Compras, decimal Total, DateTime? Ultima) resumen)
        {
            Id = proveedor.Id;
            Nombre = proveedor.Nombre;
            Telefono = proveedor.Telefono;
            Cuit = proveedor.Cuit;
            Observaciones = proveedor.Observaciones;
            Activo = proveedor.Activo;
            Compras = resumen.Compras;
            TotalComprado = resumen.Total;
            UltimaCompra = resumen.Ultima;
        }

        public int Id { get; }
        public string Nombre { get; }
        public string Telefono { get; }
        public string Cuit { get; }
        public string Observaciones { get; }
        public bool Activo { get; }
        public int Compras { get; }
        public decimal TotalComprado { get; }
        public DateTime? UltimaCompra { get; }
    }
}
