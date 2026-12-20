@echo off
rem Builds ScreenBooster.exe with the EZ icon. Double-click this file, or run it from this folder.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /target:winexe /r:System.Security.dll /win32icon:EZGG.ico /resource:EZGG.png,ScreenBooster.EZGG.png /resource:EZGG.ico,ScreenBooster.EZGG.ico /out:ScreenBooster.exe *.cs
if errorlevel 1 (echo Build failed. & exit /b 1)
echo Built ScreenBooster.exe
if "%1"=="" pause
