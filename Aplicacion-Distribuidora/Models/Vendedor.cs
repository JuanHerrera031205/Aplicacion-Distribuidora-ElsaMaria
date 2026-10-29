using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aplicacion_Distribuidora.Models
{
    // Roles posibles de una cuenta, tal como se guardan en la base
    public static class Roles
    {
        public const string Administrador = "Administrador";
        public const string Vendedor = "Vendedor";
    }

    public class Vendedor
    {
        public int Id { get; set; }
        public string Nombre { get; set; }
        public string Apellido { get; set; }
        public string DNI { get; set; }
        public string Usuario { get; set; }
        // Nunca la contraseña tal cual: el hash que arma ServicioContrasenas
        public string Contrasena { get; set; }
        public string Rol { get; set; }

        // false: dado de baja. No puede iniciar sesión, pero se conservan los pedidos que registró
        public bool Activo { get; set; } = true;

        [NotMapped]
        public string NombreCompleto => $"{Nombre} {Apellido}";

        // La sección Administración (Reportes y Usuarios) se muestra solo al administrador. Se permite de forma
        // explícita (no "todos menos el vendedor"): un rol desconocido o mal escrito no la ve.
        [NotMapped]
        public bool EsAdministrador =>
            string.Equals(Rol?.Trim(), Roles.Administrador, StringComparison.OrdinalIgnoreCase);

        public ICollection<Pedido> Pedidos { get; set; }
    }
}
