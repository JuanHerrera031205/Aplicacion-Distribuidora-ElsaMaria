-- =====================================================================
--  Paso 1: crear la base de datos y el usuario de MySQL del programa
--  Se ejecuta UNA vez, como root (ver LEEME.md).
--
--  Si lo ejecutás a mano (sin instalar-base.bat): ANTES cambiá
--  'Cambiar.Esta.Clave' (aparece 2 veces) por una contraseña propia.
--  Es la que después va en configuracion.json.
-- =====================================================================

-- Base de datos (si ya existe, no se toca)
CREATE DATABASE IF NOT EXISTS `DBDistribuidora`
    CHARACTER SET utf8mb4
    COLLATE utf8mb4_0900_ai_ci;

-- Usuario que usa el programa. Solo puede entrar desde esta misma PC (localhost).
-- Si otras PCs se van a conectar a esta base por la red, ver "Usar la base desde
-- otras computadoras" en LEEME.md.
CREATE USER IF NOT EXISTS 'distribuidora'@'localhost' IDENTIFIED BY 'Cambiar.Esta.Clave';
-- Si el usuario ya existía, se le pone esta contraseña
ALTER USER 'distribuidora'@'localhost' IDENTIFIED BY 'Cambiar.Esta.Clave';

-- Permisos solo sobre la base del programa (no sobre el resto del servidor)
GRANT ALL PRIVILEGES ON `DBDistribuidora`.* TO 'distribuidora'@'localhost';
FLUSH PRIVILEGES;

SELECT 'Listo: base de datos y usuario del programa creados.' AS Resultado;
