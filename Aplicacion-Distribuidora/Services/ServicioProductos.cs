using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;

namespace Aplicacion_Distribuidora.Services
{
    // Reglas de negocio para el ingreso de productos al stock.
    // Los errores de validación se informan con InvalidOperationException, cuyo mensaje se muestra tal cual al usuario.
    public static class ServicioProductos
    {
        public static readonly string[] CategoriasBase = { "Gaseosa", "Agua", "Cerveza", "Jugo", "Energizante", "Otro" };

        // El código se arma con el Id que MySQL le asigna al producto. MySQL nunca reutiliza un Id,
        // ni siquiera después de borrar productos, así que el código nunca se repite.
        public static string GenerarCodigo(int productoId) => $"P{productoId:D5}";

        // Un producto es el mismo si coinciden nombre y marca, sin importar mayúsculas, tildes ni espacios de más
        // ("Agua Mineral" = "água  mineral"). Es la única regla: la usan la pantalla, la lista del ingreso y el guardado.
        public static bool MismoTexto(string a, string b) =>
            string.Compare(TextoPantalla.Normalizar(a), TextoPantalla.Normalizar(b), CultureInfo.CurrentCulture,
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0;

        public static bool MismoProducto(string nombreA, string marcaA, string nombreB, string marcaB) =>
            MismoTexto(nombreA, nombreB) && MismoTexto(marcaA, marcaB);

        // Busca el producto en la base. Se buscan también los dados de baja, para reactivarlos en lugar de duplicarlos.
        // La base ya compara sin mayúsculas ni tildes (intercalación utf8mb4_0900_ai_ci); igual se vuelve a
        // controlar con MismoProducto para que el resultado sea exactamente el de la regla.
        public static Producto BuscarExistente(AppDbContext db, string nombre, string marca)
        {
            nombre = TextoPantalla.Normalizar(nombre);
            marca = TextoPantalla.Normalizar(marca);
            return db.Productos
                .Where(p => p.Nombre == nombre && p.Marca == marca)
                .AsEnumerable()
                .FirstOrDefault(p => MismoProducto(p.Nombre, p.Marca, nombre, marca));
        }

        // Agrega un producto a la lista del ingreso que se está armando.
        // Si ya estaba en la lista (mismo nombre y marca), suma la cantidad en la misma línea.
        public static void AgregarALista(List<IngresoProductoTemp> lista, IngresoProductoTemp ingreso)
        {
            ingreso.Nombre = TextoPantalla.Normalizar(ingreso.Nombre);
            ingreso.Marca = TextoPantalla.Normalizar(ingreso.Marca);
            ingreso.Categoria = TextoPantalla.Normalizar(ingreso.Categoria);

            if (ingreso.Nombre == "" || ingreso.Marca == "" || ingreso.Categoria == "")
                throw new InvalidOperationException("Completá nombre, marca y categoría.");
            if (ingreso.Precio <= 0)
                throw new InvalidOperationException("El precio ingresado no es válido.");
            if (ingreso.Cantidad <= 0)
                throw new InvalidOperationException("La cantidad ingresada no es válida.");

            var igual = lista.FirstOrDefault(i => MismoProducto(i.Nombre, i.Marca, ingreso.Nombre, ingreso.Marca));

            if (ingreso.StockMinimo < 0)
                throw new InvalidOperationException("El stock mínimo no puede ser negativo.");

            if (igual != null)
            {
                igual.Cantidad += ingreso.Cantidad;
                igual.Precio = ingreso.Precio;
                igual.Categoria = ingreso.Categoria;
                igual.StockMinimo = ingreso.StockMinimo ?? igual.StockMinimo;
                return;
            }

            lista.Add(ingreso);
        }

        // Guarda todo el ingreso: los productos que ya existen suman stock (y actualizan precio y categoría),
        // los nuevos se crean con un código automático. Si algo falla no se guarda nada.
        public static List<Producto> RegistrarIngreso(AppDbContext db, List<IngresoProductoTemp> lista)
        {
            if (lista == null || lista.Count == 0)
                throw new InvalidOperationException("Agregá al menos un producto a la lista.");

            using var transaccion = db.Database.BeginTransaction();

            var guardados = new List<Producto>();
            var nuevos = new List<Producto>();

            foreach (var ingreso in lista)
            {
                // Primero entre los que se crean en este mismo ingreso: todavía no están en la base,
                // y sin esto dos líneas del mismo producto nuevo lo crearían dos veces
                var producto = nuevos.FirstOrDefault(p => MismoProducto(p.Nombre, p.Marca, ingreso.Nombre, ingreso.Marca))
                               ?? BuscarExistente(db, ingreso.Nombre, ingreso.Marca);
                if (producto != null)
                {
                    producto.Stock += ingreso.Cantidad;
                    producto.Precio = ingreso.Precio;
                    producto.Categoria = ingreso.Categoria;
                    producto.Activo = true;
                    if (ingreso.StockMinimo.HasValue)
                        producto.StockMinimo = ingreso.StockMinimo.Value;
                }
                else
                {
                    producto = new Producto
                    {
                        // Código provisorio único: se reemplaza apenas MySQL asigna el Id
                        Codigo = "TMP-" + Guid.NewGuid().ToString("N"),
                        Nombre = ingreso.Nombre,
                        Marca = ingreso.Marca,
                        Categoria = ingreso.Categoria,
                        Precio = ingreso.Precio,
                        Stock = ingreso.Cantidad,
                        StockMinimo = ingreso.StockMinimo ?? Producto.StockMinimoPorDefecto,
                        Activo = true
                    };
                    db.Productos.Add(producto);
                    nuevos.Add(producto);
                }
                if (!guardados.Contains(producto))
                    guardados.Add(producto);
            }

            db.SaveChanges();

            foreach (var producto in nuevos)
                producto.Codigo = GenerarCodigo(producto.Id);

            db.SaveChanges();
            transaccion.Commit();

            return guardados;
        }

        public static bool TieneVentas(AppDbContext db, int productoId) =>
            db.DetallesPedido.Any(d => d.ProductoId == productoId);

        // Borra el producto (y con él su código) de la base de datos.
        // Solo se permite si nunca se vendió: la base borra en cascada las líneas de los pedidos
        // que lo usan, y eso rompería el historial de pedidos.
        public static void Eliminar(AppDbContext db, int productoId)
        {
            var producto = db.Productos.Find(productoId)
                ?? throw new InvalidOperationException("El producto ya no existe.");

            if (TieneVentas(db, productoId))
                throw new InvalidOperationException(
                    "El producto figura en pedidos registrados y no se puede eliminar. Podés darlo de baja.");

            db.Productos.Remove(producto);
            db.SaveChanges();
        }

        // Oculta el producto de las listas (stock, pedidos) sin borrarlo, para no perder el historial
        public static void DarDeBaja(AppDbContext db, int productoId)
        {
            var producto = db.Productos.Find(productoId)
                ?? throw new InvalidOperationException("El producto ya no existe.");

            producto.Activo = false;
            db.SaveChanges();
        }

        // Cambia a partir de cuántas unidades se avisa que el producto se está por acabar (se edita desde Stock)
        public static void CambiarStockMinimo(AppDbContext db, int productoId, int minimo)
        {
            if (minimo < 0)
                throw new InvalidOperationException("El stock mínimo no puede ser negativo.");

            var producto = db.Productos.Find(productoId)
                ?? throw new InvalidOperationException("El producto ya no existe.");

            producto.StockMinimo = minimo;
            db.SaveChanges();
        }

        // Vuelve a mostrar un producto dado de baja en el stock y al registrar pedidos
        public static void Reactivar(AppDbContext db, int productoId)
        {
            var producto = db.Productos.Find(productoId)
                ?? throw new InvalidOperationException("El producto ya no existe.");

            producto.Activo = true;
            db.SaveChanges();
        }

        // Opciones para los ComboBox de la pantalla, a partir de lo ya registrado.
        // Solo se sugieren productos activos: los dados de baja no aparecen
        // (si igual se escribe uno, se detecta y se reactiva en lugar de duplicarlo).
        public static List<string> NombresRegistrados(AppDbContext db) =>
            db.Productos.Where(p => p.Activo).Select(p => p.Nombre).Distinct().OrderBy(n => n).ToList();

        public static List<string> MarcasRegistradas(AppDbContext db) =>
            db.Productos.Where(p => p.Activo).Select(p => p.Marca).Distinct().OrderBy(m => m).ToList();

        public static List<string> Categorias(AppDbContext db) =>
            CategoriasBase
                .Concat(db.Productos.Where(p => p.Activo).Select(p => p.Categoria).Distinct().ToList())
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(c => c == "Otro" ? 1 : 0)
                .ThenBy(c => c)
                .ToList();
    }

    // Línea del ingreso mientras se está armando (todavía no guardada en la base)
    public class IngresoProductoTemp
    {
        public string Nombre { get; set; }
        public string Marca { get; set; }
        public string Categoria { get; set; }
        public decimal Precio { get; set; }
        public int Cantidad { get; set; }

        // null = no se cambia (o el valor por defecto si el producto es nuevo)
        public int? StockMinimo { get; set; }

        // Datos del producto existente, si es una reposición
        public string CodigoExistente { get; set; }
        public int? StockActual { get; set; }

        public string Codigo => CodigoExistente ?? "Nuevo";
        public string Tipo => CodigoExistente != null ? $"Reposición (stock {StockActual} → {StockActual + Cantidad})" : "Producto nuevo";
    }
}
