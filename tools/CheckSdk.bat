@echo off
rem =====================================================================
rem  CheckSdk.bat - LNK1181 (advapi32.lib) diagnostic, read-only.
rem  Run this ONLY if build.bat still fails with LNK1181 after you
rem  installed the Windows 11 SDK. Paste the whole output back to Muse.
rem  It changes nothing; it only prints what is installed and where.
rem =====================================================================
setlocal
echo == .NET SDKs ==
dotnet --list-sdks
echo.
echo == Visual Studio with C++ tools ==
"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
echo.
echo == Windows SDK root (registry) ==
reg query "HKLM\SOFTWARE\Microsoft\Windows Kits\Installed Roots" /v KitsRoot10
echo.
echo == advapi32.lib per installed SDK version ==
for /d %%d in ("%ProgramFiles(x86)%\Windows Kits\10\Lib\*") do (
    if exist "%%d\um\x64\advapi32.lib" (
        echo [OK] %%d\um\x64\advapi32.lib
    ) else (
        echo [NG] %%d - no um\x64\advapi32.lib
    )
)
echo.
echo == All advapi32.lib copies found under Windows Kits ==
dir /s /b "%ProgramFiles(x86)%\Windows Kits\10\Lib\advapi32.lib" 2>nul
echo.
echo Done. If every line above is [NG] or empty, the SDK libraries
echo really are not installed yet - install the Windows 11 SDK and
echo run build.bat again.
pause
endlocal
