@echo off
rem Updates the repo, builds the client and server in Release, then runs the server.
rem Put this in the repository root. Usage:
rem   update_and_run_server.bat          update, build and run
rem   update_and_run_server.bat run      run only, skipping update and build
rem   update_and_run_server.bat build    update and build only

setlocal
cd /d "%~dp0"

rem ---- settings ----------------------------------------------------------
set PORT=1212
set DOTNET="C:\Program Files\dotnet\dotnet.exe"
rem Extra server cvars, e.g. --cvar game.lobbyduration=300
set EXTRA=
rem Folder holding nginx.exe, to rate limit client downloads (Tools\ServerHosting\nginx.conf). Leave empty to
rem serve them straight from the server. With nginx, it takes TCP %PORT% and the server's HTTP moves to
rem STATUS_PORT; both ports are also written in nginx.conf, so change them there too.
set NGINX_DIR=
set STATUS_PORT=1214
rem ------------------------------------------------------------------------

if /i "%~1"=="run" goto run

echo [1/4] git pull
git pull || goto fail

echo [2/4] Submodules
git submodule update --init --recursive || goto fail

echo [3/4] Building the client (Release)
%DOTNET% build Content.Client -c Release || goto fail

echo [4/4] Building the server (Release)
%DOTNET% build Content.Server -c Release || goto fail

if /i "%~1"=="build" (
    echo Build finished.
    goto end
)

:run
set STATUS_BIND=*:%PORT%
if defined NGINX_DIR (
    if not exist "%NGINX_DIR%\nginx.exe" (
        echo nginx.exe not found in %NGINX_DIR%
        goto fail
    )
    set STATUS_BIND=127.0.0.1:%STATUS_PORT%
    echo Starting nginx on TCP %PORT% ...
    "%NGINX_DIR%\nginx.exe" -p "%NGINX_DIR%" -s quit >nul 2>&1
    start "nginx" /d "%NGINX_DIR%" "%NGINX_DIR%\nginx.exe" -p "%NGINX_DIR%" -c "%~dp0Tools\ServerHosting\nginx.conf"
)

echo Starting the server on port %PORT% ...
cd /d "%~dp0bin\Content.Server"
rem loginlocal=false: behind a tunnel every player looks local and would get host admin.
Content.Server.exe --cvar net.port=%PORT% --cvar status.bind=%STATUS_BIND% --cvar console.loginlocal=false %EXTRA%
echo The server has stopped.
if defined NGINX_DIR "%NGINX_DIR%\nginx.exe" -p "%NGINX_DIR%" -s quit
goto end

:fail
echo.
echo Failed. See the errors above.
pause
exit /b 1

:end
pause
endlocal
