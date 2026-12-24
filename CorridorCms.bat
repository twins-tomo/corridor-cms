@echo off
rem Corridor CMS launcher.
rem Builds CorridorCms.exe from the .cs files on first run and after a
rem version change, using the C# compiler that ships with Windows.
rem WebView2 SDK DLLs are bundled in lib\ (official NuGet package).
rem If they are missing, Setup-WebView2.ps1 tries to fetch them once;
rem if that fails, the app still builds and preview uses the browser.
setlocal
cd /d "%~dp0"

rem Icon: CorridorCMS.ico (corridor motif) is embedded into the exe.
set "ICON_FILE=CorridorCMS.ico"
set "ICON_ARG="
if defined ICON_FILE if exist "%ICON_FILE%" set "ICON_ARG=/win32icon:%ICON_FILE%"

set "VERSION="
if exist "VERSION" set /p VERSION=<VERSION
set "BUILT="
if exist ".built-version" set /p BUILT=<.built-version

if exist "CorridorCms.exe" if "%VERSION%"=="%BUILT%" goto launch

echo Building CorridorCms.exe (first run or update)...
set "CSC="
set "PLATFORM="
if exist "%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" (
  set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
  set "PLATFORM=x64"
)
if not defined CSC if exist "%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe" (
  set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
  set "PLATFORM=x86"
)
if not defined CSC (
  echo The Windows C# compiler csc.exe was not found.
  echo This tool needs Windows 10 or later with .NET Framework 4.x.
  pause
  exit /b 1
)

if not exist "lib\Microsoft.Web.WebView2.Core.dll" (
  echo WebView2 SDK DLLs not found. Trying one-time setup...
  powershell -NoProfile -ExecutionPolicy Bypass -File "Setup-WebView2.ps1"
)

set "WV2_DEFINE="
set "WV2_REFS="
if exist "lib\Microsoft.Web.WebView2.Core.dll" if exist "lib\Microsoft.Web.WebView2.WinForms.dll" (
  set "WV2_DEFINE=/define:WEBVIEW2"
  set "WV2_REFS=/reference:lib\Microsoft.Web.WebView2.Core.dll /reference:lib\Microsoft.Web.WebView2.WinForms.dll"
  copy /y "lib\Microsoft.Web.WebView2.Core.dll" "." >nul
  copy /y "lib\Microsoft.Web.WebView2.WinForms.dll" "." >nul
  if exist "lib\runtimes" xcopy /e /i /y "lib\runtimes" "runtimes" >nul
)

"%CSC%" /nologo /target:winexe /platform:%PLATFORM% /out:"CorridorCms.exe" %ICON_ARG% /win32manifest:"CorridorCms.manifest" %WV2_DEFINE% /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll %WV2_REFS% "Program.cs" "Html.cs" "Store.cs" "Generator.cs" "Import.cs" "Upload.cs" "MainForm.cs" "Dialogs.cs" > "compile.log" 2>&1
if errorlevel 1 (
  echo Build failed. Details are in compile.log:
  type "compile.log"
  echo.
  echo If Corridor CMS is already running, close it and try again.
  pause
  exit /b 1
)
> ".built-version" echo %VERSION%
echo Build finished.

:launch
start "" "CorridorCms.exe" %*
exit /b 0
