# WinClear AI - instala pre-requisitos, compila, testa e gera relatorio.
# Uso: installer\instalar.bat   (nao exige administrador; o UAC so aparece se o winget precisar)
$ErrorActionPreference = 'Continue'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8; $OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'; $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$Root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$LogDir = Join-Path $PSScriptRoot 'logs'; New-Item -ItemType Directory -Force -Path $LogDir | Out-Null
$ReportPath = Join-Path $PSScriptRoot 'relatorio-instalacao.txt'
$Steps = New-Object System.Collections.Generic.List[object]
$Notes = New-Object System.Collections.Generic.List[string]
$Start = Get-Date

function Refresh-Path {
    $m = [Environment]::GetEnvironmentVariable('Path', 'Machine'); $u = [Environment]::GetEnvironmentVariable('Path', 'User')
    $local = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
    $env:Path = "$m;$u;$local"; $env:DOTNET_ROOT = $local
}
function Has-Cmd($n) { return [bool](Get-Command $n -ErrorAction SilentlyContinue) }
function Run-Logged([string]$Name, [string]$File, [string[]]$Arguments, [string]$WorkDir = $Root) {
    $log = Join-Path $LogDir ($Name + '.log')
    Push-Location $WorkDir
    try { $out = & $File @Arguments 2>&1 | Out-String; $code = $LASTEXITCODE } finally { Pop-Location }
    Set-Content -Path $log -Value $out -Encoding UTF8
    return @{ code = $code; output = $out; log = $log }
}
function Step([string]$Name, [scriptblock]$Body, [switch]$Optional) {
    Write-Host ("`n>> " + $Name) -ForegroundColor Cyan
    $sw = [Diagnostics.Stopwatch]::StartNew(); $status = 'OK'; $detail = ''
    try { $r = & $Body; if ($r -is [hashtable]) { $status = $r.status; $detail = $r.detail } elseif ($r) { $detail = [string]$r } }
    catch { $status = $(if ($Optional) { 'AVISO' } else { 'FALHA' }); $detail = $_.Exception.Message }
    $sw.Stop()
    $color = switch ($status) { 'OK' { 'Green' } 'AVISO' { 'Yellow' } default { 'Red' } }
    Write-Host ("   [{0}] {1}" -f $status, $detail) -ForegroundColor $color
    $Steps.Add([pscustomobject]@{ Etapa = $Name; Status = $status; Segundos = [int]$sw.Elapsed.TotalSeconds; Detalhe = $detail })
}

Write-Host '=== WinClear AI - instalacao, compilacao e testes ===' -ForegroundColor White
Write-Host "Pasta do projeto: $Root"

# ---------- 1. Sistema ----------
Step 'Verificar Windows e arquitetura' {
    $os = Get-CimInstance Win32_OperatingSystem
    if ([Environment]::OSVersion.Version.Major -lt 10) { throw 'E necessario Windows 10 ou 11.' }
    if (-not [Environment]::Is64BitOperatingSystem) { throw 'E necessario Windows 64 bits.' }
    "$($os.Caption) build $($os.BuildNumber), PowerShell $($PSVersionTable.PSVersion)"
}

