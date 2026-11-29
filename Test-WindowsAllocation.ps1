param([Parameter(Mandatory=$true)][string]$EngineArchive)
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:RUNNER_TEMP ('localdrive-smoke-' + [guid]::NewGuid().ToString('N'))
$src = Join-Path $root 'backing'
$cache = Join-Path $root 'cache'
$engine = Join-Path $root 'engine'
$proc = $null
$mount = $null
try {
    New-Item -ItemType Directory -Path $src,$cache,$engine -Force | Out-Null
    Expand-Archive -LiteralPath $EngineArchive -DestinationPath $engine
    $msi = Join-Path $root 'winfsp-2.2.26323.msi'
    Invoke-WebRequest -Uri 'https://github.com/winfsp/winfsp/releases/download/v2.2/winfsp-2.2.26323.msi' -OutFile $msi
    if ((Get-FileHash -LiteralPath $msi -Algorithm SHA256).Hash -ne '36CE01F9EEDBBE6842B7FB4BEDC79D7D4F71983E8ACEB6877B46A07B331C7E19') { throw 'WinFsp checksum mismatch' }
    $sig = Get-AuthenticodeSignature -LiteralPath $msi
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'NAVIMATICS') { throw 'WinFsp signature verification failed' }
    $installed = Start-Process msiexec.exe -ArgumentList @('/i', ('"' + $msi + '"'), '/quiet', '/norestart') -Wait -PassThru
    if ($installed.ExitCode -ne 0) { throw "WinFsp smoke test install failed or requires reboot: $($installed.ExitCode)" }
    $used = [IO.DriveInfo]::GetDrives().Name
    $mount = @('T:','U:','V:','W:','X:','Y:','Z:') | Where-Object { ($used -notcontains ($_ + '\')) } | Select-Object -First 1
    if (-not $mount) { throw 'No free test drive letter' }
    $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $args = @('mount',('":local:' + $src + '"'),$mount,'--file-perms','0770','--dir-perms','0770','--option',('FileSecurity=D:P(A;;FA;;;' + $sid + ')(A;;FA;;;SY)'),'--option','AddWriteEaAccess','--vfs-cache-mode','full','--cache-dir',('"' + $cache + '"'),'--vfs-write-back','10m','--dir-cache-time','30m','--vfs-cache-max-size','2G','--buffer-size','0','-vv')
    $proc = Start-Process (Join-Path $engine 'rclone.exe') -ArgumentList $args -RedirectStandardError (Join-Path $root 'engine.log') -RedirectStandardOutput (Join-Path $root 'engine-out.log') -PassThru
    for ($j=0; $j -lt 60 -and -not [IO.Directory]::Exists($mount + '\'); $j++) {
        if ($proc.HasExited) { throw 'Engine exited before smoke mount' }
        Start-Sleep -Seconds 1
    }
    if (-not [IO.Directory]::Exists($mount + '\')) { throw 'Smoke mount did not appear' }
    $file = $mount + '\allocation-test.exe'
    $renamed = $mount + '\allocation-test.tmp'
    $f = [IO.File]::Open($file,'CreateNew','ReadWrite')
    try {
        $f.SetLength(10MB)
        if ($f.Length -ne 10MB) { throw 'Wrong allocation length' }
        $f.Position = 5MB; $f.WriteByte(123); $f.Flush($true)
        $f.Position = 5MB; if ($f.ReadByte() -ne 123) { throw 'Readback failed' }
        $f.SetLength(1MB)
        if ($f.Length -ne 1MB) { throw 'Wrong truncation length' }
    } finally { $f.Dispose() }
    [IO.File]::Move($file,$renamed)
    if ((Get-Item -LiteralPath $renamed).Length -ne 1MB) { throw 'Wrong renamed file size' }
    Remove-Item -LiteralPath $renamed -Force
    Write-Host 'PASS: WinFsp mount allocation, write, flush, shrink, rename, delete (local backend).'
    # Model Steam's commit: stage 112 nonempty files across nested directories,
    # then move them across directories and verify the complete byte contents.
    $stage = Join-Path ($mount + '\') 'steam-smoke\downloading'
    $final = Join-Path ($mount + '\') 'steam-smoke\common'
    $random = [Random]::new(312990)
    $hashes = @{}
    for ($n=0; $n -lt 112; $n++) {
        $relative = ('assets{0}\file{1}.bin' -f ($n % 7), $n)
        $from = Join-Path $stage $relative
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($from))
        $bytes = [byte[]]::new(65536 + $n)
        $random.NextBytes($bytes)
        [IO.File]::WriteAllBytes($from,$bytes)
        $hashes[$relative] = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
    }
    foreach ($relative in $hashes.Keys) {
        $from = Join-Path $stage $relative
        if ((Get-FileHash -LiteralPath $from -Algorithm SHA256).Hash -ne $hashes[$relative]) { throw "Staged hash mismatch: $relative" }
    }
    foreach ($relative in $hashes.Keys) {
        $from = Join-Path $stage $relative
        $to = Join-Path $final $relative
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        [IO.File]::Move($from,$to)
        if ([IO.File]::Exists($from)) { throw "Source remained after commit: $relative" }
    }
    foreach ($relative in $hashes.Keys) {
        $to = Join-Path $final $relative
        if ((Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash -ne $hashes[$relative]) { throw "Committed hash mismatch: $relative" }
    }
    Write-Host 'PASS: all 112 staged and committed file hashes matched (local backend, delayed write-back).'
} catch {
    $log = Join-Path $root 'engine.log'
    if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 80 | Write-Host }
    throw
} finally {
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force; Wait-Process -Id $proc.Id -Timeout 20 -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
}
