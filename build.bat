@echo off
REM ============================================================
REM  Compile NovaVox (edition .NET/WPF) en executable Windows
REM  autonome, genere l'installateur (Inno Setup), puis publie/
REM  notifie (GitHub Releases, Discord).
REM
REM  A executer SUR WINDOWS, avec le SDK .NET 8 installe et dans
REM  le PATH, depuis la racine du depot (a cote de NovaVox.sln).
REM
REM  Resultat : dist\NovaVox\NovaVox.exe
REM  (plus toutes les DLL necessaires a cote -- publication
REM  "self-contained" : la machine cible n'a PAS besoin d'installer
REM  .NET separement, contrairement a une publication classique).
REM ============================================================
setlocal enabledelayedexpansion
cd /d "%~dp0"

echo [1/4] Verification du SDK .NET...
where dotnet >nul 2>&1
if errorlevel 1 (
    echo ERREUR : "dotnet" introuvable dans le PATH.
    echo Installe le SDK .NET 8 depuis https://dotnet.microsoft.com/download/dotnet/8.0
    pause
    exit /b 1
)

if not exist "src\NovaVox.App\NovaVox.App.csproj" (
    echo ERREUR : src\NovaVox.App\NovaVox.App.csproj introuvable.
    echo Ce script doit etre lance depuis la racine du depot.
    pause
    exit /b 1
)

echo [2/4] Nettoyage des anciens builds...
if exist dist rmdir /s /q dist

echo [3/4] Publication (Release, autonome, win-x64)...
REM --self-contained (pas PublishSingleFile) : NAudio/Vortice.DirectInput
REM (COM) et Vosk (bindings natifs) sont plus fiables publies "en dossier
REM eclate" qu'assembles dans un seul .exe -- meme choix que --onedir
REM (plutot que --onefile) cote build_exe.bat de la version Python, pour
REM les memes raisons.
dotnet publish src\NovaVox.App\NovaVox.App.csproj ^
    -c Release ^
    -r win-x64 ^
    --self-contained true ^
    -p:PublishSingleFile=false ^
    -o dist\NovaVox

if errorlevel 1 (
    echo ERREUR pendant la publication. Voir le detail ci-dessus.
    pause
    exit /b 1
)

echo   -^> Publie dans dist\NovaVox\
echo   -^> icon.ico / patch_maj.txt / logo.png / background.png (s'ils
echo      existent a la racine du depot) sont deja copies automatiquement
echo      par la publication (voir les entrees Content du .csproj) --
echo      pas de copie manuelle necessaire ici, contrairement a PyInstaller.

echo.
echo Extraction de la version depuis patch_maj.txt...
set APPVER=0.0.0
for /f "tokens=1 delims= " %%v in ('findstr /r /i "^v[0-9]" patch_maj.txt') do (
    set APPVER=%%v
    goto :gotver
)
:gotver
set APPVER=%APPVER:v=%
echo   -^> Version detectee : %APPVER%

REM Notes de version : extrait uniquement le bloc de la version courante
REM depuis patch_maj.txt, plutot que tout l'historique complet. Partage
REM entre la publication GitHub et la notification Discord ci-dessous.
REM Delegue a PowerShell (extract_release_notes.ps1) plutot qu'une boucle
REM batch native : le changelog utilise ">" comme separateur visuel de
REM chemin de menu (ex. "Reglages > Sons"), et une boucle "for /f" avec
REM expansion retardee (!LINE!) directement collee a une redirection
REM re-interprete CE ">" comme une VRAIE redirection a l'execution.
set "NOTES_FILE=%TEMP%\novavoxnet_release_notes.txt"
if exist "%NOTES_FILE%" del /q "%NOTES_FILE%"
powershell -NoProfile -ExecutionPolicy Bypass -File "extract_release_notes.ps1" -PatchFile "patch_maj.txt" -NotesFile "%NOTES_FILE%"
if not exist "%NOTES_FILE%" echo Voir patch_maj.txt pour le detail.> "%NOTES_FILE%"

echo.
echo [4/4] Compilation de l'installateur (Inno Setup)...
set ISCC="C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if not exist %ISCC% goto :iscc_missing

