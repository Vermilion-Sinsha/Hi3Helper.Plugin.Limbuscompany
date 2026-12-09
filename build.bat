@echo off
setlocal
rem =====================================================================
rem  Limbus Company (Steam) plugin for Collapse Launcher - build script
rem  Requirements (Windows):
rem    - .NET 11 SDK (or later)
rem    - Visual Studio Build Tools with "Desktop development with C++"
rem      workload (required by NativeAOT)
rem    - git (only for the first build, to fetch Hi3Helper.Plugin.Core)
rem  Output:
rem    package\LimbusCompany_1.2.1.0_API-0.1.7.0_<YYYYMMDD>.zip
rem    -> contains manifest.json + LimbusCompany.dll, ready to import
rem       from Collapse Launcher's Plugin Management menu.
rem =====================================================================

set _pluginName=Hi3Helper.Plugin.Limbus
set _version=1.2.1.0
set _apiVersion=0.1.7.0

set currentPath=%~dp0
set projectPath=%currentPath%%_pluginName%
set publishPath=%projectPath%\publish\Release
set packagePath=%currentPath%package

%~d0
cd %currentPath%

rem --- Check for a .NET 11 (or later) SDK ---
rem The plugin and Hi3Helper.Plugin.Core target net11.0. With an older SDK
rem (or no nuget.org source) restore fails for every package with NU1100.
echo Installed .NET SDKs:
dotnet --list-sdks
dotnet --list-sdks | findstr /R "^1[1-9]\. ^[2-9][0-9]\." >nul
if errorlevel 1 (
    echo.
    echo ERROR: No .NET 11 or later SDK was found.
    echo Install the .NET 11 SDK from https://dotnet.microsoft.com/download and run this script again.
    goto :Error
)

rem --- Check for the Visual C++ build tools (NativeAOT prerequisite) ---
rem Without them, publish fails with:
rem   "vswhere.exe failed to locate Visual Studio with
rem    Microsoft.VisualStudio.Component.VC.Tools.x86.x64"
set _vswhere=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe
set _vsPath=
if exist "%_vswhere%" (
    for /f "usebackq tokens=*" %%i in (`"%_vswhere%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set _vsPath=%%i
)
if not defined _vsPath (
    echo.
    echo ERROR: Visual C++ build tools were not found.
    echo NativeAOT needs Visual Studio ^(or Build Tools^) with the
    echo "Desktop development with C++" workload installed.
    echo Download "Build Tools for Visual Studio" from:
    echo   https://visualstudio.microsoft.com/downloads/
    echo and select the C++ desktop workload, then run this script again.
    goto :Error
)
echo Visual Studio with C++ tools: %_vsPath%

rem --- Check for the Windows SDK (the linker needs advapi32.lib etc.) ---
rem Without it, publish fails with:
rem   "LINK : fatal error LNK1181: cannot open input file 'advapi32.lib'"
set _sdkLib=
for /d %%d in ("%ProgramFiles(x86)%\Windows Kits\10\Lib\*") do (
    if exist "%%d\um\x64\advapi32.lib" set _sdkLib=%%d
)
if not defined _sdkLib (
    echo.
    echo ERROR: Windows SDK libraries were not found ^(advapi32.lib is missing^).
    echo Open Visual Studio Installer, choose Modify, and add the
    echo "Windows 11 SDK" component - it is part of the
    echo "Desktop development with C++" workload - then run this script again.
    goto :Error
)
echo Windows SDK libraries: %_sdkLib%

rem --- Fetch the Plugin Core library (submodule) if it is missing ---
if not exist "%currentPath%Hi3Helper.Plugin.Core\Hi3Helper.Plugin.Core.csproj" (
    echo Fetching Hi3Helper.Plugin.Core...
    git clone --depth 1 https://github.com/CollapseLauncher/Hi3Helper.Plugin.Core.git "%currentPath%Hi3Helper.Plugin.Core" || goto :Error
)

rem --- Restore (explicit nuget.org source; nuget.config in this repo does the same) ---
dotnet restore "%projectPath%\%_pluginName%.csproj" --runtime win-x64 --source https://api.nuget.org/v3/index.json || goto :Error

rem --- Publish with NativeAOT ---
if exist "%projectPath%\publish" rmdir /S /Q "%projectPath%\publish"
dotnet publish "%projectPath%\%_pluginName%.csproj" --configuration Release --runtime win-x64 /p:PublishProfile=ReleasePublish-O2 || goto :Error

rem --- Generate manifest.json and zip the package ---
if exist "%packagePath%" rmdir /S /Q "%packagePath%"
mkdir "%packagePath%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%currentPath%tools\MakePackage.ps1" -PublishDir "%publishPath%" -PackageDir "%packagePath%" -Version "%_version%" -ApiVersion "%_apiVersion%" || goto :Error

echo.
echo Build succeeded. Package is in:
echo   %packagePath%
goto :End

:Error
echo.
echo Build FAILED with error status: %errorlevel%

:End
pause
endlocal
