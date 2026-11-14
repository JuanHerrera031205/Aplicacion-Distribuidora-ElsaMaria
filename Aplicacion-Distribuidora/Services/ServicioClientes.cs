using System;
using System.Collections.Generic;
using System.Linq;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;

namespace Aplicacion_Distribuidora.Services
{
    public static class ServicioClientes
    {
        // Busca clientes por nombre, apellido o DNI.
        // El texto se separa en palabras y cada palabra tiene que aparecer en el nombre, el apellido o el DNI,
        // así "Juan Mercado", "mercado juan" o "Juan Cruz Mercado Vicentin" encuentran al mismo cliente.
        // No distingue mayúsculas ni tildes (lo resuelve la intercalación de MySQL, utf8mb4_0900_ai_ci).
        public static List<Cliente> Buscar(AppDbContext db, string texto, int maximo = 10)
        {
            var palabras = (texto ?? "")
                .ToLower()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (palabras.Length == 0)
                return new List<Cliente>();

            // Los dados de baja no se ofrecen para registrar pedidos, ni los anónimos (cada venta anónima tiene el suyo)
            var query = db.Clientes.Where(c => c.Activo && !c.Anonimo);
            foreach (var palabra in palabras)
            {
                query = query.Where(c =>
                    c.Nombre.ToLower().Contains(palabra) ||
                    c.Apellido.ToLower().Contains(palabra) ||
                    c.DNI.Contains(palabra));
            }

            return query
                .OrderBy(c => c.Nombre)
                .ThenBy(c => c.Apellido)
                .Take(maximo)
                .ToList();
        }

        // Errores de los datos del formulario, por campo (ver ValidacionCliente.Validar),
        // más el control de que el DNI no sea de otro cliente. clienteId: el que se modifica, o null si es nuevo.
        // Al registrar uno nuevo, el DNI de un cliente dado de baja sí se acepta: ese cliente se vuelve a activar.
        public static Dictionary<string, string> Validar(AppDbContext db, DatosCliente datos, int? clienteId = null)
        {
            var errores = ValidacionCliente.Validar(datos);

            string dni = (datos.DNI ?? "").Trim();
            if (!errores.ContainsKey("DNI"))
            {
                var otro = db.Clientes.FirstOrDefault(c => c.DNI == dni && c.Id != clienteId);
                if (otro != null && (otro.Activo || clienteId != null))
                    errores["DNI"] = otro.Activo
                        ? $"Ya hay un cliente con ese DNI: {otro.NombreCompleto}."
                        : $"Ese DNI es de un cliente dado de baja: {otro.NombreCompleto}.";
            }

            return errores;
        }

        public static Cliente BuscarDadoDeBaja(AppDbContext db, string dni)
        {
            dni = (dni ?? "").Trim();
            return db.Clientes.FirstOrDefault(c => c.DNI == dni && !c.Activo);
        }

        // Se valida una sola vez, al guardar. Si hay errores, la pantalla los recibe por campo
        // (DatosClienteInvalidos.Errores) para marcar cada uno en rojo.
        private static void ControlarDatos(AppDbContext db, DatosCliente datos, int? clienteId)
        {
            var errores = Validar(db, datos, clienteId);
            if (errores.Count > 0)
                throw new DatosClienteInvalidos(errores);

            ValidacionCliente.Normalizar(datos);
        }

        private static void CopiarDatos(DatosCliente datos, Cliente cliente)
        {
            cliente.Nombre = datos.Nombre;
            cliente.Apellido = datos.Apellido;
            cliente.DNI = datos.DNI;
            cliente.Telefono = datos.Telefono.ToString();
            cliente.Direccion = datos.Direccion.ToString();
            cliente.FormaDePago = datos.TipoDeCliente;
            cliente.ListaPrecios = datos.ListaPrecios;
        }

        // Si el DNI es de un cliente dado de baja, no se crea otro: se lo reactiva con los datos nuevos
        // (conserva su historial de pedidos). Igual que al volver a ingresar un producto dado de baja.
        public static Cliente Registrar(AppDbContext db, DatosCliente datos)
        {
            ControlarDatos(db, datos, null);

            var cliente = BuscarDadoDeBaja(db, datos.DNI);
            if (cliente == null)
            {
                cliente = new Cliente { Saldo = 0 };
                db.Clientes.Add(cliente);
            }

            CopiarDatos(datos, cliente);
            cliente.Activo = true;
            db.SaveChanges();
            return cliente;
        }

