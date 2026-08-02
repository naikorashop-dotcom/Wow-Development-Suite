@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>nul || (
  echo ERROR: .NET 9 SDK was not found.
  echo Download it from the official Microsoft .NET website.
  pause
  exit /b 1
)

dotnet restore PDS.sln || goto :error
dotnet publish src\PDS\PDS.csproj -c Release -r win-x64 --self-contained true -o publish\PDS || goto :error

echo.
echo PDS was published successfully to:
echo %CD%\publish\PDS
pause
exit /b 0

:error
echo.
echo Build failed.
pause
exit /b 1
