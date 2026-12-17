@echo off
rem Starts or stops what sits in front of the game server's HTTP port:
rem   nginx            rate limits client downloads (nginx.conf)
rem   cdn_redirect.py  sends new players' first download to a CDN, only once cdn_redirect.ini exists
rem                    (copy cdn_redirect.example.ini)
rem The game server must run with --cvar status.bind=127.0.0.1:%STATUS_PORT% while nginx takes the public TCP
rem port; both ports are also written in nginx.conf. update_and_run_server.bat calls this itself when its
rem NGINX_DIR is set. Usage:
rem   download_proxy.bat          start, restarting anything already running
rem   download_proxy.bat stop     stop

setlocal
rem ---- settings: update_and_run_server.bat passes its own ----------------
if not defined NGINX_DIR set NGINX_DIR=
if not defined STATUS_PORT set STATUS_PORT=1214
if not defined PYTHON set PYTHON=python
rem ------------------------------------------------------------------------
set "HERE=%~dp0"

if /i "%~1"=="stop" (
    call :stop
    echo Download proxy stopped.
    exit /b 0
)
rem Run by double-click: keep the window open at the end.
set PAUSE_AT_END=
if "%~1"=="" set PAUSE_AT_END=1

if not defined NGINX_DIR (
    echo Set NGINX_DIR at the top of %~nx0 to the folder holding nginx.exe.
    goto fail
)
if not exist "%NGINX_DIR%\nginx.exe" (
    echo nginx.exe not found in %NGINX_DIR%
    goto fail
)
call :stop

rem The build may have changed since the last run, so the CDN redirect starts off until
rem prepare_cdn_first_download.py has the current build uploaded. nginx needs both files to exist.
> "%HERE%cdn_first_download.conf" (
    echo # Redirects nothing until prepare_cdn_first_download.py runs.
    echo map "$request_method $uri $content_length" $cdn_first_download { default ""; }
)
if not exist "%HERE%cn_ip_ranges.conf" type nul > "%HERE%cn_ip_ranges.conf"

echo Starting nginx: download rate limits.
start "nginx" /d "%NGINX_DIR%" "%NGINX_DIR%\nginx.exe" -p "%NGINX_DIR%" -c "%HERE%nginx.conf"

if not exist "%HERE%cdn_redirect.ini" (
    echo No cdn_redirect.ini: rate limits only, every download comes from the game server.
    goto end
)
echo Starting the CDN redirect. It turns on once the game server is up and the current build is uploaded;
echo progress is in %HERE%cdn_prepare.log
start "cdn_redirect" /min %PYTHON% "%HERE%cdn_redirect.py"
start "cdn_prepare" /min cmd /c "%PYTHON% "%HERE%prepare_cdn_first_download.py" --wait --server http://127.0.0.1:%STATUS_PORT% --nginx-exe "%NGINX_DIR%\nginx.exe" > "%HERE%cdn_prepare.log" 2>&1"
goto end

:stop
rem nginx started by hand has no pid file for -s quit, so this stops every nginx.exe on the machine.
taskkill /f /im nginx.exe >nul 2>&1
taskkill /fi "WINDOWTITLE eq cdn_redirect*" >nul 2>&1
taskkill /fi "WINDOWTITLE eq cdn_prepare*" >nul 2>&1
exit /b 0

:fail
if defined PAUSE_AT_END pause
exit /b 1

:end
if defined PAUSE_AT_END pause
exit /b 0