if exist "Output\NovaVoxNET_Setup_GitHub.exe" del /q "Output\NovaVoxNET_Setup_GitHub.exe"
echo https://api.github.com/repos/ammoniak07/NovaVox_2/releases/latest> "dist\NovaVox\update_source.txt"
%ISCC% /DMyAppVersion=%APPVER% installer.iss
if not exist "Output\NovaVoxNET_Setup.exe" goto :iscc_failed
ren "Output\NovaVoxNET_Setup.exe" "NovaVoxNET_Setup_GitHub.exe"
echo   -^> Installateur genere : Output\NovaVoxNET_Setup_GitHub.exe
goto :iscc_done

:iscc_missing
echo   -^> Inno Setup introuvable, installateur non genere.
echo      Installe-le depuis https://jrsoftware.org/isdl.php
goto :iscc_done

:iscc_failed
echo   -^> ERREUR : la compilation de l'installateur a echoue.

:iscc_done

echo.
REM ============================================================
REM  Publication automatique sur GitHub Releases.
REM
REM  Necessite GitHub CLI (gh), installe une seule fois
REM  manuellement (https://cli.github.com/) puis connecte via
REM  "gh auth login" une seule fois (session ensuite memorisee sur
REM  cette machine).
REM ============================================================
echo Publication sur GitHub Releases (ammoniak07/NovaVox_2)...
where gh >nul 2>&1
if errorlevel 1 goto :gh_missing

gh auth status >nul 2>&1
if errorlevel 1 goto :gh_not_logged_in

if not exist "Output\NovaVoxNET_Setup_GitHub.exe" goto :gh_no_exe

set GH_REPO=ammoniak07/NovaVox_2
set GH_TAG=v%APPVER%

gh release view %GH_TAG% --repo %GH_REPO% >nul 2>&1
if errorlevel 1 goto :gh_create
goto :gh_upload

:gh_create
gh release create %GH_TAG% "Output\NovaVoxNET_Setup_GitHub.exe" --repo %GH_REPO% --title "NovaVoxNET %APPVER%" --notes-file "%NOTES_FILE%"
if errorlevel 1 goto :gh_create_failed
echo   -^> Release %GH_TAG% creee sur GitHub, NovaVoxNET_Setup_GitHub.exe joint.
goto :gh_done

:gh_create_failed
echo   -^> ERREUR lors de la creation de la release GitHub %GH_TAG%.
goto :gh_done

:gh_upload
gh release upload %GH_TAG% "Output\NovaVoxNET_Setup_GitHub.exe" --repo %GH_REPO% --clobber
if errorlevel 1 goto :gh_upload_failed
echo   -^> Release %GH_TAG% existante mise a jour sur GitHub.
goto :gh_done

:gh_upload_failed
echo   -^> ERREUR lors de la mise a jour de la release GitHub %GH_TAG%.
goto :gh_done

:gh_missing
echo   -^> gh introuvable, publication GitHub ignoree.
echo      Installe-le depuis https://cli.github.com/ puis lance "gh auth login" une fois.
goto :gh_done

:gh_not_logged_in
echo   -^> gh n'est pas connecte a un compte GitHub, publication ignoree.
echo      Lance "gh auth login" une fois manuellement, puis relance ce script.
goto :gh_done

:gh_no_exe
echo   -^> Output\NovaVoxNET_Setup_GitHub.exe introuvable, publication GitHub ignoree.

:gh_done

REM Notification Discord APRES la publication GitHub Releases : la
REM release doit deja etre en ligne (exe joint) au moment ou le message
REM Discord annonce la nouvelle version, plutot que d'annoncer une
REM sortie encore en cours de publication.
echo.
echo Notification Discord...
powershell -NoProfile -ExecutionPolicy Bypass -File "notify_discord.ps1" -Version "%APPVER%" -NotesFile "%NOTES_FILE%"

echo.
echo ============================================================
echo  Termine !
echo  Executable : dist\NovaVox\NovaVox.exe
echo  (le modele Vosk et le moteur Piper ne sont PAS inclus -- l'appli
echo   propose de les telecharger automatiquement depuis Reglages
echo   au premier lancement)
echo.
echo  Pour activer la notification Discord : cree discord_webhook.txt
echo  (URL du webhook, une seule ligne). Ce n'est pas requis pour
echo  generer l'installateur lui-meme.
echo ============================================================
pause
