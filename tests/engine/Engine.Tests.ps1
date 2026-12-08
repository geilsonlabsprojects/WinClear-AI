# Testes Pester 5 do motor. Executar no Windows:  Invoke-Pester .\tests\engine
# As operações destrutivas usam SOMENTE pastas temporárias criadas pelo teste.
BeforeAll {
    $script:Engine = Join-Path $PSScriptRoot '..\..\engine'
    . (Join-Path $script:Engine 'lib\Common.ps1')
    function New-TestDir { $d = Join-Path ([IO.Path]::GetTempPath()) ('winclear-test-' + [guid]::NewGuid().ToString('N')); New-Item -ItemType Directory -Path $d | Out-Null; return $d }
    function Invoke-Script($name, $argsList) {
        $prev = $ErrorActionPreference; $ErrorActionPreference = 'Continue'   # no PS 5.1, 'Stop' transforma o stderr (PROGRESS|...) em erro
        try { $out = & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $script:Engine $name) @argsList 2>$null } finally { $ErrorActionPreference = $prev }
        return ($out -join "`n") | ConvertFrom-Json
    }
}
Describe 'Validação de caminhos' {
    It 'bloqueia traversal e UNC'        { Get-NormalizedPath 'C:\a\..\Windows' | Should -BeNullOrEmpty; Get-NormalizedPath '\\srv\share\x' | Should -BeNullOrEmpty }
    It 'protege pastas do sistema'       { foreach ($p in @("$env:SystemRoot", "$env:SystemRoot\System32\cmd.exe", "$env:SystemRoot\WinSxS", $env:ProgramFiles, "$env:USERPROFILE\Documents", "$env:USERPROFILE\Downloads")) { Test-ProtectedPath $p | Should -BeTrue -Because $p } }
    It 'não protege Temp do usuário'     { Test-ProtectedPath $env:TEMP | Should -BeFalse }
}
Describe 'Remove-SafeFiles (arquivos de teste)' {
    It 'apaga somente arquivos antigos da raiz permitida' {
        $d = New-TestDir
        try {
            $old = Join-Path $d 'velho.tmp'; $new = Join-Path $d 'novo.tmp'
            Set-Content $old 'x'; Set-Content $new 'y'; (Get-Item $old).LastWriteTime = (Get-Date).AddDays(-5)
            $r = Remove-SafeFiles -Root $d -AllowedRoots @($d) -MinAgeDays 1
            $r.deleted | Should -Be 1; (Test-Path $old) | Should -BeFalse; (Test-Path $new) | Should -BeTrue
        } finally { Remove-Item $d -Recurse -Force -ErrorAction SilentlyContinue }
    }
    It 'respeita DryRun' { $d = New-TestDir; try { Set-Content (Join-Path $d 'a.tmp') 'x'; $r = Remove-SafeFiles -Root $d -AllowedRoots @($d) -DryRun; $r.deleted | Should -Be 1; (Test-Path (Join-Path $d 'a.tmp')) | Should -BeTrue } finally { Remove-Item $d -Recurse -Force -ErrorAction SilentlyContinue } }
    It 'recusa raiz fora da lista permitida' { $d = New-TestDir; try { { Remove-SafeFiles -Root $d -AllowedRoots @('C:\Outro') } | Should -Throw } finally { Remove-Item $d -Recurse -Force } }
    It 'recusa pastas protegidas' { { Remove-SafeFiles -Root "$env:SystemRoot\System32" -AllowedRoots @("$env:SystemRoot\System32") } | Should -Throw; { Remove-SafeFiles -Root "$env:USERPROFILE\Documents" -AllowedRoots @("$env:USERPROFILE\Documents") } | Should -Throw }
    It 'não segue junções' {
        $d = New-TestDir; $alvo = New-TestDir
        try { Set-Content (Join-Path $alvo 'preservar.txt') 'x'; cmd /c mklink /J (Join-Path $d 'link') $alvo | Out-Null
              Remove-SafeFiles -Root $d -AllowedRoots @($d) | Out-Null; (Test-Path (Join-Path $alvo 'preservar.txt')) | Should -BeTrue }
        finally { cmd /c rmdir (Join-Path $d 'link') 2>$null; Remove-Item $d, $alvo -Recurse -Force -ErrorAction SilentlyContinue }
    }
    It 'ignora arquivo em uso sem falhar' {
        $d = New-TestDir; $f = Join-Path $d 'uso.tmp'; Set-Content $f 'x'; (Get-Item $f).LastWriteTime = (Get-Date).AddDays(-3)
        $fs = [IO.File]::Open($f, 'Open', 'Read', 'None')
        try { $r = Remove-SafeFiles -Root $d -AllowedRoots @($d); $r.skipped | Should -Be 1 } finally { $fs.Dispose(); Remove-Item $d -Recurse -Force -ErrorAction SilentlyContinue }
    }
}
Describe 'Scripts do motor (execução real)' {
    It 'System-Information devolve dados reais'  { $j = Invoke-Script 'System-Information.ps1' @(); $j.ok | Should -BeTrue; $j.drive.totalBytes | Should -BeGreaterThan 0; $j.computerName | Should -Be $env:COMPUTERNAME }
    It 'Analyze-TemporaryFiles lista categorias' { $j = Invoke-Script 'Analyze-TemporaryFiles.ps1' @('-CategoryIds', 'temp-user'); $j.ok | Should -BeTrue; $j.categories[0].id | Should -Be 'temp-user' }
    It 'rejeita categoria desconhecida/inválida' { (Invoke-Script 'Analyze-TemporaryFiles.ps1' @('-CategoryIds', '..\Windows')).ok | Should -BeFalse; (Invoke-Script 'Clean-TemporaryFiles.ps1' @('-CategoryIds', 'inexistente')).results[0].ok | Should -BeFalse }
    It 'Clean recusa categoria só de relatório' { (Invoke-Script 'Clean-TemporaryFiles.ps1' @('-CategoryIds', 'downloads-large', '-DryRun')).results[0].ok | Should -BeFalse }
    It 'Scan-Storage calcula tamanhos'           { $j = Invoke-Script 'Scan-Storage.ps1' @('-Scope', 'profile', '-MaxFiles', '5000'); $j.ok | Should -BeTrue; @($j.folders).Count | Should -BeGreaterThan 0 }
    It 'Analyze-Applications lista apps'         { (Invoke-Script 'Analyze-Applications.ps1' @()).ok | Should -BeTrue }
    It 'Analyze-Applications recusa ID malformado' { (Invoke-Script 'Analyze-Applications.ps1' @('-ResolveId', 'HKLM64|..\..\x')).ok | Should -BeFalse }
    It 'Manage-Startup lista itens'              { (Invoke-Script 'Manage-Startup.ps1' @('-Action', 'List')).ok | Should -BeTrue }
    It 'Manage-Startup bloqueia item de segurança' { (Invoke-Script 'Manage-Startup.ps1' @('-Action', 'Disable', '-Id', 'HKCU-Run|SecurityHealth')).error.code | Should -Be 'PROTECTED_ITEM' }
}
