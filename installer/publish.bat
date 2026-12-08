@echo off
setlocal
rem Gera dist\WinClear-AI (aplicativo pronto para copiar) e dist\WinClear-AI-win-x64.zip
cd /d "%~dp0.."
where dotnet >nul 2>nul || (echo [ERRO] .NET SDK 8 ou superior nao encontrado. & exit /b 1)
if exist dist rmdir /s /q dist
dotnet publish desktop\WinClear.AI\WinClear.AI.csproj -c Release -r win-x64 --self-contained false -o dist\WinClear-AI || (echo [ERRO] Falha na publicacao & exit /b 1)
powershell -NoProfile -Command "Compress-Archive -Path 'dist\WinClear-AI\*' -DestinationPath 'dist\WinClear-AI-win-x64.zip' -Force"
echo.
echo Pronto: dist\WinClear-AI\WinClear.AI.exe
echo Requisitos na maquina de destino: Windows 10/11, .NET 8 Desktop Runtime e WebView2 Runtime.
