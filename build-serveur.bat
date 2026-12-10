@echo off
chcp 65001 >nul
setlocal

REM ============================================================
REM  MelTime - construction du paquet SERVEUR et de son installeur
REM
REM  1. arrete les programmes du serveur
REM  2. publie Service, Tray et UI dans publish\Serveur
REM  3. compile l'installeur Inno Setup
REM
REM  Resultat : Installers\MelTimeServeur-<version>.exe
REM
REM  Usage : build-serveur.bat [--auto]
REM          --auto : pas de pause, pas d'ouverture du dossier
REM ============================================================

for /F "delims=" %%A in ('echo prompt $E^| cmd') do set "ESC=%%A"
set "VERT=%ESC%[92m"
set "ROUGE=%ESC%[91m"
set "JAUNE=%ESC%[93m"
set "CYAN=%ESC%[96m"
set "RAZ=%ESC%[0m"

set "ROOT=%~dp0"
set "PUB=%ROOT%publish\Serveur"
set "DEST_SERVICE=%PUB%\ProgramData\MelTime"
set "DEST_PROGRAM=%PUB%\ProgramFiles\MelTime"
set "INSTALLERS=%ROOT%Installers"
set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"

echo %CYAN%============================================%RAZ%
echo %CYAN%  MelTime - build SERVEUR%RAZ%
echo %CYAN%============================================%RAZ%
echo.

echo %JAUNE%  [INFO]%RAZ% Arret des programmes MelTime...
taskkill /IM MelTime.UI.exe /F >nul 2>&1
taskkill /IM MelTime.Tray.exe /F >nul 2>&1
taskkill /IM MelTime.Service.exe /F >nul 2>&1
echo   %VERT%[OK]%RAZ%   programmes arretes ou deja fermes
echo.

echo %JAUNE%  [INFO]%RAZ% Nettoyage de publish\Serveur...
if exist "%PUB%" rmdir /s /q "%PUB%"
echo.

call :Publier "MelTime.Server\MelTime.Service\MelTime.Service.csproj" "Service" "%DEST_SERVICE%"
if not "%errorlevel%"=="0" goto :Echec

call :Publier "MelTime.Server\MelTime.Tray\MelTime.Tray.csproj" "Tray" "%DEST_PROGRAM%"
if not "%errorlevel%"=="0" goto :Echec

call :Publier "MelTime.Server\MelTime.UI\MelTime.UI.csproj" "UI" "%DEST_PROGRAM%"
if not "%errorlevel%"=="0" goto :Echec

echo %JAUNE%  [INFO]%RAZ% Compilation de l'installeur...
echo.

if not exist "%ISCC%" (
    echo   %ROUGE%[ERREUR]%RAZ% Inno Setup 6 est introuvable.
    echo   Installez-le depuis https://jrsoftware.org/isdl.php
    goto :Echec
)

if not exist "%INSTALLERS%" mkdir "%INSTALLERS%"

REM On retire les versions precedentes du meme produit, pour ne pas laisser
REM plusieurs installeurs cote a cote et semer le doute sur celui a livrer.
if exist "%INSTALLERS%\MelTimeServeur-*.exe" del /q "%INSTALLERS%\MelTimeServeur-*.exe"

"%ISCC%" /Q "%ROOT%inno\Serveur.iss"
if not "%errorlevel%"=="0" (
    echo   %ROUGE%[ERREUR]%RAZ% Compilation de l'installeur impossible.
    goto :Echec
)

for %%F in ("%INSTALLERS%\MelTimeServeur-*.exe") do echo   %VERT%[OK]%RAZ%   %%~nxF

echo.
echo %VERT%============================================%RAZ%
echo %VERT%  BUILD SERVEUR TERMINE%RAZ%
echo %VERT%============================================%RAZ%
echo.
echo   Installeur dans : %INSTALLERS%
goto :Fin

:Echec
echo.
echo %ROUGE%============================================%RAZ%
echo %ROUGE%  ECHEC DU BUILD SERVEUR%RAZ%
echo %ROUGE%============================================%RAZ%
if /I not "%~1"=="--auto" pause
exit /b 1

:Fin
if /I not "%~1"=="--auto" start "" "%INSTALLERS%"
if /I not "%~1"=="--auto" pause
exit /b 0

REM ============================================================
REM  Publication d'un projet
REM  %1 = chemin du .csproj, relatif a la racine
REM  %2 = nom affiche
REM  %3 = dossier de destination
REM ============================================================
:Publier
set "PROJET=%~1"
set "NOM=%~2"
set "CIBLE=%~3"
echo   [....] %NOM%
dotnet publish "%ROOT%%PROJET%" -c Release -r win-x64 --self-contained false -p:PlatformTarget=x64 -o "%CIBLE%" --nologo -v quiet
if not "%errorlevel%"=="0" (
    echo   %ROUGE%[ERREUR]%RAZ% publication de %NOM% impossible
    exit /b 1
)
echo   %VERT%[OK]%RAZ%   %NOM%
echo.
exit /b 0
