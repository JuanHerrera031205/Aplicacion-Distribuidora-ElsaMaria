using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;
using Microsoft.EntityFrameworkCore;

namespace Aplicacion_Distribuidora.Services
{
    // Reglas de negocio para el ingreso de productos al stock.
    // Los errores de validación se informan con InvalidOperationException, cuyo mensaje se muestra tal cual al usuario.
    public static class ServicioProductos
    {
        public static readonly string[] CategoriasBase = { "Gaseosa", "Agua", "Bebidas alcohólicas", "Jugo", "Energizante", "Otro" };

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
            if (ingreso.Costo < 0)
                throw new InvalidOperationException("El costo ingresado no es válido.");
            Importes.ControlarCentavos(ingreso.Precio, "El precio");
            Importes.ControlarCentavos(ingreso.Costo, "El costo");

            // El mismo producto se suma en la misma línea solo si se compró al mismo costo. Con otro costo va en
            // otra línea (si no, todas las unidades quedarían con el último costo y el total de la compra daría mal);
            // el precio de venta, la categoría y el mínimo son del producto, así que se igualan en todas sus líneas.
            var mismas = lista.Where(i => MismoProducto(i.Nombre, i.Marca, ingreso.Nombre, ingreso.Marca)).ToList();
            foreach (var otra in mismas)
            {
                otra.Precio = ingreso.Precio;
                otra.Categoria = ingreso.Categoria;
                otra.StockMinimo = ingreso.StockMinimo ?? otra.StockMinimo;
            }
            var igual = mismas.FirstOrDefault(i => i.Costo == ingreso.Costo);

            if (ingreso.StockMinimo < 0)
                throw new InvalidOperationException("El stock mínimo no puede ser negativo.");

            if (igual != null)
            {
                igual.Cantidad += ingreso.Cantidad;
                return;
            }

            lista.Add(ingreso);
        }

