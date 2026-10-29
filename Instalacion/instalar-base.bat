@echo off
rem Instala la base de datos del programa. Doble clic y seguir las preguntas (ver LEEME.md).
rem Se usa PowerShell sin cambiar la configuración de seguridad de Windows: el permiso es solo para este script.
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0instalar-base.ps1" %*
echo.
pause
