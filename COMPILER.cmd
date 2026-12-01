@echo off
cd /d "%~dp0"
echo.
echo  Compilation de GtaClipNamer.exe (1 a 3 minutes la premiere fois)...
echo.
where dotnet >nul 2>&1
if errorlevel 1 (
  echo  Le SDK .NET n'est pas installe. Installe le ".NET SDK" depuis https://dotnet.microsoft.com/download
  pause
  exit /b 1
)
dotnet publish GtaClipNamer.csproj -c Release -o "%~dp0Programme" -nologo
if errorlevel 1 (
  echo.
  echo  ECHEC de la compilation : fais une capture de cette fenetre et envoie-la a Claude.
  pause
  exit /b 1
)
echo.
echo  OK ! Le programme est pret : dossier "Programme" ^> GtaClipNamer.exe
echo  (tu peux creer un raccourci sur le bureau)
start "" "%~dp0Programme"
pause
