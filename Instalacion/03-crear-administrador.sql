-- =====================================================================
--  Paso 3: crear la primera cuenta del programa (administrador)
--
--  Usuario: admin
--  Contraseña temporal: Cambiar.123
--
--  La contraseña se cifra sola la primera vez que se inicia sesión.
--  Apenas entres, cambiala en Configuración > Usuarios (arriba a la derecha)
--  y completá ahí tus datos reales. La cuenta admin no se puede dar de baja.
--
--  Solo crea la cuenta si la base no tiene ninguna: si ya hay cuentas
--  (por ejemplo, porque restauraste una copia de seguridad), no hace nada.
-- =====================================================================

USE `DBDistribuidora`;

INSERT INTO `Vendedores` (`Nombre`, `Apellido`, `DNI`, `Usuario`, `Contrasena`, `Rol`, `Activo`)
SELECT 'Administrador', 'Principal', '00000000', 'admin', 'Cambiar.123', 'Administrador', 1
WHERE NOT EXISTS (SELECT 1 FROM `Vendedores`);

SELECT IF(ROW_COUNT() > 0,
          'Listo: cuenta admin creada (contraseña temporal: Cambiar.123).',
          'La base ya tenía cuentas: no se creó ninguna nueva.') AS Resultado;
