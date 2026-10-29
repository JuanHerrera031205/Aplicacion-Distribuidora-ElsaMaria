# =====================================================================
#  Instala la base de datos del programa en esta PC (ver LEEME.md).
#  Se ejecuta con doble clic en instalar-base.bat.
#
#  1. Crea la base DBDistribuidora y el usuario de MySQL "distribuidora".
#  2. Si se indica una copia de seguridad de otra PC, la restaura.
#  3. Crea o actualiza las tablas.
#  4. Si la base no tiene cuentas, crea la cuenta "admin".
#  5. Opcional: escribe configuracion.json en la carpeta del programa.
#
#  Los parámetros son opcionales: lo que falte se pregunta en pantalla.
# =====================================================================
param(
    [string]$Servidor = "localhost",
    [int]$Puerto = 0,
    [string]$BaseDeDatos = "DBDistribuidora",
    [string]$Usuario = "distribuidora",
    [string]$ClaveRoot,
    [string]$ClaveUsuario,
    [string]$Copia,
    [string]$CarpetaPrograma,
    [switch]$SinPreguntas
)

$ErrorActionPreference = "Stop"
$carpeta = Split-Path -Parent $MyInvocation.MyCommand.Path
$marcaCopia = "-- Copia de seguridad - Distribuidora Elsa María"

function Pedir([string]$texto, [string]$porDefecto) {
    if ($SinPreguntas) { return $porDefecto }
    $respuesta = Read-Host "$texto [$porDefecto]"
    if ([string]::IsNullOrWhiteSpace($respuesta)) { return $porDefecto }
    return $respuesta.Trim()
}

function PedirClave([string]$texto) {
    $segura = Read-Host $texto -AsSecureString
    $puntero = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($segura)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($puntero) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($puntero) }
}

function Paso([string]$texto) { Write-Host ""; Write-Host "==> $texto" -ForegroundColor Cyan }

function Fallar([string]$texto) {
    Write-Host ""
    Write-Host "ERROR: $texto" -ForegroundColor Red
    exit 1
}

# Busca mysql.exe: primero en el PATH, después en las carpetas donde lo instala el MySQL Installer
function BuscarMysql {
    $comando = Get-Command mysql.exe -ErrorAction SilentlyContinue
    if ($comando) { return $comando.Source }
    $encontrado = Get-ChildItem "C:\Program Files\MySQL\MySQL Server *\bin\mysql.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1
    if ($encontrado) { return $encontrado.FullName }
    return $null
}

