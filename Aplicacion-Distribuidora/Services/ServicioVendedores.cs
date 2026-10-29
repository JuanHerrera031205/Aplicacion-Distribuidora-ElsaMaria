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
        public string Rol { get; set; } = "";
        // Al modificar una cuenta, vacía = no se cambia la contraseña
        public string Contrasena { get; set; } = "";
        public string ContrasenaRepetida { get; set; } = "";
    }

    // Cuentas del programa (vendedores y administradores): inicio de sesión, alta, modificación y bajas.
    // Siempre tiene que quedar al menos un administrador activo, si no nadie podría administrar las cuentas.
    public static class ServicioVendedores
    {
        public static readonly string[] RolesPosibles = { Roles.Vendedor, Roles.Administrador };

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
                throw new InvalidOperationException("Esta cuenta está dada de baja. Pedile a un administrador que la reactive.");

            if (!ServicioContrasenas.EstaCifrada(vendedor.Contrasena))
            {
                vendedor.Contrasena = ServicioContrasenas.Cifrar(contrasena);
                db.SaveChanges();
            }
            return vendedor;
        }

        // Errores por campo (vacío si está todo bien). vendedorId: la cuenta que se modifica, o null si es nueva.
        // Claves: Nombre, Apellido, DNI, Usuario, Rol, Contrasena
        public static Dictionary<string, string> Validar(AppDbContext db, DatosVendedor d, int? vendedorId = null)
        {
            var errores = new Dictionary<string, string>();
            void Agregar(string campo, string error) { if (error != null) errores[campo] = error; }

            Agregar("Nombre", ValidacionCliente.ErrorNombre(d.Nombre, "El nombre"));
            Agregar("Apellido", ValidacionCliente.ErrorNombre(d.Apellido, "El apellido"));
            Agregar("DNI", ValidacionCliente.ErrorDni(d.DNI));

            string usuario = (d.Usuario ?? "").Trim();
            if (usuario == "")
                errores["Usuario"] = "Ingresá el nombre de usuario.";
            else if (!FormatoUsuario.IsMatch(usuario))
                errores["Usuario"] = "El usuario lleva de 3 a 50 letras (sin tildes), números, puntos o guiones, sin espacios.";
            else if (db.Vendedores.Any(v => v.Usuario == usuario && v.Id != vendedorId))
                errores["Usuario"] = "Ya hay una cuenta con ese usuario.";

            if (!RolesPosibles.Contains(d.Rol))
                errores["Rol"] = "Elegí el rol.";

            // Al modificar, la contraseña es opcional: solo se cambia si se escribe una nueva
            bool cambiaContrasena = vendedorId == null || !string.IsNullOrEmpty(d.Contrasena);
            if (cambiaContrasena)
                Agregar("Contrasena", ServicioContrasenas.ValidarNueva(d.Contrasena, d.ContrasenaRepetida));

            return errores;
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
            vendedor.Rol = datos.Rol;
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

            if (EsAdministrador(vendedor) && datos.Rol != Roles.Administrador)
                ControlarQueQuedeOtroAdministrador(db, vendedorId, "pasarlo a vendedor");

            CopiarDatos(datos, vendedor);
            db.SaveChanges();
        }

        // No se borra (sus pedidos lo necesitan): deja de poder iniciar sesión.
        // usuarioActualId: quien está usando el programa, que no puede darse de baja a sí mismo.
        public static void DarDeBaja(AppDbContext db, int vendedorId, int usuarioActualId)
        {
            var vendedor = db.Vendedores.Find(vendedorId)
                ?? throw new InvalidOperationException("La cuenta ya no existe.");

            if (vendedorId == usuarioActualId)
                throw new InvalidOperationException("No podés dar de baja tu propia cuenta.");

            if (EsAdministrador(vendedor))
                ControlarQueQuedeOtroAdministrador(db, vendedorId, "darlo de baja");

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

        private static bool EsAdministrador(Vendedor vendedor) =>
            vendedor.Activo && vendedor.Rol == Roles.Administrador;

        private static void ControlarQueQuedeOtroAdministrador(AppDbContext db, int vendedorId, string accion)
        {
            bool hayOtro = db.Vendedores.Any(v => v.Id != vendedorId && v.Activo && v.Rol == Roles.Administrador);
            if (!hayOtro)
                throw new InvalidOperationException(
                    $"Es el único administrador activo: no se puede {accion}, porque nadie podría administrar las cuentas. " +
                    "Primero dale el rol de administrador a otra cuenta.");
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
