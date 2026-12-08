param([string]$ResolveId = '')
. "$PSScriptRoot\lib\Common.ps1"
$hives = @{
    'HKLM64' = 'Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'
    'HKLM32' = 'Registry::HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall'
    'HKCU'   = 'Registry::HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'
}
function Get-Prop($Item, [string]$Name) { $p = $Item.PSObject.Properties[$Name]; if ($p) { return $p.Value } else { return $null } }
try {
    if ($ResolveId) {
        # Resolução interna usada pelo C# para localizar o desinstalador oficial (nunca exposto à interface).
        $parts = $ResolveId -split '\|', 2
        if ($parts.Count -ne 2 -or -not $hives.ContainsKey($parts[0]) -or $parts[1] -match '[\\/]' -or $parts[1] -eq '..' -or [string]::IsNullOrWhiteSpace($parts[1])) { Write-Fail 'INVALID_ARGUMENT' 'Identificador de aplicativo inválido.' }
        $key = Join-Path $hives[$parts[0]] $parts[1]
        if (-not (Test-Path -LiteralPath $key)) { Write-Fail 'NOT_FOUND' 'Aplicativo não encontrado.' }
        $it = Get-ItemProperty -LiteralPath $key
        $u = Get-Prop $it 'UninstallString'
        if (-not $u) { Write-Fail 'NO_UNINSTALLER' 'Este aplicativo não informa um desinstalador.' }
        Write-Result @{ ok = $true; app = @{ name = (Get-Prop $it 'DisplayName'); uninstallString = $u } }
        exit 0
    }
    $apps = @()
    foreach ($h in $hives.Keys) {
        if (-not (Test-Path -LiteralPath $hives[$h])) { continue }
        foreach ($k in (Get-ChildItem -LiteralPath $hives[$h] -ErrorAction SilentlyContinue)) {
            $it = Get-ItemProperty -LiteralPath $k.PSPath -ErrorAction SilentlyContinue
            if (-not $it) { continue }
            $name = Get-Prop $it 'DisplayName'
            if ([string]::IsNullOrWhiteSpace($name)) { continue }
            if ((Get-Prop $it 'SystemComponent') -eq 1) { continue }
            if (Get-Prop $it 'ParentKeyName') { continue }
            if ($name -match '^(Update for|Security Update|Hotfix for) ' -or $name -match '\(KB\d+\)') { continue }
            $est = Get-Prop $it 'EstimatedSize'; $sz = $null
            if ($est) { $sz = [int64]$est * 1024 }
            $apps += @{ id = "$h|$($k.PSChildName)"; name = [string]$name; publisher = (Get-Prop $it 'Publisher'); version = (Get-Prop $it 'DisplayVersion')
                        installLocation = (Get-Prop $it 'InstallLocation'); sizeBytes = $sz; sizeSource = $(if ($sz) { 'estimado pelo instalador' } else { $null })
                        installDate = (Get-Prop $it 'InstallDate'); canUninstall = [bool](Get-Prop $it 'UninstallString'); source = $h }
        }
    }
    $apps = @($apps | Sort-Object { $_.name.ToLowerInvariant() })
    Write-Result @{ ok = $true; scannedAt = (Get-Date).ToUniversalTime().ToString('o'); apps = $apps; count = $apps.Count }
} catch { Write-Fail 'APPS_FAILED' $_.Exception.Message }
