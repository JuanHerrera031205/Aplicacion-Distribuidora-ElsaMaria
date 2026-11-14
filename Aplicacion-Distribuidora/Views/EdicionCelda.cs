using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Aplicacion_Distribuidora.Views
{
    // Tablas con una columna editable (Cantidad en Modificar pedido, Mínimo en Stock):
    // con un solo clic en la celda ya se puede escribir (sin doble clic), y el número queda seleccionado
    // para reemplazarlo directamente. Solo los dígitos se pueden escribir.
    // Uso en XAML: vistas:EdicionCelda.UnClic="True" en el DataGrid.
    public static class EdicionCelda
    {
        public static readonly DependencyProperty UnClicProperty = DependencyProperty.RegisterAttached(
            "UnClic", typeof(bool), typeof(EdicionCelda), new PropertyMetadata(false, AlCambiar));

        public static bool GetUnClic(DependencyObject d) => (bool)d.GetValue(UnClicProperty);
        public static void SetUnClic(DependencyObject d, bool valor) => d.SetValue(UnClicProperty, valor);

        private static void AlCambiar(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not DataGrid tabla)
                return;

            tabla.PreviewMouseLeftButtonDown -= Clic;
            tabla.PreparingCellForEdit -= Preparar;
            if ((bool)e.NewValue)
            {
                tabla.PreviewMouseLeftButtonDown += Clic;
                tabla.PreparingCellForEdit += Preparar;
            }
        }

        // Clic en una celda editable: se la marca como actual y se empieza a editar
        private static void Clic(object sender, MouseButtonEventArgs e)
        {
            var tabla = (DataGrid)sender;
            var celda = Padre<DataGridCell>(e.OriginalSource as DependencyObject);
            if (celda == null || celda.IsEditing || celda.IsReadOnly || celda.Column is not DataGridTextColumn)
                return;

            if (!celda.IsFocused)
                celda.Focus();
            var fila = Padre<DataGridRow>(celda);
            if (fila != null && !fila.IsSelected)
                fila.IsSelected = true;
            tabla.CurrentCell = new DataGridCellInfo(celda);
            // Se maneja acá: si siguiera, el clic movería el cursor y perdería la selección del número
            if (tabla.BeginEdit())
                e.Handled = true;
        }

        // El campo de edición: el número seleccionado y solo dígitos
        private static void Preparar(object sender, DataGridPreparingCellForEditEventArgs e)
        {
            if (e.EditingElement is not TextBox campo)
                return;
            FiltroEntrada.SetTipo(campo, TipoEntrada.Digitos);
            campo.Focus();
            campo.SelectAll();
        }

        private static T Padre<T>(DependencyObject elemento) where T : DependencyObject
        {
            while (elemento != null && elemento is not T)
                elemento = elemento is Visual || elemento is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(elemento)
                    : LogicalTreeHelper.GetParent(elemento);
            return elemento as T;
        }
    }
}
