@echo off
rem Builds ScreenBooster.exe and zips it for a GitHub release: ScreenBooster-1.0.zip
cd /d "%~dp0"
call build.bat nopause
if not exist ScreenBooster.exe exit /b 1
powershell -NoProfile -Command "Compress-Archive -Force -Path ScreenBooster.exe,README.md -DestinationPath ScreenBooster-1.0.zip"
echo Created ScreenBooster-1.0.zip
pause
