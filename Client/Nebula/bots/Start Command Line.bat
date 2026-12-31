@echo off
rem The bots without a window, which uses less memory. Builds on the first run or after an update.
cd /d "%~dp0"
set DOTNET_GCgen0size=0x800000
where dotnet >nul 2>nul || (echo The .NET 8 SDK is needed: https://dotnet.microsoft.com/download & pause & exit /b 1)
tasklist /fi "imagename eq nebula-bots.exe" 2>nul | find /i "nebula-bots.exe" >nul && (echo The command-line bots are already open in another window. & pause & exit /b 1)
echo Getting Nebula Bots ready...
dotnet build Cli\NebulaCli.csproj -c Release --nologo -v q || (echo. & echo The build failed. Copy the red text above and send it over. & pause & exit /b 1)
cls
"Cli\bin\Release\net8.0\nebula-bots.exe" %*
if errorlevel 1 pause