        // Guarda los cambios de un cliente ya registrado (el saldo no se toca)
        public static void Modificar(AppDbContext db, int clienteId, DatosCliente datos)
        {
            var cliente = db.Clientes.Find(clienteId)
                ?? throw new InvalidOperationException("El cliente ya no existe.");

            ControlarDatos(db, datos, clienteId);

            // Si pasa a contado con deuda, esa deuda dejaría de verse como cuenta corriente
            if (cliente.FormaDePago == "CuentaCorriente" && datos.TipoDeCliente != "CuentaCorriente" && cliente.Saldo != 0)
                throw new InvalidOperationException(
                    $"El cliente tiene un saldo pendiente de {cliente.Saldo:C} en su cuenta corriente. " +
                    "No puede pasar a contado hasta que lo salde.");

            CopiarDatos(datos, cliente);
            db.SaveChanges();
        }

        // Lo que los clientes deben: solo cuentan los saldos positivos (un saldo a favor no resta deuda de otro).
        // La usan Reportes y Clientes, así el total es el mismo en las dos pantallas.
        public static decimal DeudaTotal(IEnumerable<Cliente> clientes) =>
            clientes.Where(c => c.FormaDePago == "CuentaCorriente" && c.Saldo > 0).Sum(c => c.Saldo);

        public const string NombreAnonimo = "Cliente anónimo";
        public const string PrefijoAnonimo = "ANON-";

        // Crea un comprador no registrado con el código que sigue (ANON-000001, ANON-000002...).
        // De contado y minorista: paga en el momento. El código no se repite (la base lo asegura: va en DNI).
        public static Cliente CrearAnonimo(AppDbContext db)
        {
            int ultimo = db.Clientes
                .Where(c => c.Anonimo)
                .Select(c => c.DNI)
                .ToList()
                .Select(dni => int.TryParse(dni.Replace(PrefijoAnonimo, ""), out int n) ? n : 0)
                .DefaultIfEmpty(0)
                .Max();

            string codigo = $"{PrefijoAnonimo}{ultimo + 1:000000}";
            var cliente = new Cliente
            {
                Anonimo = true,
                Nombre = NombreAnonimo,
                Apellido = codigo,
                DNI = codigo,
                Direccion = "",
                Telefono = "",
                FormaDePago = "Contado",
                ListaPrecios = ListasPrecios.Minorista,
                Saldo = 0,
                Activo = true
            };
            db.Clientes.Add(cliente);
            db.SaveChanges();
            return cliente;
        }

        public static int CantidadDePedidos(AppDbContext db, int clienteId) =>
            db.Pedidos.Count(p => p.ClienteId == clienteId);

        // Borra al cliente. Solo se permite si no tiene pedidos, para no perder el historial de ventas
        // (la base tampoco lo permite). Un cliente con pedidos se puede dar de baja.
        public static void Eliminar(AppDbContext db, int clienteId)
        {
            var cliente = db.Clientes.Find(clienteId)
                ?? throw new InvalidOperationException("El cliente ya no existe.");

            int pedidos = CantidadDePedidos(db, clienteId);
            if (pedidos > 0)
                throw new InvalidOperationException(
                    $"{cliente.NombreCompleto} tiene {pedidos} pedido(s) registrado(s). " +
                    "No se puede eliminar sin borrar también su historial de pedidos y pagos. Podés darlo de baja.");

            ControlarSinPendientes(db, cliente);

            db.Clientes.Remove(cliente);
            db.SaveChanges();
        }

        // Oculta al cliente de las listas y no permite registrarle pedidos, sin borrar su historial
        public static void DarDeBaja(AppDbContext db, int clienteId)
        {
            var cliente = db.Clientes.Find(clienteId)
                ?? throw new InvalidOperationException("El cliente ya no existe.");

            ControlarSinPendientes(db, cliente);

            cliente.Activo = false;
            db.SaveChanges();
        }

        // Vuelve a activar un cliente dado de baja: aparece otra vez en las listas y se le pueden registrar pedidos
        public static void Reactivar(AppDbContext db, int clienteId)
        {
            var cliente = db.Clientes.Find(clienteId)
                ?? throw new InvalidOperationException("El cliente ya no existe.");

            cliente.Activo = true;
            db.SaveChanges();
        }

