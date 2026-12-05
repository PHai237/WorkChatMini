# Release mode: source check, build, tests, package and publish checks, then a manual QA list.
# Builds into _Internal/Build and _Internal/Releases. Never pushes, publishes or installs.
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$reports = Join-Path $root '_Internal\Reports'
$logs = Join-Path $reports 'release'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
$steps = [System.Collections.Generic.List[object]]::new()

function Add-Step([string]$Name, [string]$Status, [string]$Note) {
    $steps.Add([pscustomobject]@{ Name = $Name; Status = $Status; Note = $Note })
    $color = @{ PASS = 'Green'; FAIL = 'Red'; BLOCKED = 'Yellow' }[$Status]
    Write-Host ("{0,-8}{1}  {2}" -f $Status, $Name, $Note) -ForegroundColor $color
}

# Output goes to a log file; it is shown only when the step does not pass.
function Invoke-Step([string]$Name, [string]$Command, [string[]]$Arguments) {
    $log = Join-Path $logs (($Name -replace '[^A-Za-z0-9]+', '-') + '.log')
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        & $Command @Arguments 2>&1 | ForEach-Object { [string]$_ } | Set-Content -LiteralPath $log -Encoding UTF8
        $code = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previous }
    $note = '{0:0} s' -f $clock.Elapsed.TotalSeconds
    if ($code -eq 0) { Add-Step $Name 'PASS' $note; return $true }
    $status = 'FAIL'; if ($code -eq 2) { $status = 'BLOCKED' }
    Get-Content -LiteralPath $log -Tail 25 | ForEach-Object { Write-Host "    $_" }
    Add-Step $Name $status "$note, exit $code, log: $log"
    return $false
}

function Invoke-Script([string]$Name, [string]$Path, [string[]]$Arguments = @()) {
    Invoke-Step $Name 'powershell.exe' (@('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', $Path) + $Arguments)
}

function Test-Packages {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $exe = Join-Path $root '_Internal\Build\WorkChatMini.exe'
    $version = [IO.File]::ReadAllText((Join-Path $root '_Internal\VERSION.txt')).Trim()
    $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $root '_Internal\Releases\WorkChat-Update.zip'))
    try {
        $reader = [IO.StreamReader]::new($zip.GetEntry('update.json').Open())
        try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        if ($manifest.version -ne $version) { throw "update.json version $($manifest.version) is not $version" }
        if ($manifest.sha256 -ine (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash) { throw 'update.json hash differs from the built EXE' }
        if ([long]$manifest.size -ne (Get-Item -LiteralPath $exe).Length -or [long]$manifest.size -ne $zip.GetEntry('WorkChatMini.exe').Length) {
            throw 'update.json size differs from the EXE'
        }
    }
    finally { $zip.Dispose() }
    $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $root '_Internal\Releases\WorkChat-Install.zip'))
    try {
        $names = @($zip.Entries | ForEach-Object { $_.FullName.Replace('\', '/') })
        foreach ($expected in @('WorkChatMini.exe', 'INSTALL-APP.bat', '_Updater/Apply-WorkChatUpdate.ps1',
                                '_Internal/Updater/Install-WorkChatApp.ps1', 'TEST-APP.bat', '_Updater/Run-WorkChatSelfTest.ps1')) {
            if ($expected -notin $names) { throw "install package misses $expected" }
        }
    }
    finally { $zip.Dispose() }
}

$sourceCheck = Join-Path $root '_Internal\Tools\SOURCE-CHECK.ps1'
$ok = Invoke-Script 'source check' $sourceCheck
[void](Invoke-Script 'publish script tests' (Join-Path $root '_Internal\Tools\Test-ShipGitHubRunDiscovery.ps1'))
$built = $ok -and (Invoke-Step 'build' 'cmd.exe' @('/c', (Join-Path $root 'BUILD.bat'), '--nopause'))
if ($built) {
    [void](Invoke-Script 'source check after build' $sourceCheck)
    [void](Invoke-Script 'full self-test' (Join-Path $root '_Internal\Updater\Run-WorkChatSelfTest.ps1') @(
        '-Executable', (Join-Path $root '_Internal\Build\WorkChatMini.exe'), '-ReportDirectory', $reports, '-Mode', 'Full'))
    try { Test-Packages; Add-Step 'package contents' 'PASS' '' }
    catch { Add-Step 'package contents' 'FAIL' $_.Exception.Message }
}
else {
    foreach ($name in @('source check after build', 'full self-test', 'package contents')) { Add-Step $name 'BLOCKED' 'no build' }
}
[void](Invoke-Script 'release gate regression' (Join-Path $root '_Internal\Tools\Test-ReleaseGate.ps1'))
[void](Invoke-Script 'publish inventory dry run' (Join-Path $root '_Internal\Tools\Ship-GitHub.ps1') @('-SourceRoot', $root, '-InventoryOnly'))
if ((Get-Command git -ErrorAction SilentlyContinue) -and (Test-Path -LiteralPath (Join-Path $root '.git'))) {
    [void](Invoke-Step 'whitespace check' 'git' @('-C', $root, 'diff', '--check', 'HEAD'))
}
else { Add-Step 'whitespace check' 'BLOCKED' 'not a Git working copy' }

$checklist = @(
    'Sign-in survives an update on the real profile (Messenger, Discord, Zalo).',
    'Chat alerts arrive while the window is hidden.',
    'A Discord voice call survives switching apps and minimising.',
    'YouTube background audio keeps playing.',
    'Vencord enable and disable keeps the Discord login.',
    'Visual check at 100, 150 and 200 percent display scale; narrow and short windows.',
    'Keyboard-only pass through the rail, Settings and Web tabs.',
    'One-click update from the previous release.')
$bad = @($steps | Where-Object Status -ne 'PASS')
$summary = @("WorkChat Mini release checks - $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", '')
$summary += $steps | ForEach-Object { '{0,-8}{1}  {2}' -f $_.Status, $_.Name, $_.Note }
$summary += @('', 'Manual QA - NOT RUN by this script, needs a person:')
$summary += $checklist | ForEach-Object { "  [ ] $_" }
$report = Join-Path $reports 'RELEASE-CHECK-REPORT.txt'
$summary | Set-Content -LiteralPath $report -Encoding UTF8
Write-Host ''
Write-Host 'Manual QA is not covered by this script:'
$checklist | ForEach-Object { Write-Host "  [ ] $_" }
Write-Host "Report: $report"
if (@($bad | Where-Object Status -eq 'FAIL').Count -gt 0) { exit 1 }
if ($bad.Count -gt 0) { exit 2 }
exit 0
