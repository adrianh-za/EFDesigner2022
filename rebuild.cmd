@echo off
setlocal
rem Rebuilds the Release VSIX with the latest Visual Studio 2022 or 2026, then reinstalls it with reload.cmd.
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -prerelease -version [17.0^,19.0^) -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set "MSBUILD=%%i"
if not defined MSBUILD (
   echo MSBuild from Visual Studio 2022 or 2026 was not found.
   exit /b 1
)
"%MSBUILD%" "%~dp0src\EFDesigner2022.sln" /restore /t:Rebuild /p:Configuration=Release "/p:Platform=Any CPU" /p:DeployExtension=false /nologo /verbosity:minimal
if errorlevel 1 exit /b 1
call "%~dp0reload.cmd"