        // Un cliente que debe algo o espera un pedido no se puede borrar ni dar de baja: dejaría de verse
        // en las listas. Vale para contado (pedidos sin pagar) y para cuenta corriente (saldo).
        private static void ControlarSinPendientes(AppDbContext db, Cliente cliente)
        {
            decimal deuda = ServicioPagos.DeudaDe(db, cliente.Id).Importe;
            if (cliente.Saldo != 0 || deuda != 0)
                throw new InvalidOperationException(
                    $"{cliente.NombreCompleto} tiene {Math.Max(cliente.Saldo, deuda):C} sin pagar. " +
                    "Primero hay que registrar el pago de sus pedidos.");

            // Como lista: Entity Framework no sabe traducir el Contains de un arreglo en .NET 10
            var estadosSinEntregar = ServicioPedidos.EstadosSinEntregar.ToList();
            int sinEntregar = db.Pedidos.Count(p => p.ClienteId == cliente.Id && estadosSinEntregar.Contains(p.Estado));
            if (sinEntregar > 0)
                throw new InvalidOperationException(
                    $"{cliente.NombreCompleto} tiene {sinEntregar} pedido(s) sin entregar. " +
                    "Primero hay que entregarlos o cancelarlos.");
        }
    }

    // Estado de cuenta de un cliente: sus datos, sus pedidos con lo que falta de cada uno, y todos sus pagos
    public class FichaCliente
    {
        public Cliente Cliente { get; set; }
        public List<PedidoDeLaFicha> Pedidos { get; set; }
        public List<Pago> Pagos { get; set; }

        // Totales (los pedidos cancelados no cuentan: sus pagos quedaron anulados)
        public decimal Comprado => Pedidos.Where(p => p.Estado != "Cancelado").Sum(p => p.Total);
        public decimal Pagado => Pedidos.Where(p => p.Estado != "Cancelado").Sum(p => p.Cobrado);
        public decimal Debe => Pedidos.Sum(p => p.Falta);

        // Arma la ficha leyendo la base. Usa las mismas reglas que el resto del programa (ServicioPagos).
        public static FichaCliente Armar(AppDbContext db, int clienteId)
        {
            var cliente = db.Clientes.Find(clienteId)
                ?? throw new InvalidOperationException("El cliente ya no existe.");

            var pedidos = db.Pedidos
                .Where(p => p.ClienteId == clienteId)
                .OrderByDescending(p => p.Fecha)
                .Select(p => new PedidoDeLaFicha { Id = p.Id, Fecha = p.Fecha, Estado = p.Estado, TipoEntrega = p.TipoEntrega, Total = p.Total })
                .ToList();

            var cobrado = ServicioPagos.CobradoPorPedido(db, pedidos.Select(p => p.Id));
            foreach (var pedido in pedidos)
                pedido.Cobrado = cobrado.GetValueOrDefault(pedido.Id);

            var pagos = db.Pagos
                .Where(pg => pg.Pedido.ClienteId == clienteId)
                .OrderByDescending(pg => pg.Fecha)
                .ToList();

            return new FichaCliente { Cliente = cliente, Pedidos = pedidos, Pagos = pagos };
        }
    }

    public class PedidoDeLaFicha
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public string Estado { get; set; }
        public string TipoEntrega { get; set; }
        public decimal Total { get; set; }
        public decimal Cobrado { get; set; }

        // Lo que falta pagar (un pedido cancelado no se debe)
        public decimal Falta => Estado == "Cancelado" ? 0 : Math.Max(0, Total - Cobrado);
        public string PagoTexto => Estado == "Cancelado" ? "-" : ServicioPagos.TextoPagoCorto(Cobrado, Total);
        public int OrdenEstado => ServicioPedidos.OrdenEstado(Estado);
    }

    // Los datos del formulario tienen errores. Errores: mensaje por campo (claves de ValidacionCliente.Validar)
    public class DatosClienteInvalidos : InvalidOperationException
    {
        public Dictionary<string, string> Errores { get; }

        public DatosClienteInvalidos(Dictionary<string, string> errores)
            : base(string.Join("\n", errores.Values))
        {
            Errores = errores;
        }
    }
}
