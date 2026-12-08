@echo off
setlocal
rem WinClear AI - compila e executa os testes disponiveis (Windows 10/11).
cd /d "%~dp0.."
where dotnet >nul 2>nul || (echo [ERRO] .NET SDK 8 ou superior nao encontrado. Instale: https://dotnet.microsoft.com/download & exit /b 1)
echo === Restaurando e compilando ===
dotnet build desktop\WinClear.AI.sln -c Release || (echo [ERRO] Falha na compilacao & exit /b 1)
echo === Testes C# (xUnit) ===
dotnet test tests\desktop\WinClear.Tests.csproj -c Release --no-build || echo [AVISO] Ha testes C# com falha.
where node >nul 2>nul && (echo === Testes da interface ===& node --test tests\interface\interface.test.mjs) || echo [AVISO] Node.js nao encontrado: testes da interface ignorados.
powershell -NoProfile -Command "if (Get-Module -ListAvailable Pester) { Invoke-Pester .\tests\engine -Output Detailed } else { Write-Host '[AVISO] Pester nao instalado: testes do motor ignorados (Install-Module Pester -Scope CurrentUser)' }"
echo.
echo Concluido. Para gerar a distribuicao execute installer\publish.bat
