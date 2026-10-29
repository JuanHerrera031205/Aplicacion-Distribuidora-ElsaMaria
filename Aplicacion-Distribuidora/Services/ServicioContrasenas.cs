using System;
using System.Security.Cryptography;

namespace Aplicacion_Distribuidora.Services
{
    // Las contraseñas no se guardan tal cual: se guarda un "hash" (PBKDF2 con SHA-256 y una sal al azar
    // distinta para cada cuenta). Con el hash se puede comprobar una contraseña, pero no se puede recuperar.
    // Formato guardado: "PBKDF2$iteraciones$sal$hash" (sal y hash en Base64).
    public static class ServicioContrasenas
    {
        private const string Prefijo = "PBKDF2";
        private const int Iteraciones = 100_000;
        private const int LargoSal = 16;
        private const int LargoHash = 32;

        public const int LargoMinimo = 6;

        public static string Cifrar(string contrasena)
        {
            byte[] sal = RandomNumberGenerator.GetBytes(LargoSal);
            byte[] hash = Rfc2898DeriveBytes.Pbkdf2(contrasena ?? "", sal, Iteraciones, HashAlgorithmName.SHA256, LargoHash);
            return $"{Prefijo}${Iteraciones}${Convert.ToBase64String(sal)}${Convert.ToBase64String(hash)}";
        }

        // Las cuentas creadas antes del cifrado tienen la contraseña tal cual: se aceptan, y al iniciar
        // sesión se pasan al formato cifrado (ver ServicioVendedores.Autenticar)
        public static bool EstaCifrada(string guardada) =>
            guardada != null && guardada.StartsWith(Prefijo + "$", StringComparison.Ordinal);

        public static bool Verificar(string contrasena, string guardada)
        {
            if (string.IsNullOrEmpty(guardada))
                return false;

            if (!EstaCifrada(guardada))
                return CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.UTF8.GetBytes(contrasena ?? ""), System.Text.Encoding.UTF8.GetBytes(guardada));

            var partes = guardada.Split('$');
            if (partes.Length != 4 || !int.TryParse(partes[1], out int iteraciones))
                return false;

            byte[] sal = Convert.FromBase64String(partes[2]);
            byte[] esperado = Convert.FromBase64String(partes[3]);
            byte[] calculado = Rfc2898DeriveBytes.Pbkdf2(contrasena ?? "", sal, iteraciones, HashAlgorithmName.SHA256, esperado.Length);
            return CryptographicOperations.FixedTimeEquals(calculado, esperado);
        }

        // null si la contraseña nueva es válida; si no, el motivo
        public static string ValidarNueva(string nueva, string repetida)
        {
            if (string.IsNullOrEmpty(nueva))
                return "Ingresá la contraseña.";
            if (nueva.Length < LargoMinimo)
                return $"La contraseña tiene que tener al menos {LargoMinimo} caracteres.";
            if (nueva != repetida)
                return "Las dos contraseñas no coinciden.";
            return null;
        }
    }
}
