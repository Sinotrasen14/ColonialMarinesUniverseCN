@echo off
setlocal
if exist "%~dp0download_proxy.local.cmd" call "%~dp0download_proxy.local.cmd"
if not defined PYTHON set "PYTHON=python"
"%PYTHON%" "%~dp0cdn_manager.py"
if errorlevel 1 (
    py -3 "%~dp0cdn_manager.py"
    if errorlevel 1 pause
)
