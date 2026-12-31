@echo off
rem Builds the bots on the first run or after an update, then opens the window.
cd /d "%~dp0"
set DOTNET_GCgen0size=0x800000
where dotnet >nul 2>nul || (echo The .NET 8 SDK is needed: https://dotnet.microsoft.com/download & pause & exit /b 1)
:check
tasklist /fi "imagename eq NebulaBots.exe" 2>nul | find /i "NebulaBots.exe" >nul && (echo Nebula Bots is already open. Close its window first. & pause & goto check)
echo Getting Nebula Bots ready...
dotnet build -c Release --nologo -v q || (echo. & echo The build failed. Copy the red text above and send it over. & pause & exit /b 1)
start "" "bin\Release\net8.0-windows\NebulaBots.exe"
