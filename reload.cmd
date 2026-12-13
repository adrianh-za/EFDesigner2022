@echo off
setlocal
rem Reinstalls the Release VSIX that rebuild.cmd or Visual Studio built into the latest Visual Studio 2022 or 2026.
set "VSIX=%~dp0src\DslPackage\bin\Release\Sawczyn.EFDesigner.EFModel.DslPackage.vsix"
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -prerelease -version [17.0^,19.0^) -property installationPath`) do set "VSINSTALL=%%i"
if not defined VSINSTALL (
   echo Visual Studio 2022 or 2026 was not found.
   exit /b 1
)
if not exist "%VSIX%" (
   echo %VSIX% was not found. Run rebuild.cmd to build the Release VSIX.
   exit /b 1
)
rem The identity in src\DslPackage\source.extension.vsixmanifest, then the pre-5.0 identity. Uninstalling fails harmlessly when it isn't installed.
"%VSINSTALL%\Common7\IDE\VSIXInstaller.exe" /q /u:adrianh-za.EntityFrameworkVisualEditorPlus
"%VSINSTALL%\Common7\IDE\VSIXInstaller.exe" /q /u:adrianh-za.EFDesigner2022
"%VSINSTALL%\Common7\IDE\VSIXInstaller.exe" /q "%VSIX%"