        // Guarda la compra: los productos que ya existen suman stock (y actualizan precio, costo y categoría),
        // los nuevos se crean con un código automático. Queda registrada la compra (comprobante y costo de cada
        // línea) y cada línea en el historial de stock. Si algo falla no se guarda nada.
        // vendedorId: cuenta que la registra. comprobante: N° de factura o remito.
        // Un costo en 0 significa "no se cargó": no cambia el costo que tenía el producto.
        public static List<Producto> RegistrarIngreso(AppDbContext db, List<IngresoProductoTemp> lista, int? vendedorId = null,
            string comprobante = null)
        {
            if (lista == null || lista.Count == 0)
                throw new InvalidOperationException("Agregá al menos un producto a la lista.");

            comprobante = TextoPantalla.Normalizar(comprobante);
            if (comprobante.Length > 50)
                throw new InvalidOperationException("El N° de comprobante puede tener hasta 50 caracteres.");

            decimal total = lista.Sum(i => i.Cantidad * i.Costo);

            using var transaccion = db.Database.BeginTransaction();

            var compra = new Compra
            {
                Fecha = DateTime.Now,
                Comprobante = comprobante == "" ? null : comprobante,
                VendedorId = vendedorId,
                Total = total,
                Detalles = new List<DetalleCompra>()
            };
            db.Compras.Add(compra);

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
                    ServicioStock.Mover(db, producto, ingreso.Cantidad, TiposMovimiento.Ingreso, vendedorId).Compra = compra;
                    producto.Precio = ingreso.Precio;
                    if (ingreso.Costo > 0)
                    {
                        producto.Costo = ingreso.Costo;
                        CompletarCostoDeVentas(db, producto);
                    }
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
                        Costo = ingreso.Costo,
                        Stock = 0,      // lo suma el movimiento de ingreso, así queda en el historial
                        StockMinimo = ingreso.StockMinimo ?? Producto.StockMinimoPorDefecto,
                        Activo = true
                    };
                    db.Productos.Add(producto);
                    nuevos.Add(producto);
                    ServicioStock.Mover(db, producto, ingreso.Cantidad, TiposMovimiento.Ingreso, vendedorId).Compra = compra;
                }

                compra.Detalles.Add(new DetalleCompra
                {
                    Producto = producto,
                    Cantidad = ingreso.Cantidad,
                    CostoUnitario = ingreso.Costo
                });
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

            using var transaccion = db.Database.BeginTransaction();

            // Se quita de las compras en que entró (y la compra baja su total); una compra que se queda
            // sin productos se borra. Su historial de stock se borra con el producto.
            var lineas = db.DetallesCompra.Include(d => d.Compra).Where(d => d.ProductoId == productoId).ToList();
            foreach (var linea in lineas)
            {
                linea.Compra.Total -= linea.Subtotal;
                db.DetallesCompra.Remove(linea);
            }
            db.Productos.Remove(producto);
            db.SaveChanges();

            var compras = lineas.Select(l => l.CompraId).Distinct().ToList();
            var vacias = db.Compras.Where(c => compras.Contains(c.Id) && !c.Detalles.Any()).ToList();
            db.Compras.RemoveRange(vacias);
            db.SaveChanges();
            transaccion.Commit();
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

        // Corrige los datos del producto (desde Stock → "Editar"). El código no cambia nunca, y el stock
        // tampoco se toca acá: se cambia con un ajuste, para que quede en el historial.
        // El precio nuevo vale para los pedidos que se registren desde ahora: los ya registrados conservan el suyo.
        public static Producto Editar(AppDbContext db, int productoId, DatosProducto datos)
        {
            var producto = db.Productos.Find(productoId)
                ?? throw new InvalidOperationException("El producto ya no existe.");

            string nombre = TextoPantalla.Normalizar(datos.Nombre);
            string marca = TextoPantalla.Normalizar(datos.Marca);
            string categoria = TextoPantalla.Normalizar(datos.Categoria);

            if (nombre == "" || marca == "" || categoria == "")
                throw new InvalidOperationException("Completá nombre, marca y categoría.");
            if (datos.Precio <= 0)
                throw new InvalidOperationException("El precio tiene que ser mayor a cero.");
            if (datos.StockMinimo < 0)
                throw new InvalidOperationException("El stock mínimo no puede ser negativo.");
            if (datos.Costo < 0)
                throw new InvalidOperationException("El costo no puede ser negativo.");
            Importes.ControlarCentavos(datos.Precio, "El precio");
            Importes.ControlarCentavos(datos.Costo, "El costo");
            if (datos.PrecioMayorista is decimal precioMayorista)
                Importes.ControlarCentavos(precioMayorista, "El precio mayorista");
            if (datos.PrecioMayorista.HasValue && datos.PrecioMayorista <= 0)
                throw new InvalidOperationException("El precio mayorista tiene que ser mayor a cero (o dejalo vacío).");
            if (datos.PrecioMayorista > datos.Precio)
                throw new InvalidOperationException("El precio mayorista no puede ser mayor que el precio de lista.");
            if (datos.CantidadMayorista.HasValue && datos.CantidadMayorista < 2)
                throw new InvalidOperationException("La cantidad para precio mayorista tiene que ser 2 o más (o dejala vacía).");
            if (datos.CantidadMayorista.HasValue && !datos.PrecioMayorista.HasValue)
                throw new InvalidOperationException("Para cobrar precio mayorista por cantidad, cargá el precio mayorista.");

            // Nombre + marca identifican al producto: no puede quedar igual a otro (aunque esté dado de baja)
            var otro = BuscarExistente(db, nombre, marca);
            if (otro != null && otro.Id != productoId)
                throw new InvalidOperationException(
                    $"Ya existe otro producto \"{otro.NombreCompleto}\" (código {otro.Codigo})" +
                    (otro.Activo ? "." : ", dado de baja. Podés reactivarlo desde Stock con \"Mostrar dados de baja\"."));

            producto.Nombre = nombre;
            producto.Marca = marca;
            producto.Categoria = categoria;
            producto.Precio = datos.Precio;
            producto.StockMinimo = datos.StockMinimo;
            producto.Costo = datos.Costo;
            producto.PrecioMayorista = datos.PrecioMayorista;
            producto.CantidadMayorista = datos.PrecioMayorista.HasValue ? datos.CantidadMayorista : null;
            CompletarCostoDeVentas(db, producto);
            db.SaveChanges();
            return producto;
        }

        // Cada venta guarda el costo que tenía el producto en ese momento (así un aumento no cambia la ganancia
        // de lo que ya se vendió). Si se vendió sin costo cargado (costo 0), al cargarlo después se completa
        // en esas ventas, para que Ganancias deje de mostrarlas como "sin costo". Las que ya tenían costo no cambian.
        // No guarda: lo hace quien llama.
        public static void CompletarCostoDeVentas(AppDbContext db, Producto producto)
        {
            if (producto.Costo <= 0)
                return;
            foreach (var linea in db.DetallesPedido.Where(d => d.ProductoId == producto.Id && d.CostoUnitario <= 0).ToList())
                linea.CostoUnitario = producto.Costo;
        }

        // Precio con el aumento (o la rebaja, si el porcentaje es negativo) aplicado.
        // redondeo: múltiplo al que se redondea (10, 50, 100...); 0 = a centavos.
        public static decimal PrecioActualizado(decimal precio, decimal porcentaje, decimal redondeo)
        {
            decimal nuevo = precio * (1 + porcentaje / 100m);
            return redondeo > 0
                ? Math.Round(nuevo / redondeo, MidpointRounding.AwayFromZero) * redondeo
                : Math.Round(nuevo, 2, MidpointRounding.AwayFromZero);
        }

        // Aumento (o rebaja) de precios de varios productos a la vez, en porcentaje: lo más común cuando
        // llega una lista de precios nueva del proveedor. El precio mayorista (si tiene) cambia en el mismo
        // porcentaje. Todo se guarda junto. Devuelve cuántos cambiaron.
        public static int ActualizarPrecios(AppDbContext db, IEnumerable<int> productoIds, decimal porcentaje, decimal redondeo)
        {
            var ids = productoIds.Distinct().ToList();
            if (ids.Count == 0)
                throw new InvalidOperationException("No hay productos para actualizar.");
            if (porcentaje == 0)
                throw new InvalidOperationException("Ingresá el porcentaje de aumento (o negativo para bajar los precios).");
            if (porcentaje <= -100)
                throw new InvalidOperationException("El porcentaje tiene que ser mayor a -100 %.");
            if (redondeo < 0)
                throw new InvalidOperationException("El redondeo no es válido.");

            var productos = db.Productos.Where(p => ids.Contains(p.Id)).ToList();

            var sinPrecio = productos
                .Where(p => PrecioActualizado(p.Precio, porcentaje, redondeo) <= 0
                         || (p.PrecioMayorista.HasValue && PrecioActualizado(p.PrecioMayorista.Value, porcentaje, redondeo) <= 0))
                .Select(p => p.NombreCompleto)
                .ToList();
            if (sinPrecio.Count > 0)
                throw new InvalidOperationException(
                    "Con ese porcentaje y redondeo, estos productos quedarían sin precio:\n\n" + string.Join("\n", sinPrecio) +
                    "\n\nElegí un redondeo más chico.");

            int cambiados = 0;
            foreach (var producto in productos)
            {
                decimal nuevo = PrecioActualizado(producto.Precio, porcentaje, redondeo);
                decimal? mayorista = producto.PrecioMayorista.HasValue
                    ? Math.Min(PrecioActualizado(producto.PrecioMayorista.Value, porcentaje, redondeo), nuevo)
                    : null;
                if (nuevo == producto.Precio && mayorista == producto.PrecioMayorista)
                    continue;
                producto.Precio = nuevo;
                producto.PrecioMayorista = mayorista;
                cambiados++;
            }

            db.SaveChanges();
            return cambiados;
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

    // Datos que se pueden corregir de un producto (ventana Editar producto)
    public class DatosProducto
    {
        public string Nombre { get; set; } = "";
        public string Marca { get; set; } = "";
        public string Categoria { get; set; } = "";
        public decimal Precio { get; set; }
        public int StockMinimo { get; set; }
        public decimal Costo { get; set; }
        public decimal? PrecioMayorista { get; set; }
        public int? CantidadMayorista { get; set; }
    }

    // Línea del ingreso mientras se está armando (todavía no guardada en la base)
    public class IngresoProductoTemp
    {
        public string Nombre { get; set; }
        public string Marca { get; set; }
        public string Categoria { get; set; }
        public decimal Precio { get; set; }
        public int Cantidad { get; set; }

        // Lo que costó cada unidad en esta compra (0 = no se cargó)
        public decimal Costo { get; set; }
        public decimal Subtotal => Cantidad * Costo;

        // null = no se cambia (o el valor por defecto si el producto es nuevo)
        public int? StockMinimo { get; set; }

        // Datos del producto existente, si es una reposición
        public string CodigoExistente { get; set; }
        public int? StockActual { get; set; }

        public string Codigo => CodigoExistente ?? "Nuevo";
        public string Tipo => CodigoExistente != null ? $"Reposición (stock {StockActual} → {StockActual + Cantidad})" : "Producto nuevo";
    }
}
