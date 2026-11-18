# Instalar la base de datos en otra computadora

Guía para dejar funcionando la base de datos del programa **Distribuidora Elsa María** en una PC nueva, con datos vacíos o con los datos de otra PC.

## Qué hay en esta carpeta

| Archivo | Para qué sirve |
|---|---|
| `instalar-base.bat` | **Instalador.** Doble clic y responder las preguntas. Hace todo lo de abajo solo. |
| `instalar-base.ps1` | El instalador en sí (lo ejecuta el `.bat`). |
| `01-crear-base-y-usuario.sql` | Crea la base `DBDistribuidora` y el usuario de MySQL `distribuidora`. |
| `02-crear-tablas.sql` | Crea las tablas, o las actualiza si la base es de una versión anterior. Se genera desde el proyecto: no editarlo a mano. |
| `03-crear-administrador.sql` | Crea la primera cuenta (`admin`) si la base no tiene ninguna. |

---

## Requisitos

- Windows 10 u 11.
- **MySQL Server 8.0** (paso 1).
- El programa compilado, en una carpeta de la PC (la que tiene `Aplicacion-Distribuidora.exe`). Si al abrirlo Windows pide el ".NET Desktop Runtime", instalar la versión que indique desde <https://dotnet.microsoft.com/download/dotnet>.

## Paso 1: instalar MySQL Server

1. Descargar el instalador desde <https://dev.mysql.com/downloads/installer/> (*MySQL Installer for Windows*, el archivo más grande). No hace falta crear una cuenta: abajo dice *"No thanks, just start my download"*.
2. Elegir el tipo de instalación **Server only** (o **Custom** y agregar también *MySQL Workbench*, útil para ver la base).
3. En la configuración:
   - **Type and Networking:** *Development Computer* o *Server Computer*, puerto **3306** (dejarlo así salvo que ya esté en uso).
   - **Authentication Method:** *Use Strong Password Encryption* (la recomendada).
   - **Accounts and Roles:** elegir la **contraseña de root** y **anotarla**: el instalador de la base la pide.
   - **Windows Service:** dejar marcado *Start the MySQL Server at System Startup* (así MySQL arranca solo al prender la PC).
4. Terminar con *Execute* → *Finish*.

## Paso 2: instalar la base del programa

1. Doble clic en **`instalar-base.bat`**.
   - Si Windows muestra *"Windows protegió su PC"*: *Más información* → *Ejecutar de todas formas*.
2. Responder las preguntas:

