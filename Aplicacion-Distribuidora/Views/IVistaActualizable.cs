namespace Aplicacion_Distribuidora.Views
{
    // Las pantallas del menú se crean una sola vez y se reutilizan, para no perder lo que el usuario escribió.
    // Al volver a una pantalla se llama a Actualizar(): vuelve a leer los datos de la base (stock, pedidos,
    // clientes...) que pudieron cambiar en otra pantalla, sin borrar lo escrito en los campos.
    public interface IVistaActualizable
    {
        void Actualizar();
    }
}
