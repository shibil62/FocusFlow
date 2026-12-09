@echo off
REM Builds dist\FocusFlow-<version>-x64.msi from the published exe. Needs WiX Toolset v3 (candle.exe + light.exe).
REM Run build.cmd first (it calls this for you).
setlocal
set "ROOT=%~dp0.."
set "VER=1.0.0"
set "WB="
if defined WIX if exist "%WIX%bin\candle.exe" set "WB=%WIX%bin\"
where candle >nul 2>nul && set "WB="
if not defined WB (where candle >nul 2>nul || (echo WiX v3 not found. Install it from https://github.com/wixtoolset/wix3/releases ^(wix314.exe^) and re-run. & exit /b 2))
if not exist "%ROOT%\publish\FocusFlow.exe" (echo publish\FocusFlow.exe is missing - run build.cmd first. & exit /b 1)
if not exist "%ROOT%\build\obj" mkdir "%ROOT%\build\obj"
if not exist "%ROOT%\dist" mkdir "%ROOT%\dist"
"%WB%candle.exe" -nologo -arch x64 -ext WixUIExtension -ext WixUtilExtension -dVersion=%VER% -dRoot="%ROOT%" -dPublishDir="%ROOT%\publish" -out "%ROOT%\build\obj\\" "%ROOT%\installer\FocusFlow.wxs" || exit /b 1
"%WB%light.exe" -nologo -sval -ext WixUIExtension -ext WixUtilExtension -cultures:en-us -out "%ROOT%\dist\FocusFlow-%VER%-x64.msi" "%ROOT%\build\obj\FocusFlow.wixobj" || exit /b 1
echo MSI: dist\FocusFlow-%VER%-x64.msi
exit /b 0