| Pregunta | Qué responder |
|---|---|
| Puerto de MySQL | Enter (usa 3306), o el puerto que se eligió en el paso 1. |
| Contraseña de root | La del paso 1. No se ve mientras se escribe: es normal. |
| Contraseña NUEVA para el usuario `distribuidora` | Una contraseña nueva (mínimo 8 caracteres). Es la que usa el programa para conectarse; no hace falta recordarla si el instalador crea `configuracion.json`. |
| Copia de seguridad de la otra PC | Si se quieren traer los datos de otra PC, arrastrar el archivo `.sql` a la ventana y Enter (ver [Pasar los datos desde otra PC](#pasar-los-datos-desde-otra-pc)). Si no, solo Enter. |
| Carpeta donde está el programa | Arrastrar la carpeta que tiene `Aplicacion-Distribuidora.exe` y Enter: el instalador crea ahí `configuracion.json` con todos los datos. Si se deja vacío, hay que hacer el paso 3 a mano. |

3. Al final tiene que decir **"Instalación terminada."** en verde.

> Se puede volver a ejecutar sin problema: no borra datos. Sirve también para **actualizar** la base cuando se instala una versión nueva del programa.
>
> El programa también puede actualizar la base solo: si al iniciar sesión detecta que la base es de una versión anterior, pregunta si se actualiza, hace antes una copia de seguridad y la actualiza.

## Paso 3: archivo de configuración (solo si el instalador no lo creó)

Junto a `Aplicacion-Distribuidora.exe` tiene que haber un archivo **`configuracion.json`**:

1. Copiar `configuracion.ejemplo.json` (está en esa misma carpeta) y renombrar la copia a `configuracion.json`.
2. Abrirlo con el Bloc de notas y completar:

```json
{
  "Servidor": "localhost",
  "Puerto": 3306,
  "Usuario": "distribuidora",
  "Contrasena": "la contraseña elegida en el paso 2",
  "BaseDeDatos": "DBDistribuidora",
  "CarpetaCopias": "",
  "NombreNegocio": "Distribuidora Elsa María",
  "DireccionNegocio": "",
  "TelefonoNegocio": ""
}
```

- `DireccionNegocio` y `TelefonoNegocio` aparecen arriba de los comprobantes impresos.
- `CarpetaCopias` vacía guarda las copias en `Documentos\Distribuidora Elsa María\Copias de seguridad`.
- Si la contraseña tiene `"` o `\`, escribirlos como `\"` y `\\`.

## Paso 4: primer ingreso

1. Abrir el programa e ingresar con:
   - **Usuario:** `admin`
   - **Contraseña:** `Cambiar.123`
2. Cambiar la contraseña enseguida: en **⚙ Configuración → Usuarios** (arriba a la derecha), sección **🔑 Cambiar mi contraseña**. Ahí también se puede cambiar el nombre de usuario.
3. En **⚙ Configuración → Usuarios**: completar los datos reales del administrador y crear una cuenta para cada integrante de la familia (todas ven todo el programa).
4. En **⚙ Configuración → Copias de seguridad**: hacer la primera copia.

> Si se restauró una copia de otra PC, la cuenta `admin` no se crea: se entra con los mismos usuarios y contraseñas que en la otra PC.

---

## Pasar los datos desde otra PC

1. **En la PC vieja:** abrir el programa → **⚙ Configuración** (arriba a la derecha) **→ Copias de seguridad → "Guardar una copia en otro lugar (pendrive)…"** y guardarla en un pendrive.
2. **En la PC nueva:** en el paso 2, cuando pregunta por la copia de seguridad, arrastrar ese archivo `.sql`.

El instalador restaura la copia y, si es de una versión anterior del programa, actualiza las tablas. Si la base de la PC nueva ya tenía datos, **se reemplazan por los de la copia**.

## Usar la base desde otras computadoras (red local)

Si varias PCs van a usar los mismos datos, la base se instala **solo en una** (la "servidor") y las demás se conectan a ella:

1. **En la PC servidor**, después del paso 2, abrir *MySQL 8.0 Command Line Client* (o Workbench), entrar como root y ejecutar (con la misma contraseña del paso 2):

   ```sql
   CREATE USER 'distribuidora'@'%' IDENTIFIED BY 'la contraseña del paso 2';
   GRANT ALL PRIVILEGES ON `DBDistribuidora`.* TO 'distribuidora'@'%';
   FLUSH PRIVILEGES;
   ```

2. Permitir el puerto en el firewall de la PC servidor: *Firewall de Windows Defender → Configuración avanzada → Reglas de entrada → Nueva regla → Puerto → TCP 3306 → Permitir*, solo para redes **privadas**.
3. Averiguar la IP de la PC servidor (en `cmd`: `ipconfig`, la "Dirección IPv4", por ejemplo `192.168.0.10`).
4. **En cada PC cliente** no se instala MySQL: solo el programa, con un `configuracion.json` igual al del paso 3 pero con `"Servidor": "192.168.0.10"` (la IP del servidor).

> Las copias de seguridad conviene hacerlas desde la PC servidor.

## Instalación manual (sin el instalador)

Con **MySQL Workbench**, conectado como root:

1. Abrir `01-crear-base-y-usuario.sql`, reemplazar las **2** apariciones de `Cambiar.Esta.Clave` por la contraseña elegida y ejecutarlo (botón del rayo ⚡).
2. Abrir y ejecutar `02-crear-tablas.sql` (sin cambios).
3. Para traer datos de otra PC: *Server → Data Import → Import from Self-Contained File*, elegir la copia `.sql`, *Default Target Schema*: `DBDistribuidora` → *Start Import*. Después ejecutar de nuevo `02-crear-tablas.sql`.
4. Si no se trajeron datos: abrir y ejecutar `03-crear-administrador.sql`.
5. Seguir con los pasos 3 y 4.

O desde la consola (`cmd`), en esta carpeta:

```bat
set MYSQL="C:\Program Files\MySQL\MySQL Server 8.0\bin\mysql.exe"
%MYSQL% -u root -p < 01-crear-base-y-usuario.sql
%MYSQL% -u root -p < 02-crear-tablas.sql
%MYSQL% -u root -p < 03-crear-administrador.sql
```

## Problemas frecuentes

| Mensaje | Qué pasa y qué hacer |
|---|---|
| *No se encontró mysql.exe* (instalador) | MySQL Server no está instalado (paso 1), o se instaló en otra carpeta: agregar su carpeta `bin` al PATH. |
| *Access denied for user 'root'* (instalador) | La contraseña de root es incorrecta. Volver a ejecutar el instalador. |
| *Can't connect to MySQL server* (instalador) o *no hay conexión con la base de datos* (programa) | MySQL está apagado o el puerto no es el correcto. Abrir *Servicios* de Windows (`services.msc`), buscar **MySQL80** e *Iniciar*. Revisar el puerto en `configuracion.json`. |
| *MySQL rechazó el usuario o la contraseña* (programa) | `Usuario` o `Contrasena` de `configuracion.json` no coinciden con los del paso 2. Se puede volver a ejecutar el instalador: le pone al usuario la contraseña nueva. |
| *No se encontró el archivo de configuración* (programa) | Falta `configuracion.json` junto al programa (paso 3). |
| *La base de datos no está actualizada para esta versión del programa* (programa) | Se instaló una versión nueva del programa: hacer una copia de seguridad y ejecutar de nuevo `instalar-base.bat`. |
| El programa no permite entrar con `admin` | Si se restauró una copia, se usan los usuarios de la otra PC. Si no, revisar que el paso 2 haya dicho *"cuenta admin creada"*. |

---

## Copias de seguridad automáticas

El programa hace una copia de seguridad cada vez que se cierra (y al iniciar sesión, si pasó más de un día sin copias). Se guardan en la carpeta de copias (`CarpetaCopias` en `configuracion.json`; por defecto `Documentos\Distribuidora Elsa María\Copias de seguridad`). Se conservan las últimas 30 automáticas; las que se hacen a mano desde *Copias de seguridad* no se borran nunca. Conviene igual guardar una copia en un pendrive cada tanto.

---

## Para quien desarrolla el programa

Las pruebas automáticas crean y borran la base `DBDistribuidora_Pruebas` con el mismo usuario de `configuracion.json`. Si el programa usa el usuario `distribuidora` (no `root`), hay que darle permiso sobre esa base una sola vez, como root:

```sql
GRANT ALL PRIVILEGES ON `DBDistribuidora\_Pruebas`.* TO 'distribuidora'@'localhost';
```

Cada vez que se agrega una migración, hay que regenerar `02-crear-tablas.sql` desde la carpeta raíz del repositorio:

```bat
dotnet tool restore
dotnet ef migrations script --idempotent --project Aplicacion-Distribuidora --output Instalacion\02-crear-tablas.sql
```

Después, volver a agregarle al principio el encabezado y la línea ``USE `DBDistribuidora`;`` (el instalador ejecuta el archivo sin elegir una base de antemano).
