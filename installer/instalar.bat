@echo off
rem WinClear AI - instala pre-requisitos, compila, testa e gera relatorio (installer\relatorio-instalacao.txt)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-And-Test.ps1"
echo.
pause
