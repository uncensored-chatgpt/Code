@echo off
rem Builds NoFilterGPT Code from this folder and opens it.
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\build.ps1" && start "" "winui\publish\NoFilterGPT Code.exe" && exit /b 0
echo.
echo The build did not finish. The lines above say why.
pause
exit /b 1
