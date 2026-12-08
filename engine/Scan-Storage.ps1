param([ValidateSet('profile', 'drive')][string]$Scope = 'profile', [int]$TopFolders = 20, [int]$TopFiles = 20, [int]$MaxFiles = 300000)
. "$PSScriptRoot\lib\Common.ps1"
$purpose = @{
    'appdata' = 'Dados e configurações de aplicativos do usuário. Parte pode ser cache; não apague manualmente.'
    'downloads' = 'Arquivos baixados. Revise e apague o que não precisa mais.'
    'documents' = 'Seus documentos pessoais.'; 'pictures' = 'Suas fotos e imagens.'; 'videos' = 'Seus vídeos.'; 'music' = 'Suas músicas.'; 'desktop' = 'Arquivos da Área de Trabalho.'
    'onedrive' = 'Arquivos sincronizados do OneDrive.'
    'windows' = 'Sistema operacional. Não modifique manualmente.'
    'program files' = 'Aplicativos instalados (64 bits). Use a desinstalação oficial.'
    'program files (x86)' = 'Aplicativos instalados (32 bits). Use a desinstalação oficial.'
    'programdata' = 'Dados compartilhados de aplicativos e do sistema.'
    'users' = 'Perfis de usuário.'; 'recovery' = 'Ambiente de recuperação do Windows.'; '$recycle.bin' = 'Lixeira.'
}
try {
    $root = if ($Scope -eq 'drive') { "$($env:SystemDrive)\" } else { $env:USERPROFILE }
    if ($TopFolders -lt 1 -or $TopFolders -gt 100 -or $TopFiles -lt 1 -or $TopFiles -gt 100 -or $MaxFiles -lt 1000 -or $MaxFiles -gt 2000000) { Write-Fail 'INVALID_ARGUMENT' 'Parâmetro fora do intervalo.' }
    $budget = $MaxFiles; $partial = $false; $scanned = 0
    $folders = @(); $bigFiles = New-TopList
    $children = @(Get-ChildItem -LiteralPath $root -Force -ErrorAction SilentlyContinue)
    $dirs = @($children | Where-Object { $_.PSIsContainer -and -not (Test-Reparse $_) })
    $i = 0
    foreach ($d in $dirs) {
        $i++
        Write-Step ([int](($i - 1) * 100 / [Math]::Max(1, $dirs.Count))) ("Medindo: " + $d.Name)
        $size = [int64]0; $cnt = 0
        if ($budget -gt 0) {
            foreach ($f in (Get-SafeEntries -Root $d.FullName -MaxEntries $budget)) {
                $size += [int64]$f.Length; $cnt++
                if ($f.Length -gt 50MB) { Add-Top $bigFiles @{ path = $f.FullName; sizeBytes = [int64]$f.Length } $TopFiles }
            }
            $budget -= $cnt; $scanned += $cnt
            if ($budget -le 0) { $partial = $true }
        } else { $partial = $true }
        $key = $d.Name.ToLowerInvariant(); $desc = if ($purpose.ContainsKey($key)) { $purpose[$key] } else { $null }
        $folders += @{ name = $d.Name; path = $d.FullName; sizeBytes = $size; fileCount = $cnt; purpose = $desc }
    }
    foreach ($f in @($children | Where-Object { -not $_.PSIsContainer -and -not (Test-Reparse $_) })) {
        if ($f.Length -gt 50MB) { Add-Top $bigFiles @{ path = $f.FullName; sizeBytes = [int64]$f.Length } $TopFiles }
    }
    Write-Step 100 'Análise concluída'
    Write-Result @{ ok = $true; scope = $Scope; root = $root; scannedAt = (Get-Date).ToUniversalTime().ToString('o')
        folders = @($folders | Sort-Object { $_.sizeBytes } -Descending | Select-Object -First $TopFolders)
        largeFiles = @(Get-Top $bigFiles $TopFiles); partial = $partial; scannedFiles = $scanned }
} catch { Write-Fail 'STORAGE_SCAN_FAILED' $_.Exception.Message }
