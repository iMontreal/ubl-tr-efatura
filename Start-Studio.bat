@echo off
setlocal
dotnet run --project "%~dp0src\UblTr.Studio\UblTr.Studio.csproj" -c Release
endlocal
