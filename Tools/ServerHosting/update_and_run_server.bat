@echo off
rem Updates the repo, builds the client and server in Release, then runs the server.
rem Keep this in Tools\ServerHosting; it works on the repository two folders up. Usage:
rem   update_and_run_server.bat          update, build and run
rem   update_and_run_server.bat run      run only, skipping update and build
rem   update_and_run_server.bat build    update and build only

setlocal
set "HOSTING=%~dp0"
for %%R in ("%~dp0..\..") do set "ROOT=%%~fR"
cd /d "%ROOT%" || goto fail

rem ---- settings ----------------------------------------------------------
set DOTNET="C:\Program Files\dotnet\dotnet.exe"
rem Extra server cvars, e.g. --cvar game.lobbyduration=300
set EXTRA=
rem Download rate limits and the first-download CDN redirect: set them up once by running
rem download_proxy.bat next to this file, which saves its answers; this file then starts it too.
rem nginx takes TCP %PORT% and the server's HTTP moves to STATUS_PORT; both ports are also written in
rem the generated nginx configuration. Without it, downloads come straight from the server.
rem ------------------------------------------------------------------------
if exist "%HOSTING%download_proxy.local.cmd" call "%HOSTING%download_proxy.local.cmd"
if not defined PORT set PORT=1212
if not defined STATUS_PORT set STATUS_PORT=1214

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
set "STATUS_EXTRA="
set STATUS_CAPACITY=64
if not defined DOWNLOAD_CONNECTIONS set DOWNLOAD_CONNECTIONS=4
if defined NGINX_DIR (
    set STATUS_BIND=127.0.0.1:%STATUS_PORT%
    call "%HOSTING%download_proxy.bat" start || goto fail
)
if defined NGINX_DIR (
    rem Leave status/info slots available even when the download proxy increases its live limit.
    set /a STATUS_CAPACITY=DOWNLOAD_CONNECTIONS+4
)
if %STATUS_CAPACITY% lss 64 set STATUS_CAPACITY=64
if defined NGINX_DIR set "STATUS_EXTRA=--cvar status.max_connections=%STATUS_CAPACITY%"

echo Starting the server on port %PORT% ...
cd /d "%ROOT%\bin\Content.Server" || goto fail
rem loginlocal=false: behind a tunnel every player looks local and would get host admin.
Content.Server.exe --cvar net.port=%PORT% --cvar status.bind=%STATUS_BIND% --cvar console.loginlocal=false %STATUS_EXTRA% %EXTRA%
echo The server has stopped.
if defined NGINX_DIR call "%HOSTING%download_proxy.bat" stop
goto end

:fail
echo.
echo Failed. See the errors above.
pause
exit /b 1

:end
pause
endlocal
