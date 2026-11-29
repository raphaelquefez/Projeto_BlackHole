@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"

title BlackHole Studio — Launcher

:: Localiza dotnet no PATH ou na instalacao local do usuario
set "DOTNET_CMD=dotnet"
where dotnet >nul 2>nul
if errorlevel 1 (
    if exist "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe" (
        set "DOTNET_CMD=%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe"
    ) else (
        echo [ERRO] .NET 9 SDK nao encontrado no PATH nem em "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe".
        pause
        exit /b 1
    )
)

:: Encerra instancia anterior (inclusive minimizada na bandeja) para evitar erro de arquivo bloqueado no build
tasklist /FI "IMAGENAME eq BlackHole.App.exe" 2>nul | find /I "BlackHole.App.exe" >nul
if not errorlevel 1 (
    echo Encerrando instancia anterior do BlackHole.App...
    taskkill /IM BlackHole.App.exe /F >nul 2>nul
    timeout /t 1 /nobreak >nul
)

echo Iniciando Projeto BlackHole...
"%DOTNET_CMD%" run --project "src\BlackHole.App\BlackHole.App.csproj"

if errorlevel 1 (
    echo.
    echo [ERRO] O aplicativo encerrou com falha. Pressione qualquer tecla para fechar.
    pause
)

endlocal
