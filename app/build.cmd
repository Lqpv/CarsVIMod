@echo off
rem Builds CarsVIMod.exe with the C# compiler that comes with Windows (.NET Framework 4.x).
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
rem The typeface (app\fonts: IBM Plex Sans Arabic, SIL Open Font License) and the cars' table go inside the exe.
rem So does the mod itself (package\): build it and gauge\ first.
rem The 3D view's libraries (WPF), beside the compiler.
for %%I in ("%CSC%") do set NET=%%~dpI
set NET=%NET:~0,-1%
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:"%~dp0CarsVIMod.exe" /win32icon:"%~dp0CarsVIMod.ico" /main:CarsVI.Program /resource:"%~dp0shifter.png",shifter.png ^
  /resource:"%~dp0fonts\IBMPlexSansArabic-Regular.ttf",IBMPlexSansArabic-Regular.ttf /resource:"%~dp0fonts\IBMPlexSansArabic-SemiBold.ttf",IBMPlexSansArabic-SemiBold.ttf /resource:"%~dp0fonts\IBMPlexSansArabic-Bold.ttf",IBMPlexSansArabic-Bold.ttf ^
  /resource:"%~dp0..\package\CarsVIMod.dll",mod/CarsVIMod.dll /resource:"%~dp0..\package\CarsVIMod\CarsVIMod-Gauge.exe",mod/CarsVIMod-Gauge.exe /resource:"%~dp0..\package\version.txt",mod/version.txt ^
  /resource:"%~dp0cars.json",cars.json /resource:"%~dp0czft\scratchvocab.bin",scratchvocab.bin ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll ^
  /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.VisualBasic.dll ^
  /r:"%NET%\WPF\PresentationCore.dll" /r:"%NET%\WPF\PresentationFramework.dll" /r:"%NET%\WPF\WindowsBase.dll" /r:"%NET%\WPF\WindowsFormsIntegration.dll" /r:System.Xaml.dll ^
  "%~dp0*.cs" "%~dp0czft\*.cs" "%~dp0..\gauge\Gauges.cs" "%~dp0..\gauge\Stickers.cs" "%~dp0..\gauge\Menu.cs"
