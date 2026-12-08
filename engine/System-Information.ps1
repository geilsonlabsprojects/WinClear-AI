. "$PSScriptRoot\lib\Common.ps1"
try {
    $cs = Get-CimInstance Win32_ComputerSystem
    $os = Get-CimInstance Win32_OperatingSystem
    $cpu = @(Get-CimInstance Win32_Processor)[0]
    $drive = New-Object System.IO.DriveInfo($env:SystemDrive)
    Write-Result @{
        ok = $true
        computerName = $env:COMPUTERNAME
        windows = @{ caption = $os.Caption; version = $os.Version; build = $os.BuildNumber; architecture = $os.OSArchitecture }
        cpu = @{ name = ($cpu.Name -replace '\s+', ' ').Trim(); cores = [int]$cpu.NumberOfCores; logical = [int]$cpu.NumberOfLogicalProcessors }
        ramBytes = [int64]$cs.TotalPhysicalMemory
        drive = @{ letter = $env:SystemDrive; totalBytes = [int64]$drive.TotalSize; freeBytes = [int64]$drive.AvailableFreeSpace; usedBytes = [int64]($drive.TotalSize - $drive.AvailableFreeSpace) }
        isAdmin = (Test-IsAdmin)
        powershell = $PSVersionTable.PSVersion.ToString()
    }
} catch { Write-Fail 'SYSINFO_FAILED' $_.Exception.Message }
