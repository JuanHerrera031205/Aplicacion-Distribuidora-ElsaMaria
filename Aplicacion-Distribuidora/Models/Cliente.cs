using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aplicacion_Distribuidora.Models
{
    public static class ListasPrecios
    {
        public const string Minorista = "Minorista";
        public const string Mayorista = "Mayorista";
        public static readonly string[] Todas = { Minorista, Mayorista };
    }

    public class Cliente
    {
        public int Id { get; set; }
        public string Nombre { get; set; }
        public string Apellido { get; set; }
        public string Direccion { get; set; }
        public string Telefono { get; set; }
        public string DNI { get; set; }
        public string FormaDePago { get; set; }

        // "Minorista" o "Mayorista": qué precio se le cobra (ver ServicioPrecios)
        public string ListaPrecios { get; set; } = Models.ListasPrecios.Minorista;
        // Deuda en cuenta corriente. Se guarda para consultarla rápido (lista de Clientes), pero nunca
        // se suma ni se resta a mano: se recalcula desde los pedidos cada vez que cambia (ServicioPagos.RecalcularSaldo)
        public decimal Saldo { get; set; }

        // false: dado de baja. No aparece en las listas ni se le pueden registrar pedidos,
        // pero se conservan sus pedidos y pagos (igual que con los productos)
        public bool Activo { get; set; } = true;

        // true: comprador que no está registrado (venta de mostrador). Se crea solo al registrar su venta,
        // con el nombre "Cliente anónimo" y un código propio (ANON-000001...) que lo identifica en la base.
        // El código se guarda en DNI (único y obligatorio en la base) y también como apellido, así se ve
        // en todas las pantallas que muestran el nombre. No aparece en la lista de Clientes ni en el buscador.
        public bool Anonimo { get; set; }

        [NotMapped]
        public string Codigo => Anonimo ? DNI : null;

        // Para mostrar en pantalla (no se guarda en la base): distingue a dos clientes con el mismo nombre
        [NotMapped]
        public string NombreCompleto => $"{Nombre} {Apellido}";

        public ICollection<Pedido> Pedidos { get; set; }
    }
}