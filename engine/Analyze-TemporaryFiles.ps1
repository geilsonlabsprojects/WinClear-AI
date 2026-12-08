param([string]$CategoryIds = '', [switch]$IncludeFiles, [int]$MaxListed = 300)
. "$PSScriptRoot\lib\Common.ps1"
try {
    if ($MaxListed -lt 1 -or $MaxListed -gt 1000) { Write-Fail 'INVALID_ARGUMENT' 'MaxListed fora do intervalo.' }
    $wanted = @()
    if ($CategoryIds) {
        foreach ($id in ($CategoryIds -split ',')) {
            $id = $id.Trim()
            if ($id -notmatch '^[a-z0-9-]{1,40}$') { Write-Fail 'INVALID_ARGUMENT' 'Identificador de categoria inválido.' }
            $wanted += $id
        }
    }
    $cats = @(Get-CleanupCategories)
    if ($wanted.Count -gt 0) {
        foreach ($w in $wanted) { if (-not ($cats | Where-Object { $_.id -eq $w })) { Write-Fail 'UNKNOWN_CATEGORY' "Categoria desconhecida: $w" } }
        $cats = @($cats | Where-Object { $wanted -contains $_.id })
    }
    $out = @(); $i = 0
    foreach ($c in $cats) {
        $i++
        Write-Step ([int](($i - 1) * 100 / $cats.Count)) ("Analisando: " + $c.name)
        $count = 0; $size = [int64]0; $rec = [int64]0; $top = New-TopList
        $existing = @($c.paths | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Container -ErrorAction SilentlyContinue) })
        if ($c.mode -eq 'recycle') {
            $st = Get-RecycleBinStats; $count = $st.count; $size = $st.size; $rec = $st.size
        } elseif ($c.mode -eq 'folder') {
            $limit = (Get-Date).ToUniversalTime().AddDays(-$c.minAgeDays)
            foreach ($p in $existing) {
                foreach ($f in (Get-SafeEntries -Root $p -Filter $c.filter)) {
                    $count++; $size += [int64]$f.Length
                    if ($f.LastWriteTimeUtc -lt $limit) {
                        $rec += [int64]$f.Length
                        if ($IncludeFiles) { Add-Top $top @{ path = $f.FullName; sizeBytes = [int64]$f.Length; modified = $f.LastWriteTimeUtc.ToString('o') } $MaxListed }
                    }
                }
            }
        } elseif ($c.mode -eq 'report') {
            foreach ($p in $existing) {
                foreach ($f in (Get-SafeEntries -Root $p -Filter '*')) {
                    if ($f.Length -ge 100MB) {
                        $count++; $size += [int64]$f.Length
                        Add-Top $top @{ path = $f.FullName; sizeBytes = [int64]$f.Length; modified = $f.LastWriteTimeUtc.ToString('o') } $MaxListed
                    }
                }
            }
            $rec = [int64]0   # nunca contabilizado como recuperável automaticamente
        }
        $cleanable = ($c.mode -ne 'report')
        $row = @{ id = $c.id; name = $c.name; description = $c.description; locations = @($c.paths); fileCount = $count
                  sizeBytes = $size; reclaimableBytes = $rec; risk = $c.risk; recommendation = $c.recommendation
                  cleanable = $cleanable; requiresAdmin = $c.requiresAdmin; available = ($c.mode -eq 'recycle') -or ($existing.Count -gt 0) }
        if ($IncludeFiles -or $c.mode -eq 'report') { $row.files = @(Get-Top $top $MaxListed) }
        $out += $row
    }
    Write-Step 100 'Análise concluída'
    $tot = [int64]0; $cnt = 0
    foreach ($o in $out) { if ($o.cleanable) { $tot += $o.reclaimableBytes; $cnt += $o.fileCount } }
    Write-Result @{ ok = $true; scannedAt = (Get-Date).ToUniversalTime().ToString('o'); categories = $out
                    totals = @{ reclaimableBytes = $tot; fileCount = $cnt }; isAdmin = (Test-IsAdmin) }
} catch { Write-Fail 'ANALYZE_FAILED' $_.Exception.Message }
