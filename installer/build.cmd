@echo off
rem Publishes the single-file FileSorter.exe and builds the installer:
rem   artifacts\publish\win-x64\FileSorter.exe
rem   artifacts\installer\FileSorter-<version>-setup.exe
setlocal
cd /d "%~dp0.."

dotnet publish FileSorter -p:PublishProfile=win-x64 -nologo || exit /b 1

set "ISCC=%LocalAppData%\Programs\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" (
    echo Inno Setup 6 not found. Install it: winget install JRSoftware.InnoSetup
    exit /b 1
)
"%ISCC%" /Q installer\FileSorter.iss || exit /b 1
echo Installer: artifacts\installer
