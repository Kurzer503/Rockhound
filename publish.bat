@echo off
REM ============================================================================
REM Rockhound - publish script
REM Builds a self-contained, single-file win-x64 Release exe, same convention
REM as the rest of the family (ZERO/TCW/Glimpse/TD-GRC-100/Sound Deck).
REM
REM Run this from the Rockhound project folder (double-click it, or run it
REM from a terminal opened there). Output lands in a "Publish" folder right
REM next to Rockhound.csproj.
REM ============================================================================

setlocal
cd /d "%~dp0"

echo Publishing Rockhound (self-contained, single-file, win-x64, Release)...
echo.

dotnet publish Rockhound.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o Publish

if errorlevel 1 (
    echo.
    echo Publish FAILED - see errors above.
    pause
    exit /b 1
)

echo.
echo Done. Rockhound.exe is in:
echo   %~dp0Publish
echo.
echo For GitHub-based auto-update to find it: tag the release to match the
echo version in Rockhound.csproj (e.g. v1.0.0) and attach Rockhound.exe
echo from the Publish folder with that EXACT filename.
echo.
pause
