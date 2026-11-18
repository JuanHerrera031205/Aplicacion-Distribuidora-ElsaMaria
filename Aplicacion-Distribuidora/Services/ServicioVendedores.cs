using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Aplicacion_Distribuidora.Data;
using Aplicacion_Distribuidora.Models;

namespace Aplicacion_Distribuidora.Services
{
    // Datos de una cuenta tal como se cargan en el formulario de Usuarios
    public class DatosVendedor
    {
        public string Nombre { get; set; } = "";
        public string Apellido { get; set; } = "";
        public string DNI { get; set; } = "";
        public string Usuario { get; set; } = "";
        // Al modificar una cuenta, vacía = no se cambia la contraseña
        public string Contrasena { get; set; } = "";
        public string ContrasenaRepetida { get; set; } = "";
    }

    // Cuentas del programa: inicio de sesión, alta, modificación y bajas. Todas las cuentas ven todo
    // (el negocio es familiar). Nadie puede darse de baja a sí mismo, y la cuenta principal (la primera
    // del sistema, el "admin" que crea la instalación) no se puede dar de baja: siempre queda una activa.
    public static class ServicioVendedores
    {

        // Letras sin tildes, números, punto, guion y guion bajo: "juan.perez", "admin"
        private static readonly Regex FormatoUsuario = new Regex(@"^[A-Za-z0-9._\-]{3,50}$");

        // Devuelve la cuenta si el usuario y la contraseña son correctos; null si no.
        // Una cuenta dada de baja no puede entrar. Si la contraseña estaba guardada sin cifrar
        // (cuentas creadas antes del cifrado), se cifra en ese momento.
        public static Vendedor Autenticar(AppDbContext db, string usuario, string contrasena)
        {
            usuario = (usuario ?? "").Trim();
            var vendedor = db.Vendedores.FirstOrDefault(v => v.Usuario == usuario);
            if (vendedor == null || !ServicioContrasenas.Verificar(contrasena, vendedor.Contrasena))
                return null;

            if (!vendedor.Activo)
                throw new InvalidOperationException("Esta cuenta está dada de baja. Pedile a otra persona de la familia que la reactive desde Usuarios.");

            if (!ServicioContrasenas.EstaCifrada(vendedor.Contrasena))
            {
                vendedor.Contrasena = ServicioContrasenas.Cifrar(contrasena);
                db.SaveChanges();
            }
            return vendedor;
        }

        // Errores por campo (vacío si está todo bien). vendedorId: la cuenta que se modifica, o null si es nueva.
        // Claves: Nombre, Apellido, DNI, Usuario, Contrasena
        public static Dictionary<string, string> Validar(AppDbContext db, DatosVendedor d, int? vendedorId = null)
        {
            var errores = new Dictionary<string, string>();
            void Agregar(string campo, string error) { if (error != null) errores[campo] = error; }

            Agregar("Nombre", ValidacionCliente.ErrorNombre(d.Nombre, "El nombre"));
            Agregar("Apellido", ValidacionCliente.ErrorNombre(d.Apellido, "El apellido"));
            Agregar("DNI", ValidacionCliente.ErrorDni(d.DNI));

            Agregar("Usuario", ErrorUsuario(db, d.Usuario, vendedorId));

            // Al modificar, la contraseña es opcional: solo se cambia si se escribe una nueva
            bool cambiaContrasena = vendedorId == null || !string.IsNullOrEmpty(d.Contrasena);
            if (cambiaContrasena)
                Agregar("Contrasena", ServicioContrasenas.ValidarNueva(d.Contrasena, d.ContrasenaRepetida));

            return errores;
        }

        // null si el nombre de usuario sirve. vendedorId: la cuenta que lo va a usar (null si es nueva).
        public static string ErrorUsuario(AppDbContext db, string usuario, int? vendedorId)
        {
            usuario = (usuario ?? "").Trim();
            if (usuario == "")
                return "Ingresá el nombre de usuario.";
            if (!FormatoUsuario.IsMatch(usuario))
                return "El usuario lleva de 3 a 50 letras (sin tildes), números, puntos o guiones, sin espacios.";
            if (db.Vendedores.Any(v => v.Usuario == usuario && v.Id != vendedorId))
                return "Ya hay una cuenta con ese usuario.";
            return null;
        }

        // La cuenta principal es la primera que se creó (el Id más chico): sigue siéndolo aunque le cambien el usuario
        public static int? IdPrincipal(AppDbContext db) =>
            db.Vendedores.OrderBy(v => v.Id).Select(v => (int?)v.Id).FirstOrDefault();

        // Todas las cuentas para la pantalla Usuarios (activas primero), con la principal marcada
        public static List<Vendedor> Cuentas(AppDbContext db)
        {
            int? principal = IdPrincipal(db);
            var cuentas = db.Vendedores.OrderByDescending(v => v.Activo).ThenBy(v => v.Usuario).ToList();
            foreach (var cuenta in cuentas)
                cuenta.EsPrincipal = cuenta.Id == principal;
            return cuentas;
        }

