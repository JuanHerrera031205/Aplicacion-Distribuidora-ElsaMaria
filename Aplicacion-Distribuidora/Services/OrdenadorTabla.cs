using System.ComponentModel;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Data;

namespace Aplicacion_Distribuidora.Services
{
    // Ordena una tabla (DataGrid) según lo elegido en los ComboBox "Ordenar por" y "Dirección".
    // Cada opción de "Ordenar por" guarda en su Tag el nombre de la propiedad (ej: "Fecha", "Cliente.Nombre"),
    // y cada opción de "Dirección" guarda "Asc" o "Desc".
    public static class OrdenadorTabla
    {
        public static void Aplicar(DataGrid tabla, ComboBox cmbOrdenarPor, ComboBox cmbDireccion)
        {
            // Durante InitializeComponent algunos controles todavía no existen
            if (tabla?.ItemsSource == null || cmbOrdenarPor == null || cmbDireccion == null)
                return;

            string propiedad = (cmbOrdenarPor.SelectedItem as ComboBoxItem)?.Tag as string;
            if (string.IsNullOrEmpty(propiedad))
                return;

            var direccion = (cmbDireccion.SelectedItem as ComboBoxItem)?.Tag as string == "Desc"
                ? ListSortDirection.Descending
                : ListSortDirection.Ascending;

            var vista = CollectionViewSource.GetDefaultView(tabla.ItemsSource);
            vista.SortDescriptions.Clear();
            vista.SortDescriptions.Add(new SortDescription(propiedad, direccion));

            // Muestra la flecha de orden en el encabezado de la columna correspondiente
            foreach (var columna in tabla.Columns)
                columna.SortDirection = columna.SortMemberPath == propiedad ? direccion : null;

            if (tabla.Items.Count > 0)
                tabla.ScrollIntoView(tabla.Items[0]);
        }
    }
}
