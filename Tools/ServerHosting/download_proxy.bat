@echo off
rem Starts or stops what sits in front of the game server's HTTP port:
rem   nginx            rate limits client downloads (nginx.conf)
rem   cdn_redirect.py  routes large ACZ downloads to a full CDN ZIP on reconnect (cdn_redirect.ini)
rem The game server must run with --cvar status.bind=127.0.0.1:%STATUS_PORT% while nginx takes the public TCP
rem port; both ports are also written in nginx.conf. Usage:
rem   download_proxy.bat          ask the settings (Enter keeps the saved answer), then start
rem   download_proxy.bat start    start with the saved answers; update_and_run_server.bat does this
rem   download_proxy.bat stop     stop
rem   download_proxy.bat gui      open the settings window
rem The answers are saved in download_proxy.local.cmd next to this file. The questions are asked by
rem setup_download_proxy.py; this file stays plain ASCII so it reads the same on any Windows language.

setlocal
set "HERE=%~dp0"
set "SAVED=%HERE%download_proxy.local.cmd"
if exist "%SAVED%" call "%SAVED%"
if not defined STATUS_PORT set STATUS_PORT=1214
if not defined PORT set PORT=1212
if not defined ROUTER_PORT set ROUTER_PORT=1219
if not defined DOWNLOAD_RATE set DOWNLOAD_RATE=512
if not defined DOWNLOAD_CONNECTIONS set DOWNLOAD_CONNECTIONS=4
if not defined PYTHON set PYTHON=python
set "PYTHON=%PYTHON:"=%"
if not defined CDN set CDN=y

if /i "%~1"=="stop" goto stop_command
if /i "%~1"=="gui" (
    call "%HERE%cdn_manager.bat"
    exit /b
)
call :find_python
set PAUSE_AT_END=
if /i "%~1"=="start" goto start

rem ---- No argument: ask, then start -------------------------------------
set PAUSE_AT_END=1
if not defined HAVE_PYTHON goto ask_without_python
"%PYTHON%" "%HERE%setup_download_proxy.py" --python "%PYTHON%"
if errorlevel 1 goto fail
rem Reload what was just saved.
set "NGINX_DIR="
set "CDN="
call "%SAVED%"
set "PYTHON=%PYTHON:"=%"
goto start

:ask_without_python
echo Python was not found ("%PYTHON%", nor the py launcher). The CDN redirect needs it, so only the download
echo rate limits will run this time. Install Python 3 from python.org, then run this again.
set TRIES=0
:ask_nginx
set /a TRIES+=1
if %TRIES% gtr 3 goto fail
set "ANSWER="
set /p "ANSWER=Folder holding nginx.exe [%NGINX_DIR%]: "
if defined ANSWER set "NGINX_DIR=%ANSWER:"=%"
if not exist "%NGINX_DIR%\nginx.exe" (
    echo   No nginx.exe in that folder.
    goto ask_nginx
)
rem CDN keeps its saved answer: it runs again once Python is installed.
> "%SAVED%" (
    echo rem Saved by download_proxy.bat: its answers. Run it without arguments to change them.
    echo if not defined NGINX_DIR set "NGINX_DIR=%NGINX_DIR%"
    echo if not defined PYTHON set "PYTHON=%PYTHON%"
    echo if not defined CDN set "CDN=%CDN%"
)

rem ---- Start ------------------------------------------------------------
:start
if not defined NGINX_DIR (
    echo Run %~nx0 without arguments once to set it up.
    goto fail
)
if not exist "%NGINX_DIR%\nginx.exe" (
    echo nginx.exe not found in %NGINX_DIR%
    goto fail
)
set "NGINX_CONF=%HERE%nginx.conf"
if defined HAVE_PYTHON (
    "%PYTHON%" "%HERE%setup_download_proxy.py" --render-nginx || goto fail
    set "NGINX_CONF=%HERE%nginx.local.conf"
)
call :stop

rem The build may have changed since the last run; clear the published CDN metadata until the ZIP is ready.
> "%HERE%cdn_build.json" echo {}
if not exist "%HERE%cn_ip_ranges.conf" type nul > "%HERE%cn_ip_ranges.conf"

echo Starting nginx: download rate limits.
start "nginx" /d "%NGINX_DIR%" "%NGINX_DIR%\nginx.exe" -p "%NGINX_DIR%" -c "%NGINX_CONF%"

if not defined HAVE_PYTHON (
    echo CDN redirect not started: Python was not found. Install Python 3, then run %~nx0 without arguments.
    goto end
)
set "ORIGIN_ONLY="
if /i "%CDN%"=="n" set "ORIGIN_ONLY=--origin-only"
if not exist "%HERE%cdn_redirect.ini" (
    set "ORIGIN_ONLY=--origin-only"
)
start "cdn_redirect" /min "%PYTHON%" "%HERE%cdn_redirect.py" --server http://127.0.0.1:%STATUS_PORT% --listen 127.0.0.1:%ROUTER_PORT% --log "%HERE%cdn_redirect.log" --fixed-rate %DOWNLOAD_RATE% --max-connections %DOWNLOAD_CONNECTIONS% %ORIGIN_ONLY%
if defined ORIGIN_ONLY (
    echo CDN redirect off: the live bandwidth limiter serves downloads from the game server.
    goto end
)
rem The mainland address list picks each player's CDN. Refresh it in the background when it is missing or over
rem 30 days old; nginx reloads it when done, and a failed download keeps the old list.
start "cdn_ip_update" /min cmd /c ""%PYTHON%" -u "%HERE%update_cn_ip_ranges.py" --if-older-than 30 --nginx-exe "%NGINX_DIR%\nginx.exe" --nginx-conf "%NGINX_CONF%" > "%HERE%cn_ip_update.log" 2>&1"
echo Starting the CDN redirect. It turns on once the game server is up and the current build is uploaded;
echo upload progress shows in the cdn_prepare window, and each step in %HERE%cdn_prepare.log
start "cdn_prepare" "%PYTHON%" -u "%HERE%prepare_cdn_first_download.py" --wait --hold --log "%HERE%cdn_prepare.log" --server http://127.0.0.1:%STATUS_PORT%
goto end

:find_python
rem Use the saved Python, else the py launcher, which the python.org installer always puts in the Windows
rem folder; "python" alone may be missing from PATH or be the Microsoft Store placeholder.
set HAVE_PYTHON=
"%PYTHON%" --version >nul 2>&1
if not errorlevel 1 (
    set HAVE_PYTHON=1
    exit /b 0
)
py -3 --version >nul 2>&1
if errorlevel 1 exit /b 0
for /f "delims=" %%P in ('py -3 -c "import sys; print(sys.executable)"') do set "PYTHON=%%P"
set HAVE_PYTHON=1
exit /b 0

:stop_command
call :stop
echo Download proxy stopped.
goto end

:stop
rem nginx started by hand has no pid file for -s quit, so this stops every nginx.exe on the machine.
taskkill /f /im nginx.exe >nul 2>&1
taskkill /fi "WINDOWTITLE eq cdn_redirect*" >nul 2>&1
taskkill /fi "WINDOWTITLE eq cdn_prepare*" >nul 2>&1
taskkill /fi "WINDOWTITLE eq cdn_ip_update*" >nul 2>&1
exit /b 0

:fail
if defined PAUSE_AT_END pause
exit /b 1

:end
if defined PAUSE_AT_END pause
exit /b 0
