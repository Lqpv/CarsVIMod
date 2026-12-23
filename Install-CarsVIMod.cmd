@echo off
title CarsVIMod - Installer
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\install.ps1" -Interactive
if errorlevel 1 (
    echo.
    echo Installer stopped. Check the message above.
)
echo.
pause
