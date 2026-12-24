@echo off
rem Tests, builds and copies both finished programs to app, then starts Duskbar again
cd /d "%~dp0"
dotnet test tests\Cleaner.Tests -c Release || exit /b 1
dotnet test tests\Duskbar.Tests -c Release || exit /b 1
dotnet build src\Cleaner -c Release || exit /b 1
dotnet build src\Duskbar -c Release || exit /b 1
if not exist "%~dp0app" mkdir "%~dp0app"
if exist "%~dp0app\Duskbar.exe" "%~dp0app\Duskbar.exe" --quit
timeout /t 2 /nobreak >nul
copy /y "%TEMP%\Duskbar-build\bin\Cleaner\release\DuskbarCleaner.exe" "%~dp0app\DuskbarCleaner.exe" || exit /b 1
copy /y "%TEMP%\Duskbar-build\bin\Duskbar\release\Duskbar.exe" "%~dp0app\Duskbar.exe" || exit /b 1
start "" "%~dp0app\Duskbar.exe"