# ---------- 2. .NET SDK ----------
function Get-DotnetSdk8 {
    Refresh-Path
    if (-not (Has-Cmd 'dotnet')) { return $null }
    $l = & dotnet --list-sdks 2>$null | Where-Object { $_ -match '^(8|9|10)\.' } | Select-Object -Last 1
    return $l
}
Step '.NET SDK 8+' {
    $have = Get-DotnetSdk8
    if ($have) { return "ja instalado ($have)" }
    $script = Join-Path $env:TEMP 'dotnet-install.ps1'
    Invoke-WebRequest -UseBasicParsing -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile $script
    & powershell -NoProfile -ExecutionPolicy Bypass -File $script -Channel 8.0 -InstallDir (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet') 2>&1 | Out-Null
    $have = Get-DotnetSdk8
    if (-not $have -and (Has-Cmd 'winget')) {
        & winget install --id Microsoft.DotNet.SDK.8 -e --accept-package-agreements --accept-source-agreements 2>&1 | Out-Null
        $have = Get-DotnetSdk8
    }
    if (-not $have) { throw 'Nao foi possivel instalar o .NET SDK. Instale manualmente: https://dotnet.microsoft.com/download/dotnet/8.0' }
    "instalado agora ($have)"
}

# ---------- 3. WebView2 ----------
Step 'WebView2 Runtime' {
    $guid = '{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
    $keys = @("HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\$guid", "HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\$guid", "HKCU:\Software\Microsoft\EdgeUpdate\Clients\$guid")
    foreach ($k in $keys) { $v = (Get-ItemProperty -LiteralPath $k -ErrorAction SilentlyContinue); if ($v -and $v.pv) { return "ja instalado (versao $($v.pv))" } }
    $exe = Join-Path $env:TEMP 'MicrosoftEdgeWebview2Setup.exe'
    Invoke-WebRequest -UseBasicParsing -Uri 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile $exe
    Start-Process -FilePath $exe -ArgumentList '/silent', '/install' -Wait
    foreach ($k in $keys) { $v = (Get-ItemProperty -LiteralPath $k -ErrorAction SilentlyContinue); if ($v -and $v.pv) { return "instalado agora (versao $($v.pv))" } }
    throw 'WebView2 nao foi detectado apos a instalacao. Instale em https://developer.microsoft.com/microsoft-edge/webview2/'
}

# ---------- 4. Node.js (opcional) ----------
Step 'Node.js (testes da interface)' -Optional {
    Refresh-Path
    if (Has-Cmd 'node') { return "ja instalado ($(& node --version))" }
    if (-not (Has-Cmd 'winget')) { throw 'Node.js ausente e winget indisponivel: testes da interface serao ignorados.' }
    & winget install --id OpenJS.NodeJS.LTS -e --accept-package-agreements --accept-source-agreements 2>&1 | Out-Null
    Refresh-Path
    $p = Join-Path $env:ProgramFiles 'nodejs'; if (Test-Path $p) { $env:Path += ";$p" }
    if (Has-Cmd 'node') { return "instalado agora ($(& node --version))" }
    throw 'Nao foi possivel instalar o Node.js: testes da interface serao ignorados.'
} 

# ---------- 5. Pester (opcional) ----------
Step 'Pester 5 (testes do motor)' -Optional {
    $m = Get-Module -ListAvailable Pester | Where-Object { $_.Version.Major -ge 5 } | Select-Object -First 1
    if ($m) { return "ja instalado ($($m.Version))" }
    Install-PackageProvider -Name NuGet -MinimumVersion 2.8.5.201 -Scope CurrentUser -Force | Out-Null
    Install-Module Pester -MinimumVersion 5.0 -Scope CurrentUser -Force -SkipPublisherCheck -AllowClobber
    $m = Get-Module -ListAvailable Pester | Where-Object { $_.Version.Major -ge 5 } | Select-Object -First 1
    if (-not $m) { throw 'Pester 5 nao instalado.' }
    "instalado agora ($($m.Version))"
}

# ---------- 6. Sintaxe dos scripts PowerShell ----------
Step 'Sintaxe dos scripts PowerShell do motor' {
    $bad = @(); $n = 0
    foreach ($f in Get-ChildItem -Path (Join-Path $Root 'engine') -Recurse -Filter *.ps1) {
        $n++; $t = $null; $e = $null
        [void][System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$t, [ref]$e)
        foreach ($x in $e) { $bad += ("{0}:{1} {2}" -f $f.Name, $x.Extent.StartLineNumber, $x.Message) }
    }
    if ($bad.Count) { return @{ status = 'FALHA'; detail = ($bad -join ' | ') } }
    "$n scripts sem erros de sintaxe"
}

# ---------- 7a. NuGet ----------
Step 'Acesso ao NuGet (download de pacotes)' {
    Refresh-Path
    $src = (& dotnet nuget list source 2>&1 | Out-String).Trim() -replace '\s+', ' '
    try { $r = Invoke-WebRequest -UseBasicParsing -Uri 'https://api.nuget.org/v3/index.json' -TimeoutSec 25; "api.nuget.org acessivel (HTTP $($r.StatusCode)). Fontes do .NET: $src" }
    catch { throw "sem acesso a api.nuget.org: $($_.Exception.Message). Verifique internet, proxy, VPN ou antivirus/firewall. Fontes do .NET: $src" }
}

# ---------- 7. Compilar ----------
$buildOk = $false
Step 'Compilar solucao (Release)' {
    Refresh-Path
    $r = Run-Logged 'build' 'dotnet' @('build', 'desktop\WinClear.AI.sln', '-c', 'Release', '-nologo', '-v', 'minimal')
    if ($r.code -ne 0) {
        $errs = ($r.output -split "`r?`n" | Where-Object { $_ -match ' error ' } | Select-Object -Unique -First 12) -join "`n      "
        $Notes.Add("ERROS DE COMPILACAO (log completo: $($r.log)):`n      $errs")
        if ($r.output -match 'NU1100|NU1101|NU1301') { $Notes.Add("DICA: erros NU11xx/NU1301 = o .NET nao conseguiu baixar pacotes (ver etapa 'Acesso ao NuGet'). Com internet liberada, rode instalar.bat de novo. Se estiver em rede corporativa, configure o proxy ou libere api.nuget.org.") }
        throw "a compilacao falhou (codigo $($r.code))"
    }
    $script:buildOk = $true
    $w = ([regex]::Match($r.output, '(\d+) Warn')).Groups[1].Value
    "compilado com sucesso ($w avisos). Log: build.log"
}

# ---------- 8. Testes ----------
Step 'Testes C# (xUnit)' {
    if (-not $buildOk) { return @{ status = 'AVISO'; detail = 'ignorado: a compilacao falhou' } }
    $r = Run-Logged 'teste-csharp' 'dotnet' @('test', 'tests\desktop\WinClear.Tests.csproj', '-c', 'Release', '--nologo', '-v', 'minimal')
    $sum = ($r.output -split "`r?`n" | Where-Object { $_ -match 'Failed|Passed|Aprovad|Falh|Total|Skipped' } | Select-Object -Last 3) -join ' / '
    if ($r.code -ne 0) {
        $f = ($r.output -split "`r?`n" | Where-Object { $_ -match '^\s*(Failed|Falha)\s' } | Select-Object -First 15) -join "`n      "
        if ($f) { $Notes.Add("TESTES C# QUE FALHARAM (log: $($r.log)):`n      $f") }
        return @{ status = 'FALHA'; detail = $sum }
    }
    $sum
}
Step 'Testes da interface (Node)' -Optional {
    Refresh-Path
    if (-not (Has-Cmd 'node')) { throw 'Node.js nao disponivel (ignorado).' }
    $r = Run-Logged 'teste-interface' 'node' @('--test', '--test-reporter=tap', 'tests\interface\interface.test.mjs')
    $pass = ([regex]::Match($r.output, '(?m)^#\s*pass (\d+)')).Groups[1].Value; $fail = ([regex]::Match($r.output, '(?m)^#\s*fail (\d+)')).Groups[1].Value
    if ($r.code -ne 0 -or -not $pass) {
        $f = ($r.output -split "`r?`n" | Where-Object { $_ -match '^\s*not ok|error:|Error' } | Select-Object -First 8) -join "`n      "
        $Notes.Add("TESTES DA INTERFACE (log: $($r.log)):`n      $f")
        return @{ status = 'FALHA'; detail = "passaram=$pass falharam=$fail codigo=$($r.code)" }
    }
    "$pass passaram, $fail falharam"
}
Step 'Testes do motor PowerShell (Pester)' -Optional {
    Import-Module Pester -MinimumVersion 5.0 -ErrorAction Stop
    $cfg = New-PesterConfiguration; $cfg.Run.Path = (Join-Path $Root 'tests\engine'); $cfg.Run.PassThru = $true; $cfg.Output.Verbosity = 'None'
    $r = Invoke-Pester -Configuration $cfg
    $det = "$($r.PassedCount) passaram, $($r.FailedCount) falharam, $($r.SkippedCount) ignorados"
    if ($r.FailedCount -gt 0) {
        $f = ($r.Failed | ForEach-Object { "$($_.ExpandedPath): $($_.ErrorRecord.Exception.Message)" } | Select-Object -First 15) -join "`n      "
        $Notes.Add("TESTES PESTER QUE FALHARAM:`n      $f")
        return @{ status = 'FALHA'; detail = $det }
    }
    $det
}

# ---------- 9. Motor real (somente leitura) ----------
Step 'Motor PowerShell em execucao real (somente leitura)' {
    $res = @()
    foreach ($t in @(@('System-Information.ps1', @()), @('Analyze-Applications.ps1', @()), @('Manage-Startup.ps1', @('-Action', 'List')), @('Analyze-TemporaryFiles.ps1', @()))) {
        $out = & powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $Root ('engine\' + $t[0])) @($t[1]) 2>$null | Out-String
        try { $j = $out | ConvertFrom-Json; $res += ("{0}={1}" -f $t[0], $(if ($j.ok) { 'ok' } else { 'ERRO: ' + $j.error.message })) } catch { $res += ("{0}=saida invalida" -f $t[0]) }
    }
    $d = $res -join '; '
    if ($d -match 'ERRO|invalida') { return @{ status = 'FALHA'; detail = $d } }
    $d
}

# ---------- 10. Publicar ----------
Step 'Gerar versao executavel (publish)' {
    if (-not $buildOk) { return @{ status = 'AVISO'; detail = 'ignorado: a compilacao falhou' } }
    $dist = Join-Path $Root 'dist\WinClear-AI'
    $r = Run-Logged 'publish' 'dotnet' @('publish', 'desktop\WinClear.AI\WinClear.AI.csproj', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'false', '-o', $dist, '-nologo', '-v', 'minimal')
    if ($r.code -ne 0) { throw "publish falhou (ver publish.log)" }
    $exe = Join-Path $dist 'WinClear.AI.exe'
    if (-not (Test-Path $exe)) { throw 'WinClear.AI.exe nao foi gerado.' }
    foreach ($need in @('interface\index.html', 'engine\Clean-TemporaryFiles.ps1', 'engine\lib\Common.ps1')) { if (-not (Test-Path (Join-Path $dist $need))) { throw "arquivo ausente na publicacao: $need" } }
    "gerado: $exe"
}

# ---------- Relatorio ----------
$fail = @($Steps | Where-Object { $_.Status -eq 'FALHA' }).Count; $warn = @($Steps | Where-Object { $_.Status -eq 'AVISO' }).Count
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('RELATORIO - WinClear AI')
[void]$sb.AppendLine("Data: $(Get-Date -Format 'dd/MM/yyyy HH:mm')  |  Duracao: $([int]((Get-Date) - $Start).TotalSeconds) s  |  Computador: $env:COMPUTERNAME")
[void]$sb.AppendLine(('=' * 72))
foreach ($s in $Steps) { [void]$sb.AppendLine(("[{0,-5}] {1} ({2}s)`n        {3}" -f $s.Status, $s.Etapa, $s.Segundos, $s.Detalhe)) }
[void]$sb.AppendLine(('=' * 72))
foreach ($n in $Notes) { [void]$sb.AppendLine($n); [void]$sb.AppendLine('') }
$verdict = if ($fail -eq 0 -and $warn -eq 0) { 'TUDO CERTO.' } elseif ($fail -eq 0) { "CONCLUIDO COM $warn AVISO(S) (itens opcionais)." } else { "$fail ETAPA(S) FALHARAM. Envie este relatorio (e os arquivos da pasta installer\logs) para correcao." }
[void]$sb.AppendLine("RESULTADO: $verdict")
if ($fail -eq 0) { [void]$sb.AppendLine("Para abrir o aplicativo: $Root\dist\WinClear-AI\WinClear.AI.exe") }
Set-Content -Path $ReportPath -Value $sb.ToString() -Encoding UTF8
Write-Host "`n$($sb.ToString())"
Write-Host "Relatorio salvo em: $ReportPath" -ForegroundColor Cyan
try { Start-Process notepad.exe $ReportPath } catch { }
if ($fail -eq 0) { $exe = Join-Path $Root 'dist\WinClear-AI\WinClear.AI.exe'; if (Test-Path $exe) { $a = Read-Host 'Abrir o WinClear AI agora? (S/N)'; if ($a -match '^[sSyY]') { Start-Process $exe } } }
exit $fail
