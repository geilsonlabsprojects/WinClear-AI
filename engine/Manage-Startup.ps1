param([ValidateSet('List', 'Disable', 'Enable')][string]$Action = 'List', [string]$Id = '')
. "$PSScriptRoot\lib\Common.ps1"
$cv = 'Software\Microsoft\Windows\CurrentVersion'
$sources = @{
    'HKCU-Run'    = @{ run = "Registry::HKEY_CURRENT_USER\$cv\Run";                          appr = "Registry::HKEY_CURRENT_USER\$cv\Explorer\StartupApproved\Run";           kind = 'reg'; admin = $false; label = 'Registro (usuário atual)' }
    'HKLM-Run'    = @{ run = "Registry::HKEY_LOCAL_MACHINE\$cv\Run";                         appr = "Registry::HKEY_LOCAL_MACHINE\$cv\Explorer\StartupApproved\Run";          kind = 'reg'; admin = $true;  label = 'Registro (todos os usuários)' }
    'HKLM-Run32'  = @{ run = "Registry::HKEY_LOCAL_MACHINE\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"; appr = "Registry::HKEY_LOCAL_MACHINE\$cv\Explorer\StartupApproved\Run32"; kind = 'reg'; admin = $true; label = 'Registro 32 bits (todos os usuários)' }
    'HKCU-Folder' = @{ run = [Environment]::GetFolderPath('Startup');                         appr = "Registry::HKEY_CURRENT_USER\$cv\Explorer\StartupApproved\StartupFolder";  kind = 'folder'; admin = $false; label = 'Pasta Inicializar (usuário atual)' }
    'HKLM-Folder' = @{ run = [Environment]::GetFolderPath('CommonStartup');                   appr = "Registry::HKEY_LOCAL_MACHINE\$cv\Explorer\StartupApproved\StartupFolder"; kind = 'folder'; admin = $true;  label = 'Pasta Inicializar (todos os usuários)' }
}
# Itens ligados à segurança ou à entrada de texto do Windows nunca podem ser alterados por este aplicativo.
$protectedPattern = '(?i)SecurityHealth|Defender|Windows Security|SecurityCenter|ctfmon|Antimalware|MsMpEng'
function Get-State($appr, [string]$name) {
    try {
        $p = Get-ItemProperty -LiteralPath $appr -Name $name -ErrorAction Stop
        $b = [byte[]]$p.$name
        if ($b.Length -gt 0 -and (($b[0] -band 1) -eq 1)) { return 'Desabilitado' }
    } catch { }
    return 'Habilitado'
}
function Get-Description([string]$command) {
    try {
        $exe = $null
        if ($command -match '^\s*"([^"]+)"') { $exe = $Matches[1] } elseif ($command -match '^\s*(\S+\.exe)') { $exe = $Matches[1] }
        if ($exe -and (Test-Path -LiteralPath $exe)) { $d = (Get-Item -LiteralPath $exe).VersionInfo.FileDescription; if ($d) { return $d } }
    } catch { }
    return $null
}
try {
    if ($Action -eq 'List') {
        $items = @()
        foreach ($sid in $sources.Keys) {
            $s = $sources[$sid]
            if ($s.kind -eq 'reg') {
                if (-not (Test-Path -LiteralPath $s.run)) { continue }
                $props = Get-ItemProperty -LiteralPath $s.run
                foreach ($p in $props.PSObject.Properties) {
                    if (@('PSPath','PSParentPath','PSChildName','PSDrive','PSProvider') -contains $p.Name) { continue }
                    $cmd = [string]$p.Value
                    $items += @{ id = "$sid|$($p.Name)"; name = $p.Name; command = $cmd; source = $sid; location = $s.label; state = (Get-State $s.appr $p.Name)
                                 protected = [bool]($p.Name -match $protectedPattern -or $cmd -match $protectedPattern); requiresAdmin = $s.admin; description = (Get-Description $cmd) }
                }
            } else {
                if (-not $s.run -or -not (Test-Path -LiteralPath $s.run)) { continue }
                foreach ($f in (Get-ChildItem -LiteralPath $s.run -File -Force -ErrorAction SilentlyContinue)) {
                    if ($f.Name -ieq 'desktop.ini') { continue }
                    $items += @{ id = "$sid|$($f.Name)"; name = $f.BaseName; command = $f.FullName; source = $sid; location = $s.label; state = (Get-State $s.appr $f.Name)
                                 protected = [bool]($f.Name -match $protectedPattern); requiresAdmin = $s.admin; description = $null }
                }
            }
        }
        Write-Result @{ ok = $true; scannedAt = (Get-Date).ToUniversalTime().ToString('o'); items = @($items | Sort-Object { $_.name.ToLowerInvariant() }); isAdmin = (Test-IsAdmin) }
        exit 0
    }
    # Disable / Enable (reversível: apenas alterna o valor StartupApproved, o mesmo usado pelo Gerenciador de Tarefas)
    $parts = $Id -split '\|', 2
    if ($parts.Count -ne 2 -or -not $sources.ContainsKey($parts[0]) -or [string]::IsNullOrWhiteSpace($parts[1]) -or $parts[1] -match '[\\/:*?"<>|]') { Write-Fail 'INVALID_ARGUMENT' 'Identificador de item de inicialização inválido.' }
    $s = $sources[$parts[0]]; $name = $parts[1]
    if ($name -match $protectedPattern) { Write-Fail 'PROTECTED_ITEM' 'Este item é essencial para a segurança do Windows e não pode ser alterado.' }
    if ($s.admin -and -not (Test-IsAdmin)) { Write-Fail 'ACCESS_DENIED' 'Alterar este item exige executar o aplicativo como administrador.' }
    $exists = $false
    if ($s.kind -eq 'reg') { $exists = [bool](Get-ItemProperty -LiteralPath $s.run -Name $name -ErrorAction SilentlyContinue) }
    else { $exists = Test-Path -LiteralPath (Join-Path $s.run $name) -PathType Leaf }
    if (-not $exists) { Write-Fail 'NOT_FOUND' 'Item de inicialização não encontrado.' }
    if (-not (Test-Path -LiteralPath $s.appr)) { New-Item -Path $s.appr -Force | Out-Null }
    $data = New-Object byte[] 12
    $data[0] = $(if ($Action -eq 'Disable') { 3 } else { 2 })
    New-ItemProperty -LiteralPath $s.appr -Name $name -PropertyType Binary -Value $data -Force | Out-Null
    Write-Result @{ ok = $true; id = $Id; state = $(if ($Action -eq 'Disable') { 'Desabilitado' } else { 'Habilitado' }) }
} catch { Write-Fail 'STARTUP_FAILED' $_.Exception.Message }
