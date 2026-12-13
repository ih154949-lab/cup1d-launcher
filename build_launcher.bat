@echo off
cd /d "%~dp0"
echo Build started %date% %time% > build.log
where dotnet >> build.log 2>&1
dotnet --version >> build.log 2>&1
rem Close any copy of the launcher that is running from the build folder (it locks the file).
taskkill /im "cup1d.exe" /f >nul 2>&1
taskkill /im "cup1d Launcher.exe" /f >nul 2>&1
timeout /t 1 /nobreak >nul
echo === self-contained single file === >> build.log
dotnet publish cup1d.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:UpdateRepo=ih154949-lab/cup1d-launcher -o publish >> build.log 2>&1
if errorlevel 1 goto fd
taskkill /im "cup1d Launcher.exe" /f >nul 2>&1
timeout /t 1 /nobreak >nul
set "DEST=%LOCALAPPDATA%\Programs\cup1d Launcher"
if not exist "%DEST%" mkdir "%DEST%"
copy /y "publish\cup1d.exe" "%DEST%\cup1d Launcher.exe" >> build.log 2>&1
if errorlevel 1 echo COPY FAILED >> build.log
rem The Desktop gets a shortcut instead of the exe itself.
if exist "%USERPROFILE%\Desktop\cup1d Launcher.exe" del /f /q "%USERPROFILE%\Desktop\cup1d Launcher.exe"
"%DEST%\cup1d Launcher.exe" --register
echo Installed to %DEST% >> build.log
rem The file to share / upload: the setup.
copy /y "publish\cup1d.exe" "publish\cup1d-Setup-x64.exe" >nul
echo DONE self-contained >> build.log
goto end
:fd
echo === self-contained failed, building framework-dependent === >> build.log
dotnet publish cup1d.csproj -c Release -o publish_fd >> build.log 2>&1
if errorlevel 1 goto failed
xcopy /e /i /y "publish_fd" "%USERPROFILE%\Desktop\cup1d Launcher" >> build.log 2>&1
echo DONE framework-dependent >> build.log
goto end
:failed
echo BUILD FAILED >> build.log
:end
