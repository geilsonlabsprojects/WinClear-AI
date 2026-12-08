# WinClear AI - funções compartilhadas do motor. Compatível com Windows PowerShell 5.1+.
Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

function Write-Result($Object) {
    Write-Output (ConvertTo-Json -InputObject $Object -Depth 8 -Compress)
}
function Write-Fail([string]$Code, [string]$Message) {
    Write-Output (ConvertTo-Json -InputObject @{ ok = $false; error = @{ code = $Code; message = $Message } } -Compress)
    exit 1
}
function Write-Step([int]$Percent, [string]$Message) {
    # Progresso lido pelo C# a partir do stderr: PROGRESS|percentual|mensagem
    try { [Console]::Error.WriteLine("PROGRESS|$Percent|$Message") } catch { }
}
function Test-IsAdmin {
    try {
        $id = [Security.Principal.WindowsIdentity]::GetCurrent()
        return (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    } catch { return $false }
}

# ---------- Caminhos ----------
function Get-NormalizedPath([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return $null }
    if ($Path.StartsWith('\\')) { return $null }
    foreach ($seg in ($Path -split '[\\/]')) { if ($seg -eq '..') { return $null } }
    try {
        $full = [System.IO.Path]::GetFullPath($Path)
        if ($full.Length -gt 3) { $full = $full.TrimEnd('\') }
        return $full
    } catch { return $null }
}
function Test-UnderPath([string]$Path, [string]$Base) {
    if (-not $Path -or -not $Base) { return $false }
    $b = $Base.TrimEnd('\')
    return ($Path -ieq $b) -or $Path.StartsWith($b + '\', [StringComparison]::OrdinalIgnoreCase)
}
function Test-ProtectedPath([string]$Path) {
    $p = Get-NormalizedPath $Path
    if (-not $p) { return $true }
    $win = $env:SystemRoot; $sys = $env:SystemDrive
    $trees = @("$win\System32", "$win\SysWOW64", "$win\WinSxS", "$win\servicing", "$win\Boot", "$win\Fonts", "$win\INF",
        $env:ProgramFiles, ${env:ProgramFiles(x86)}, "$env:ProgramData\Microsoft\Windows Defender",
        "$sys\Recovery", "$sys\System Volume Information") | Where-Object { $_ }
    foreach ($t in $trees) { if (Test-UnderPath $p $t) { return $true } }
    $userHome = $env:USERPROFILE
    $exact = @("$sys\", $win, $userHome, "$userHome\Documents", "$userHome\Desktop", "$userHome\Pictures",
        "$userHome\Videos", "$userHome\Music", "$userHome\Downloads", "$userHome\OneDrive") | Where-Object { $_ }
    foreach ($e in $exact) { if ($p -ieq (Get-NormalizedPath $e)) { return $true } }
    return $false
}
function Test-Reparse($Info) { return [bool]($Info.Attributes -band [System.IO.FileAttributes]::ReparsePoint) }

# Enumera arquivos (ou diretórios) sem seguir junções/links simbólicos.
function Get-SafeEntries {
    param([string]$Root, [string]$Filter = '*', [switch]$Directories, [int]$MaxEntries = 500000)
    $stack = New-Object 'System.Collections.Generic.Stack[string]'
    $stack.Push($Root); $count = 0
    while ($stack.Count -gt 0) {
        $dir = $stack.Pop()
        try {
            $di = New-Object System.IO.DirectoryInfo($dir)
            foreach ($d in $di.EnumerateDirectories()) {
                if (Test-Reparse $d) { continue }
                $stack.Push($d.FullName)
                if ($Directories) { $d }
            }
            if (-not $Directories) {
                foreach ($f in $di.EnumerateFiles($Filter)) {
                    if (Test-Reparse $f) { continue }
                    $f
                    $count++
                    if ($count -ge $MaxEntries) { return }
                }
            }
        } catch { }
    }
}

# Lista limitada que mantém apenas os maiores itens.
function New-TopList { return New-Object 'System.Collections.Generic.List[object]' }
function Add-Top($List, $Item, [int]$Max) {
    $List.Add($Item)
    if ($List.Count -gt ($Max * 2)) {
        $sorted = @($List | Sort-Object { $_.sizeBytes } -Descending | Select-Object -First $Max)
        $List.Clear(); foreach ($s in $sorted) { $List.Add($s) }
    }
}
function Get-Top($List, [int]$Max) { return @($List | Sort-Object { $_.sizeBytes } -Descending | Select-Object -First $Max) }

# ---------- Catálogo de categorias de limpeza ----------
# O catálogo é a ÚNICA fonte de caminhos que podem ser apagados. A interface só envia IDs.
function Get-CleanupCategories {
    $local = $env:LOCALAPPDATA; $win = $env:SystemRoot; $userHome = $env:USERPROFILE
    $ff = @()
    if (Test-Path -LiteralPath "$local\Mozilla\Firefox\Profiles") {
        $ff = @(Get-ChildItem -LiteralPath "$local\Mozilla\Firefox\Profiles" -Directory -ErrorAction SilentlyContinue | ForEach-Object { Join-Path $_.FullName 'cache2' })
    }
    @(
        @{ id = 'temp-user'; name = 'Arquivos temporários do usuário'; description = 'Arquivos temporários criados por aplicativos na pasta TEMP do seu usuário. Apenas itens com mais de 1 dia são considerados.'
           paths = @($env:TEMP); mode = 'folder'; filter = '*'; minAgeDays = 1; risk = 'Baixo'; requiresAdmin = $false
           recommendation = 'Geralmente seguro. Feche aplicativos abertos antes; arquivos em uso são ignorados.' },
        @{ id = 'temp-windows'; name = 'Arquivos temporários do Windows'; description = 'Pasta Windows\Temp. Apenas itens com mais de 3 dias são considerados.'
           paths = @("$win\Temp"); mode = 'folder'; filter = '*'; minAgeDays = 3; risk = 'Médio'; requiresAdmin = $true
           recommendation = 'Sem permissão de administrador, itens protegidos serão ignorados. O aplicativo não se eleva sozinho.' },
        @{ id = 'thumbs'; name = 'Cache de miniaturas'; description = 'Arquivos thumbcache do Explorador de Arquivos. São recriados automaticamente.'
           paths = @("$local\Microsoft\Windows\Explorer"); mode = 'folder'; filter = 'thumbcache_*.db'; minAgeDays = 0; risk = 'Baixo'; requiresAdmin = $false
           recommendation = 'Seguro. As miniaturas podem demorar um pouco para reaparecer.' },
        @{ id = 'recycle'; name = 'Lixeira'; description = 'Arquivos que você já excluiu e ainda estão na Lixeira.'
           paths = @('Lixeira do Windows'); mode = 'recycle'; filter = '*'; minAgeDays = 0; risk = 'Médio'; requiresAdmin = $false
           recommendation = 'Confira o conteúdo antes. Esvaziar a Lixeira é irreversível.' },
        @{ id = 'cache-chrome'; name = 'Cache do Google Chrome'; description = 'Cache de páginas e código do perfil padrão do Chrome.'
           paths = @("$local\Google\Chrome\User Data\Default\Cache", "$local\Google\Chrome\User Data\Default\Code Cache"); mode = 'folder'; filter = '*'; minAgeDays = 0; risk = 'Baixo'; requiresAdmin = $false
           recommendation = 'Seguro com o navegador fechado. Sites podem carregar mais devagar na primeira visita.' },
        @{ id = 'cache-edge'; name = 'Cache do Microsoft Edge'; description = 'Cache de páginas e código do perfil padrão do Edge.'
           paths = @("$local\Microsoft\Edge\User Data\Default\Cache", "$local\Microsoft\Edge\User Data\Default\Code Cache"); mode = 'folder'; filter = '*'; minAgeDays = 0; risk = 'Baixo'; requiresAdmin = $false
           recommendation = 'Seguro com o navegador fechado.' },
        @{ id = 'cache-firefox'; name = 'Cache do Mozilla Firefox'; description = 'Cache dos perfis do Firefox.'
           paths = $ff; mode = 'folder'; filter = '*'; minAgeDays = 0; risk = 'Baixo'; requiresAdmin = $false
           recommendation = 'Seguro com o navegador fechado.' },
        @{ id = 'downloads-large'; name = 'Arquivos grandes em Downloads'; description = 'Arquivos com mais de 100 MB na pasta Downloads. Nunca são apagados automaticamente.'
           paths = @("$userHome\Downloads"); mode = 'report'; filter = '*'; minAgeDays = 0; risk = 'Alto'; requiresAdmin = $false
           recommendation = 'Apenas relatório. Revise e envie à Lixeira individualmente o que não precisar mais.' }
    )
}

# Remove arquivos de uma raiz do catálogo. Nunca segue links, nunca sai da raiz, ignora arquivos em uso.
function Remove-SafeFiles {
    param([string]$Root, [string[]]$AllowedRoots, [int]$MinAgeDays = 0, [string]$Filter = '*', [switch]$DryRun)
    $result = [ordered]@{ root = $Root; deleted = 0; freedBytes = [int64]0; skipped = 0; errors = @() }
    $r = Get-NormalizedPath $Root
    if (-not $r) { throw "Caminho inválido: $Root" }
    if (Test-ProtectedPath $r) { throw "Caminho protegido, operação bloqueada: $Root" }
    $allowed = @($AllowedRoots | ForEach-Object { Get-NormalizedPath $_ } | Where-Object { $_ })
    if ($allowed -notcontains $r) { throw "Caminho fora da lista permitida: $Root" }
    if (-not (Test-Path -LiteralPath $r -PathType Container)) { return $result }
    if (Test-Reparse (Get-Item -LiteralPath $r -Force)) { throw "A raiz é um link/junção e não será percorrida: $Root" }
    $limit = (Get-Date).ToUniversalTime().AddDays(-$MinAgeDays)
    foreach ($f in (Get-SafeEntries -Root $r -Filter $Filter)) {
        if ($f.LastWriteTimeUtc -ge $limit) { continue }
        if (-not (Test-UnderPath $f.FullName $r)) { continue }
        try {
            if (-not $DryRun) {
                if ($f.IsReadOnly) { $f.IsReadOnly = $false }
                [System.IO.File]::Delete($f.FullName)
            }
            $result.deleted++; $result.freedBytes += [int64]$f.Length
        } catch {
            $result.skipped++
            if ($result.errors.Count -lt 10) { $result.errors += ("{0}: {1}" -f $f.Name, $_.Exception.Message) }
        }
    }
    if (-not $DryRun) {
        $dirs = @(Get-SafeEntries -Root $r -Directories | Sort-Object { $_.FullName.Length } -Descending)
        foreach ($d in $dirs) { try { [System.IO.Directory]::Delete($d.FullName, $false) } catch { } }  # só remove se vazio
    }
    return $result
}
function Get-FreeSpace { try { return [int64](New-Object System.IO.DriveInfo($env:SystemDrive)).AvailableFreeSpace } catch { return [int64]0 } }
function Get-RecycleBinStats {
    $count = 0; $size = [int64]0
    try {
        $shell = New-Object -ComObject Shell.Application
        foreach ($i in $shell.NameSpace(10).Items()) { $count++; $size += [int64]$i.Size }
    } catch { }
    return @{ count = $count; size = $size }
}
