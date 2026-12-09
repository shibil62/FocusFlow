@echo off
REM One-click build for Windows 10/11. Needs the .NET 8 SDK. Optional: WiX Toolset v3 for the MSI.
setlocal
cd /d "%~dp0"
echo [1/3] Publishing self-contained FocusFlow.exe...
dotnet publish src\FocusFlow.App\FocusFlow.App.csproj -c Release -o publish || goto :fail
if not exist dist mkdir dist
copy /y publish\FocusFlow.exe dist\FocusFlow.exe >nul
echo [2/3] Building the MSI installer (needs WiX v3)...
call installer\build-msi.cmd
if errorlevel 2 echo   Skipped: WiX not installed. The exe is still ready.
if errorlevel 1 if not errorlevel 2 goto :fail
echo [3/3] Done.
echo   EXE: dist\FocusFlow.exe
exit /b 0
:fail
echo.
echo BUILD FAILED. Copy the red error lines above and send them back to fix.
exit /b 1
