param(
    [int]$WaitForProcessId = 0,
    [switch]$RemoveLocalData,
    [switch]$TemporaryCopy
)
$ErrorActionPreference = 'Stop'
$programsRoot = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs')).TrimEnd('\')
$installRoot = [IO.Path]::GetFullPath((Join-Path $programsRoot 'LocalDrive')).TrimEnd('\')
$dataRoot = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'LocalDrive')).TrimEnd('\')
$engine = Join-Path $installRoot 'Engine\tools\rclone\rclone.exe'

# Never recursively delete a directory that contains a junction or symlink.
function Assert-PlainTree([string]$root) {
    if (-not (Test-Path -LiteralPath $root)) { return }
    $stack = New-Object 'System.Collections.Generic.Stack[string]'
    $stack.Push($root)
    while ($stack.Count -gt 0) {
        $item = Get-Item -LiteralPath ($stack.Pop()) -Force
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "A linked path was found inside $root. No recursive removal of that folder was attempted."
        }
        if ($item.PSIsContainer) {
            foreach ($child in Get-ChildItem -LiteralPath $item.FullName -Force) { $stack.Push($child.FullName) }
        }
    }
}
try {
    if (-not ([IO.Path]::GetDirectoryName($installRoot).Equals($programsRoot, [StringComparison]::OrdinalIgnoreCase)) -or
        -not ([IO.Path]::GetFileName($installRoot).Equals('LocalDrive', [StringComparison]::OrdinalIgnoreCase))) {
        throw 'Install folder did not match the expected LocalDrive path.'
    }
    if ($WaitForProcessId -gt 0) {
        $app = Get-Process -Id $WaitForProcessId -ErrorAction SilentlyContinue
        if ($app -and $app.ProcessName -eq 'LocalDrive') {
            Wait-Process -InputObject $app -Timeout 30 -ErrorAction Stop
        }
    }
    if (Get-Process -Name 'LocalDrive' -ErrorAction SilentlyContinue) {
        throw 'LocalDrive is still running. Use Exit & disconnect or Remove LocalDrive in the app first.'
    }
    # Only stop the exact engine installed by this copy, never other rclone sessions.
    $orphans = @(Get-CimInstance Win32_Process -Filter "Name='rclone.exe'" | Where-Object { $_.ExecutablePath -and $_.ExecutablePath.Equals($engine, [StringComparison]::OrdinalIgnoreCase) })
    if ($orphans.Count -gt 0) {
        Write-Host 'The LocalDrive engine is still running. Close Steam and all mounted files. Force stopping may interrupt uploads; all local data will be retained.' -ForegroundColor Yellow
        if ((Read-Host 'Type STOP to force stop this LocalDrive engine, or press Enter to cancel') -cne 'STOP') { throw 'Removal cancelled. Local data was kept.' }
        $RemoveLocalData = $false
        foreach ($orphan in $orphans) {
            $current = Get-CimInstance Win32_Process -Filter ("ProcessId=" + $orphan.ProcessId)
            if ($current -and $current.ExecutablePath -and $current.ExecutablePath.Equals($engine, [StringComparison]::OrdinalIgnoreCase)) {
                Stop-Process -Id $current.ProcessId -Force -ErrorAction Stop
                Wait-Process -Id $current.ProcessId -Timeout 20 -ErrorAction SilentlyContinue
            }
        }
        if (Get-CimInstance Win32_Process -Filter "Name='rclone.exe'" | Where-Object { $_.ExecutablePath -and $_.ExecutablePath.Equals($engine, [StringComparison]::OrdinalIgnoreCase) }) {
            throw 'The LocalDrive engine is still running. Removal stopped; cache retained.'
        }
    }
    Assert-PlainTree $installRoot
    if ($RemoveLocalData) {
        Assert-PlainTree $dataRoot
        $settingsPath = Join-Path $dataRoot 'settings.json'
        if (Test-Path -LiteralPath $settingsPath) {
            try { $custom = (Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json).CacheDirectory } catch { $custom = $null }
            if ($custom -and -not ([IO.Path]::GetFullPath($custom).StartsWith($dataRoot + '\', [StringComparison]::OrdinalIgnoreCase))) {
                Write-Host "Custom cache folder retained: $custom"
            }
        }
    }
    if (Test-Path -LiteralPath $installRoot) { Remove-Item -LiteralPath $installRoot -Recurse -Force }
    $shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'LocalDrive.lnk'
    if (Test-Path -LiteralPath $shortcut) { Remove-Item -LiteralPath $shortcut -Force }
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\LocalDrive'
    if (Test-Path -LiteralPath $key) { Remove-Item -LiteralPath $key -Recurse -Force }
    if ($RemoveLocalData -and (Test-Path -LiteralPath $dataRoot)) { Remove-Item -LiteralPath $dataRoot -Recurse -Force }
    Write-Host 'LocalDrive program removed. TeraBox cloud files were not deleted.' -ForegroundColor Green
    if (-not $RemoveLocalData) { Write-Host "Local sign-in, settings and cache retained at $dataRoot" }
    Write-Host 'Shared Windows runtimes and WinFsp were kept.'
    [void](Read-Host 'Press Enter to close')
} catch {
    Write-Host ('LocalDrive removal stopped: ' + $_.Exception.Message) -ForegroundColor Red
    [void](Read-Host 'Press Enter to close')
    exit 1
} finally {
    if ($TemporaryCopy -and $PSCommandPath) {
        $temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
        $scriptPath = [IO.Path]::GetFullPath($PSCommandPath)
        if ([IO.Path]::GetDirectoryName($scriptPath).Equals($temp, [StringComparison]::OrdinalIgnoreCase) -and
            [IO.Path]::GetFileName($scriptPath) -match '^LocalDrive-uninstall-[a-f0-9]{32}\.ps1$') {
            Remove-Item -LiteralPath $scriptPath -Force -ErrorAction SilentlyContinue
        }
    }
}
