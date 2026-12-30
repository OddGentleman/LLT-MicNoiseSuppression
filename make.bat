@echo off
rem Builds the Noise Suppression plugin for Lenovo Legion Toolkit.
rem   make.bat           build and deploy to this PC's Legion Toolkit
rem   make.bat package   build and create out\NoiseSuppression-<version>.zip (+ setup.exe if Inno Setup 6 is installed)
setlocal
set "PLUGIN_NAME=NoiseSuppression"
set "PUBLISH_DIR=%PLUGIN_NAME%\bin\Publish"
set "VERSION=1.0.0"

echo Building %PLUGIN_NAME% in Release configuration...
dotnet publish %PLUGIN_NAME%\%PLUGIN_NAME%.csproj -c Release -o %PUBLISH_DIR% > %PLUGIN_NAME%\build.log 2>&1 || (type %PLUGIN_NAME%\build.log & exit /b 1)

if /i "%~1"=="package" goto package

tasklist /FI "IMAGENAME eq Lenovo Legion Toolkit.exe" | findstr /I "Lenovo Legion Toolkit.exe" >nul && (
    echo Lenovo Legion Toolkit is running. Close it ^(tray icon ^> Exit^) and run this again.
    exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "Installer\Install-NoiseSuppression.ps1" -Source "%PUBLISH_DIR%" || exit /b 1
goto cleanup

:package
if not exist out mkdir out
set "STAGE=out\%PLUGIN_NAME%-%VERSION%"
if exist "%STAGE%" rmdir /s /q "%STAGE%"
mkdir "%STAGE%"
copy /y "%PUBLISH_DIR%\%PLUGIN_NAME%.dll" "%STAGE%\" >nul
copy /y "Installer\Install-NoiseSuppression.ps1" "%STAGE%\" >nul
copy /y "Installer\Install.cmd" "%STAGE%\" >nul
copy /y "Installer\Uninstall.cmd" "%STAGE%\" >nul
copy /y "README.md" "%STAGE%\" >nul
powershell -NoProfile -Command "Compress-Archive -Path '%STAGE%\*' -DestinationPath '%STAGE%.zip' -Force" || exit /b 1
echo Created %STAGE%.zip

set "ISCC="
for %%P in ("%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" "%ProgramFiles%\Inno Setup 6\ISCC.exe" "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe") do if exist %%P set "ISCC=%%~P"
if defined ISCC (
    "%ISCC%" /Q /DSourceDir="%CD%\%PUBLISH_DIR%" /DAppVersion=%VERSION% "Installer\NoiseSuppression.iss" || exit /b 1
    echo Created out\NoiseSuppression-Setup-%VERSION%.exe
) else (
    echo Inno Setup 6 not found: skipped setup.exe. The zip's Install.cmd does the same job.
)

:cleanup
rmdir /s /q "%PLUGIN_NAME%\bin" 2>nul
rmdir /s /q "%PLUGIN_NAME%\obj" 2>nul
del /q "%PLUGIN_NAME%\build.log" 2>nul
echo Done.
