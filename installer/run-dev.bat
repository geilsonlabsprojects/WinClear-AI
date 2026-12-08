@echo off
cd /d "%~dp0.."
dotnet run --project desktop\WinClear.AI\WinClear.AI.csproj -c Debug
