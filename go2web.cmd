@echo off
setlocal

set "PROJECT_DIR=%~dp0go2web"
set "EXE_PATH=%PROJECT_DIR%\bin\Debug\net9.0\go2web.exe"

if not exist "%EXE_PATH%" (
    echo go2web executable not found. Building project...
    dotnet build "%PROJECT_DIR%\go2web.csproj" >nul
    if errorlevel 1 (
        echo Build failed.
        exit /b 1
    )
)

"%EXE_PATH%" %*
exit /b %errorlevel%