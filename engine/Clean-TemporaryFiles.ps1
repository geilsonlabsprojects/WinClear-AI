param([Parameter(Mandatory = $true)][string]$CategoryIds, [switch]$DryRun)
. "$PSScriptRoot\lib\Common.ps1"
try {
    $ids = @()
    foreach ($id in ($CategoryIds -split ',')) {
        $id = $id.Trim()
        if ($id -notmatch '^[a-z0-9-]{1,40}$') { Write-Fail 'INVALID_ARGUMENT' 'Identificador de categoria inválido.' }
        $ids += $id
    }
    if ($ids.Count -eq 0 -or $ids.Count -gt 12) { Write-Fail 'INVALID_ARGUMENT' 'Quantidade de categorias inválida.' }
    $cats = @(Get-CleanupCategories)
    $before = Get-FreeSpace
    $results = @(); $n = 0
    foreach ($id in $ids) {
        $n++
        $c = $cats | Where-Object { $_.id -eq $id } | Select-Object -First 1
        if (-not $c) { $results += @{ id = $id; ok = $false; error = 'Categoria desconhecida.' }; continue }
        if ($c.mode -eq 'report') { $results += @{ id = $id; ok = $false; error = 'Esta categoria é apenas informativa e não pode ser limpa automaticamente.' }; continue }
        Write-Step ([int](($n - 1) * 100 / $ids.Count)) ("Limpando: " + $c.name)
        try {
            if ($c.mode -eq 'recycle') {
                $st = Get-RecycleBinStats
                if (-not $DryRun) { Clear-RecycleBin -Force -ErrorAction Stop }
                $results += @{ id = $id; ok = $true; deleted = $st.count; freedBytes = $st.size; skipped = 0; errors = @() }
            } else {
                $del = 0; $freed = [int64]0; $skip = 0; $errs = @()
                foreach ($p in @($c.paths)) {
                    if (-not (Test-Path -LiteralPath $p -PathType Container)) { continue }
                    $r = Remove-SafeFiles -Root $p -AllowedRoots @($c.paths) -MinAgeDays $c.minAgeDays -Filter $c.filter -DryRun:$DryRun
                    $del += $r.deleted; $freed += $r.freedBytes; $skip += $r.skipped; $errs += $r.errors
                }
                $note = $null
                if ($c.requiresAdmin -and -not (Test-IsAdmin)) { $note = 'Executado sem privilégios de administrador; itens protegidos foram ignorados.' }
                $results += @{ id = $id; ok = $true; deleted = $del; freedBytes = $freed; skipped = $skip; errors = @($errs | Select-Object -First 10); note = $note }
            }
        } catch {
            $results += @{ id = $id; ok = $false; error = $_.Exception.Message }
        }
    }
    Write-Step 100 'Limpeza concluída'
    $after = Get-FreeSpace
    $freedSum = [int64]0; foreach ($r in $results) { if ($r.ok) { $freedSum += [int64]$r.freedBytes } }
    Write-Result @{ ok = $true; dryRun = [bool]$DryRun; results = $results; freeBeforeBytes = $before; freeAfterBytes = $after; freedBytes = $freedSum }
} catch { Write-Fail 'CLEAN_FAILED' $_.Exception.Message }
