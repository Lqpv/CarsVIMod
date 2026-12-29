@echo off
rem Builds package\CarsVIMod\CarsVIMod-Gauge.exe with the C# compiler that comes with Windows (.NET Framework 4.x).
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
set /p VER=<"%~dp0..\package\version.txt"
if not exist "%~dp0..\target" mkdir "%~dp0..\target"
> "%~dp0..\target\GaugeVersion.cs" echo [assembly: System.Reflection.AssemblyVersion("%VER%.0")] [assembly: System.Reflection.AssemblyFileVersion("%VER%.0")]
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:"%~dp0..\package\CarsVIMod\CarsVIMod-Gauge.exe" /win32icon:"%~dp0..\app\CarsVIMod.ico" ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll "%~dp0*.cs" "%~dp0..\target\GaugeVersion.cs"