# Ejecuta un archivo .sql con mysql.exe como root. Los textos se reemplazan en una copia temporal
# (nombre de la base, usuario, contraseña), así los archivos originales nunca se modifican.
function EjecutarSql([string]$archivo, [hashtable]$reemplazos, [string]$base) {
    $texto = [IO.File]::ReadAllText($archivo, [Text.Encoding]::UTF8)
    if ($reemplazos) {
        foreach ($clave in $reemplazos.Keys) { $texto = $texto.Replace($clave, $reemplazos[$clave]) }
    }
    $temporal = [IO.Path]::Combine([IO.Path]::GetTempPath(), "instalar-base-" + [Guid]::NewGuid().ToString("N") + ".sql")
    [IO.File]::WriteAllText($temporal, $texto, (New-Object Text.UTF8Encoding($false)))
    try {
        $argumentos = @("--host=$Servidor", "--port=$Puerto", "--user=root", "--default-character-set=utf8mb4", "--table")
        if ($base) { $argumentos += "--database=$base" }
        # La contraseña va por variable de entorno, no en la línea de comandos (no queda a la vista)
        $env:MYSQL_PWD = $ClaveRoot
        $proceso = Start-Process -FilePath $mysql -ArgumentList $argumentos -RedirectStandardInput $temporal `
            -NoNewWindow -Wait -PassThru
        if ($proceso.ExitCode -ne 0) { Fallar "MySQL devolvió un error al ejecutar $(Split-Path -Leaf $archivo) (ver el mensaje de arriba)." }
    }
    finally {
        $env:MYSQL_PWD = $null
        Remove-Item $temporal -ErrorAction SilentlyContinue
    }
}

function TextoSql([string]$valor) { return $valor.Replace("\", "\\").Replace("'", "''") }
function TextoJson([string]$valor) { return $valor.Replace("\", "\\").Replace('"', '\"') }

Write-Host "Instalación de la base de datos - Distribuidora Elsa María" -ForegroundColor Green

$mysql = BuscarMysql
if (-not $mysql) { Fallar "No se encontró mysql.exe. Instalá MySQL Server 8 (paso 1 de LEEME.md) y volvé a ejecutar." }
Write-Host "Cliente de MySQL: $mysql"

if ($Puerto -eq 0) { $Puerto = [int](Pedir "Puerto de MySQL" "3306") }
if (-not $ClaveRoot) { $ClaveRoot = PedirClave "Contraseña de root de MySQL (la que elegiste al instalarlo)" }

if (-not $ClaveUsuario) {
    while ($true) {
        $ClaveUsuario = PedirClave "Contraseña NUEVA para el usuario '$Usuario' que usa el programa (mínimo 8 caracteres)"
        $repetida = PedirClave "Repetila"
        if ($ClaveUsuario.Length -lt 8) { Write-Host "Tiene que tener al menos 8 caracteres." -ForegroundColor Yellow; continue }
        if ($ClaveUsuario -ne $repetida) { Write-Host "Las dos contraseñas no coinciden." -ForegroundColor Yellow; continue }
        break
    }
}

if (-not $PSBoundParameters.ContainsKey("Copia") -and -not $SinPreguntas) {
    $Copia = Pedir "Si tenés una copia de seguridad de la otra PC (.sql), arrastrala acá; si no, Enter" ""
}
$Copia = ($Copia -replace '^"|"$', '').Trim()
if ($Copia) {
    if (-not (Test-Path $Copia)) { Fallar "No existe el archivo $Copia" }
    $primeraLinea = Get-Content $Copia -TotalCount 1 -Encoding UTF8
    if ($primeraLinea -ne $marcaCopia) { Fallar "El archivo $Copia no es una copia de seguridad hecha por el programa." }
}

# Los archivos .sql están escritos para la base y el usuario por defecto
$cambios = @{ "``DBDistribuidora``" = "``$BaseDeDatos``"; "'distribuidora'@" = "'$Usuario'@" }

Paso "1/4 Creando la base '$BaseDeDatos' y el usuario '$Usuario'"
$conClave = $cambios.Clone()
$conClave["'Cambiar.Esta.Clave'"] = "'" + (TextoSql $ClaveUsuario) + "'"
EjecutarSql (Join-Path $carpeta "01-crear-base-y-usuario.sql") $conClave $null

if ($Copia) {
    Paso "2/4 Restaurando la copia de seguridad"
    EjecutarSql $Copia $null $BaseDeDatos
} else {
    Paso "2/4 Sin copia de seguridad para restaurar (los datos que ya tenga la base no se tocan)"
}

Paso "3/4 Creando o actualizando las tablas"
EjecutarSql (Join-Path $carpeta "02-crear-tablas.sql") $cambios $null

Paso "4/4 Revisando la cuenta de administrador"
EjecutarSql (Join-Path $carpeta "03-crear-administrador.sql") $cambios $null

if (-not $PSBoundParameters.ContainsKey("CarpetaPrograma") -and -not $SinPreguntas) {
    $CarpetaPrograma = Pedir "Carpeta donde está el programa (la de Aplicacion-Distribuidora.exe) para crear configuracion.json; Enter para saltear" ""
}
$CarpetaPrograma = ($CarpetaPrograma -replace '^"|"$', '').Trim()
$json = @"
// Configuración de esta PC. Después de cambiar algo, cerrá y volvé a abrir el programa.
{
  "Servidor": "$(TextoJson $Servidor)",
  "Puerto": $Puerto,
  "Usuario": "$(TextoJson $Usuario)",
  "Contrasena": "$(TextoJson $ClaveUsuario)",
  "BaseDeDatos": "$(TextoJson $BaseDeDatos)",
  "CarpetaCopias": "",
  "NombreNegocio": "Distribuidora Elsa María",
  "DireccionNegocio": "",
  "TelefonoNegocio": ""
}
"@
if ($CarpetaPrograma) {
    if (-not (Test-Path $CarpetaPrograma -PathType Container)) { Fallar "No existe la carpeta $CarpetaPrograma" }
    $destino = Join-Path $CarpetaPrograma "configuracion.json"
    if (Test-Path $destino) {
        Copy-Item $destino "$destino.anterior" -Force
        Write-Host "Ya había un configuracion.json: se guardó una copia como configuracion.json.anterior"
    }
    [IO.File]::WriteAllText($destino, $json, (New-Object Text.UTF8Encoding($false)))
    Write-Host "Se creó $destino"
}

Write-Host ""
Write-Host "Instalación terminada." -ForegroundColor Green
if (-not $CarpetaPrograma) {
    Write-Host "Falta crear configuracion.json junto al programa con estos datos (paso 4 de LEEME.md):"
    Write-Host "  Servidor: $Servidor   Puerto: $Puerto   Usuario: $Usuario   BaseDeDatos: $BaseDeDatos"
}
if (-not $Copia) {
    Write-Host "Para entrar al programa: usuario 'admin', contraseña 'Cambiar.123'. Cambiala apenas entres."
}
