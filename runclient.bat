@echo off
REM CMU14: Start the engine directly so XAML sees only one copy of Content.Client.
REM CMU14: dotnet run --project Content.Client --configuration Tools
setlocal
pushd "%~dp0" || exit /b 1

dotnet build Content.Client --configuration Tools && (
    dotnet "RobustToolbox\bin\Client\Robust.Client.dll" --mount-dir "%~dp0Content.CMU\Resources" %*
)

set "result=%errorlevel%"
popd
pause
exit /b %result%
