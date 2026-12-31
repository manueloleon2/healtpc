@echo off
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /codepage:65001 /target:winexe /win32manifest:EstadoPC.manifest /out:EstadoPC.exe /r:System.Management.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll InfoPC_Ventana.cs
if errorlevel 1 (echo Hubo un error al compilar.) else (echo Listo: se creo EstadoPC.exe)
pause