        private static void ControlarDatos(AppDbContext db, DatosVendedor datos, int? vendedorId)
        {
            var errores = Validar(db, datos, vendedorId);
            if (errores.Count > 0)
                throw new DatosVendedorInvalidos(errores);
        }

        private static void CopiarDatos(DatosVendedor datos, Vendedor vendedor)
        {
            vendedor.Nombre = ValidacionCliente.Capitalizar(datos.Nombre);
            vendedor.Apellido = ValidacionCliente.Capitalizar(datos.Apellido);
            vendedor.DNI = datos.DNI.Trim();
            vendedor.Usuario = datos.Usuario.Trim();
            vendedor.Rol = Roles.Administrador;
            if (!string.IsNullOrEmpty(datos.Contrasena))
                vendedor.Contrasena = ServicioContrasenas.Cifrar(datos.Contrasena);
        }

        public static Vendedor Registrar(AppDbContext db, DatosVendedor datos)
        {
            ControlarDatos(db, datos, null);

            var vendedor = new Vendedor { Activo = true };
            CopiarDatos(datos, vendedor);
            db.Vendedores.Add(vendedor);
            db.SaveChanges();
            return vendedor;
        }

        public static void Modificar(AppDbContext db, int vendedorId, DatosVendedor datos)
        {
            var vendedor = db.Vendedores.Find(vendedorId)
                ?? throw new InvalidOperationException("La cuenta ya no existe.");

            ControlarDatos(db, datos, vendedorId);

            CopiarDatos(datos, vendedor);
            db.SaveChanges();
        }

        // No se borra (sus pedidos lo necesitan): deja de poder iniciar sesión.
        // usuarioActualId: quien está usando el programa, que no puede darse de baja a sí mismo.
        public static void DarDeBaja(AppDbContext db, int vendedorId, int usuarioActualId)
        {
            var vendedor = db.Vendedores.Find(vendedorId)
                ?? throw new InvalidOperationException("La cuenta ya no existe.");

            if (vendedorId == IdPrincipal(db))
                throw new InvalidOperationException(
                    $"La cuenta \"{vendedor.Usuario}\" es la cuenta principal del sistema: no se puede dar de baja.");

            if (vendedorId == usuarioActualId)
                throw new InvalidOperationException("No podés dar de baja tu propia cuenta.");

            vendedor.Activo = false;
            db.SaveChanges();
        }

        public static void Reactivar(AppDbContext db, int vendedorId)
        {
            var vendedor = db.Vendedores.Find(vendedorId)
                ?? throw new InvalidOperationException("La cuenta ya no existe.");

            vendedor.Activo = true;
            db.SaveChanges();
        }

        // Cada uno puede cambiar su propio nombre de usuario, confirmando con su contraseña.
        // Devuelve el usuario nuevo (sin espacios de más).
        public static string CambiarUsuario(AppDbContext db, int vendedorId, string nuevoUsuario, string contrasena)
        {
            var vendedor = db.Vendedores.Find(vendedorId)
                ?? throw new InvalidOperationException("La cuenta ya no existe.");

            string usuario = (nuevoUsuario ?? "").Trim();
            if (usuario == vendedor.Usuario)
                throw new InvalidOperationException($"Tu usuario ya es \"{usuario}\".");

            string error = ErrorUsuario(db, usuario, vendedorId);
            if (error != null)
                throw new InvalidOperationException(error);

            if (!ServicioContrasenas.Verificar(contrasena, vendedor.Contrasena))
                throw new InvalidOperationException("La contraseña no es correcta.");

            vendedor.Usuario = usuario;
            db.SaveChanges();
            return usuario;
        }

        // Cada uno puede cambiar su propia contraseña, sabiendo la actual
        public static void CambiarContrasena(AppDbContext db, int vendedorId, string actual, string nueva, string repetida)
        {
            var vendedor = db.Vendedores.Find(vendedorId)
                ?? throw new InvalidOperationException("La cuenta ya no existe.");

            if (!ServicioContrasenas.Verificar(actual, vendedor.Contrasena))
                throw new InvalidOperationException("La contraseña actual no es correcta.");

            string error = ServicioContrasenas.ValidarNueva(nueva, repetida);
            if (error != null)
                throw new InvalidOperationException(error);

            vendedor.Contrasena = ServicioContrasenas.Cifrar(nueva);
            db.SaveChanges();
        }

    }

    // Los datos del formulario de Usuarios tienen errores. Errores: mensaje por campo
    public class DatosVendedorInvalidos : InvalidOperationException
    {
        public Dictionary<string, string> Errores { get; }

        public DatosVendedorInvalidos(Dictionary<string, string> errores)
            : base(string.Join("\n", errores.Values))
        {
            Errores = errores;
        }
    }
}
