using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aplicacion_Distribuidora.Models
{
    // Roles de una cuenta, tal como se guardan en la base. El negocio es familiar: todas las cuentas son
    // administradoras y ven todo el programa (el rol "Vendedor" ya no se usa; queda por las bases viejas).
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

        // La cuenta principal (la primera del sistema, el "admin" de la instalación): no se puede dar de baja.
        // No se guarda: la completa ServicioVendedores al listar las cuentas.
        [NotMapped]
        public bool EsPrincipal { get; set; }

        public ICollection<Pedido> Pedidos { get; set; }
    }
}
