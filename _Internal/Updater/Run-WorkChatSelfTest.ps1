# Runs the in-app self-test of an existing binary. Never compiles, publishes or updates.
# Exit codes: 0 passed, 1 failed, 2 blocked (something could not be verified).
param(
    [Parameter(Mandatory=$true)][string]$Executable,
    [Parameter(Mandatory=$true)][string]$ReportDirectory,
    [ValidateSet('Quick','Full','Benchmark','Capture','Lifecycle')][string]$Mode = 'Full',
    [string]$Case = '',
    [int]$Shuffle = 0,
    [ValidateRange(1,20)][int]$Rounds = 3,
    [ValidateRange(0,3600)][int]$TimeoutSeconds = 0
)
$ErrorActionPreference = 'Stop'
$modeName = $Mode.ToLowerInvariant()
if ($TimeoutSeconds -eq 0) { $TimeoutSeconds = @{ quick = 150; full = 420; benchmark = 240; capture = 200; lifecycle = 60 }[$modeName] }

# These behaviours protect user data, logins and security: a Quick or Full run without
# an explicit -Case must report every one of them as PASS.
$requiredCases = @(
    'smoke.environment', 'smoke.shell', 'smoke.web-page',
    'data.settings-recovery', 'data.history-corrupt', 'data.benchmark-csv-privacy', 'data.retired-features-untouched',
    'security.uri-policy', 'security.popup-blocked', 'links.rules', 'links.app-popups', 'links.custom-schemes',
    'downloads.web-tab', 'downloads.app-view', 'downloads.page-kept', 'downloads.cancel-and-fail', 'security.alert-origins', 'security.vencord-manifest', 'security.update-feed',
    'resource.hover-creates-nothing', 'resource.unmeasured-never-lowers', 'core.call-protection',
    'ui.accessible-names', 'ui.settings-save-notice', 'ui.rail-short-window',
    'downloads.exit-confirm', 'downloads.paused')

$exe = [IO.Path]::GetFullPath($Executable)
if (-not (Test-Path -LiteralPath $exe -PathType Leaf) -or [IO.Path]::GetFileName($exe) -ne 'WorkChatMini.exe') {
    Write-Host "BLOCKED: WorkChatMini.exe not found: $exe" -ForegroundColor Yellow
    exit 2
}
$reportDir = [IO.Path]::GetFullPath($ReportDirectory)
New-Item -ItemType Directory -Force -Path $reportDir | Out-Null

# The isolated test profile. The real profile (%LOCALAPPDATA%\WorkChatMini) is never touched.
$testData = Join-Path $env:LOCALAPPDATA 'WorkChatMini-SelfTest'
$appReport = Join-Path $testData 'SELFTEST-REPORT.txt'

function Get-TestWebViews {
    @(Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" |
        Where-Object { $_.CommandLine -like '*\WorkChatMini-SelfTest\*' })
}

function Stop-TestLeftovers {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $left = Get-TestWebViews
    while ($left.Count -gt 0 -and $clock.Elapsed.TotalSeconds -lt 15) {
        Start-Sleep -Milliseconds 300
        $left = Get-TestWebViews
    }
    foreach ($process in $left) { Stop-Process -Id $process.ProcessId -Force -ErrorAction SilentlyContinue }
    if ($left.Count -gt 0) { Write-Host "Cleanup: stopped $($left.Count) leftover test WebView2 process(es)." -ForegroundColor Yellow }
}

function Reset-TestState {
    foreach ($name in @('settings.json', 'settings.json.bak', 'settings.json.tmp', 'browser-history.json', 'SELFTEST-REPORT.txt')) {
        $path = Join-Path $testData $name
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force }
    }
}

# Starts the app once and returns the fresh report text, or throws with the reason.
function Invoke-SelfTestProcess([string[]]$Arguments) {
    $running = @(Get-CimInstance Win32_Process -Filter "Name='WorkChatMini.exe'" |
        Where-Object { $_.CommandLine -match '--selftest' })
    if ($running.Count -gt 0) { throw "BLOCKED: another self-test is running (PID $($running[0].ProcessId))." }
    Reset-TestState
    $process = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -ArgumentList $Arguments -PassThru
    $null = $process.Handle   # Keeps ExitCode readable after the process ends (Windows PowerShell 5.1).
    try {
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            & taskkill.exe /PID $process.Id /T /F | Out-Null
            throw "FAIL: no result after $TimeoutSeconds s; the test process was stopped."
        }
    }
    finally {
        if (-not $process.HasExited) { & taskkill.exe /PID $process.Id /T /F | Out-Null }
        Stop-TestLeftovers
    }
    if (-not (Test-Path -LiteralPath $appReport -PathType Leaf)) {
        # Show where the app stopped: the test profile holds no user data.
        $lastLog = Join-Path $testData 'Logs\latest.log'
        if (Test-Path -LiteralPath $lastLog -PathType Leaf) {
            Get-Content -LiteralPath $lastLog -Tail 25 -Encoding UTF8 | ForEach-Object { Write-Host "    | $_" }
        }
        throw "FAIL: no report was written (exit code $($process.ExitCode))."
    }
    [pscustomobject]@{ ExitCode = $process.ExitCode; Text = (Get-Content -LiteralPath $appReport -Raw -Encoding UTF8) }
}

function Read-Report($Run, [string]$ExpectedMode) {
    $cases = @([regex]::Matches($Run.Text, '(?m)^(PASS|FAIL|SKIP|BLOCKED)\s{1,}(\S+)\s+(\d+) ms[ \t]*([^\r\n]*)') | ForEach-Object {
        [pscustomobject]@{ Status = $_.Groups[1].Value; Id = $_.Groups[2].Value; Ms = [int]$_.Groups[3].Value; Details = $_.Groups[4].Value.Trim() }
    })
    $problems = [System.Collections.Generic.List[string]]::new()
    if ($Run.Text -notmatch "(?m)^Mode:\s*$ExpectedMode\s*$") { $problems.Add("report is not for mode $ExpectedMode") }
    $result = [regex]::Match($Run.Text, '(?m)^Result:\s*(\d+)\s+PASS\s*/\s*(\d+)\s+FAIL\s*/\s*(\d+)\s+WARN\s*$')
    $total = [regex]::Match($Run.Text, '(?m)^Cases:\s*(\d+)\s*$')
    if (-not $result.Success -or -not $total.Success) { $problems.Add('report has no result summary') }
    else {
        $passed = @($cases | Where-Object Status -eq 'PASS').Count
        $failed = @($cases | Where-Object Status -eq 'FAIL').Count
        $blocked = @($cases | Where-Object Status -eq 'BLOCKED').Count
        if ([int]$result.Groups[1].Value -ne $passed -or [int]$result.Groups[2].Value -ne $failed -or
            [int]$result.Groups[3].Value -ne $blocked -or [int]$total.Groups[1].Value -ne $cases.Count -or $cases.Count -eq 0) {
            $problems.Add('report summary does not match its case lines')
        }
        $expectedExit = 0; if ($failed -gt 0) { $expectedExit = 1 } elseif ($blocked -gt 0) { $expectedExit = 2 }
        if ($Run.ExitCode -ne $expectedExit) { $problems.Add("exit code $($Run.ExitCode), report implies $expectedExit") }
    }
    [pscustomobject]@{ Cases = $cases; Problems = $problems }
}

function Show-Failure([string]$Text, $Cases) {
    $lines = $Text -split "`r?`n"
    foreach ($item in @($Cases | Where-Object { $_.Status -in @('FAIL','BLOCKED') })) {
        Write-Host ("{0} {1}: {2}" -f $item.Status, $item.Id, $item.Details) -ForegroundColor Red
        $index = 0..($lines.Count - 1) | Where-Object { $lines[$_] -match ("^$($item.Status)\s+" + [regex]::Escape($item.Id) + '\s') } | Select-Object -First 1
        if ($null -ne $index) {
            for ($i = $index + 1; $i -lt $lines.Count -and $lines[$i].StartsWith('    | '); $i++) { Write-Host $lines[$i] }
        }
    }
    $ids = @($Cases | Where-Object { $_.Status -in @('FAIL','BLOCKED') } | ForEach-Object { $_.Id }) -join ','
    if ($ids) {
        Write-Host "Reproduce: AUTO-TEST.bat --built --case `"$ids`""
        Write-Host "Logs: $(Join-Path $testData 'Logs')"
    }
}

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class WcmSessionEnd {
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeoutMs, out IntPtr result);
    // The app's own top-level WPF windows, hidden ones included. Windows sends the session-end
    // messages to every top-level window; the system's input-method windows that also live in
    // the process are not the app's to answer for.
    public static IntPtr[] Windows(int pid) {
        var list = new List<IntPtr>();
        EnumProc callback = (hwnd, unused) => {
            uint owner; GetWindowThreadProcessId(hwnd, out owner);
            var name = new StringBuilder(256); GetClassName(hwnd, name, name.Capacity);
            if (owner == (uint)pid && name.ToString().StartsWith("HwndWrapper[")) list.Add(hwnd);
            return true;
        };
        EnumWindows(callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        return list.ToArray();
    }
    // The window's answer; -1 when it did not answer in time (SMTO_ABORTIFHUNG); -2 when the
    // window no longer exists because the app already closed it.
    public static long Send(IntPtr hwnd, uint msg, long wParam, long lParam, uint timeoutMs) {
        IntPtr answer;
        IntPtr ok = SendMessageTimeout(hwnd, msg, new IntPtr(wParam), new IntPtr(lParam), 0x0002, timeoutMs, out answer);
        if (ok != IntPtr.Zero) return answer.ToInt64();
        return Marshal.GetLastWin32Error() == 1400 ? -2 : -1;
    }
}
'@

# Ends the session of a lifecycle-mode app the way Windows does: WM_QUERYENDSESSION (unless
# $SkipQuery, as in a forced restart) and WM_ENDSESSION to every top-level window, then the process
# is ended without waiting, which Windows may do once WM_ENDSESSION is answered. The app must not
# veto or stall, and must already have saved its state. Returns a list of problems.
function Invoke-SessionEndCheck([string]$Name, [switch]$SkipQuery) {
    $running = @(Get-CimInstance Win32_Process -Filter "Name='WorkChatMini.exe'" |
        Where-Object { $_.CommandLine -match '--selftest' })
    if ($running.Count -gt 0) { throw "BLOCKED: another self-test is running (PID $($running[0].ProcessId))." }
    Reset-TestState
    $marker = Join-Path $testData 'running-session.json'
    $logs = Join-Path $testData 'Logs'
    $started = Get-Date
    $problems = [System.Collections.Generic.List[string]]::new()
    $process = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -ArgumentList @('--selftest', 'lifecycle') -PassThru
    $null = $process.Handle
    $log = $null
    try {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $ready = $false
        while (-not $ready -and -not $process.HasExited -and $clock.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
            Start-Sleep -Milliseconds 300
            # The session log name ends with the process id, so an earlier run's log never counts.
            $log = Get-ChildItem -LiteralPath $logs -Filter "workchat-*-$($process.Id).log" -ErrorAction SilentlyContinue |
                Where-Object { $_.LastWriteTime -ge $started.AddSeconds(-2) } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
            if ($log) { $ready = [bool](Select-String -LiteralPath $log.FullName -SimpleMatch 'Lifecycle ready for session-end messages' -Quiet) }
        }
        if (-not $ready) { throw "BLOCKED: session-end.$Name - the app did not get ready in $TimeoutSeconds s." }
        if (-not (Test-Path -LiteralPath $marker -PathType Leaf)) { throw "BLOCKED: session-end.$Name - no running-session marker while the app runs." }
        $windows = [WcmSessionEnd]::Windows($process.Id)
        if ($windows.Count -eq 0) { throw "BLOCKED: session-end.$Name - the app has no top-level window." }

        $answerClock = [Diagnostics.Stopwatch]::StartNew()
        # A window that is already gone (-2) means the app is closing, which is allowed.
        if (-not $SkipQuery) {
            foreach ($hwnd in $windows) {
                $answer = [WcmSessionEnd]::Send($hwnd, 0x0011, 0, 0, 5000)
                if ($answer -eq 0) { $problems.Add('the app vetoed WM_QUERYENDSESSION (it would block shutdown)') }
                elseif ($answer -eq -1) { $problems.Add('WM_QUERYENDSESSION was not answered within 5 s') }
            }
        }
        foreach ($hwnd in $windows) {
            if ([WcmSessionEnd]::Send($hwnd, 0x0016, 1, 0, 5000) -eq -1) { $problems.Add('WM_ENDSESSION was not answered within 5 s') }
        }
        $answerMs = $answerClock.ElapsedMilliseconds
    }
    finally {
        if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue }
        $null = $process.WaitForExit(10000)
        Stop-TestLeftovers
    }

    if (Test-Path -LiteralPath $marker -PathType Leaf) { $problems.Add('the running-session marker was left; the next start would report an unclean run') }
    $text = Get-Content -LiteralPath $log.FullName -Raw -Encoding UTF8
    if ($text -notmatch 'Windows session ending') { $problems.Add('no "Windows session ending" log line') }
    $saved = [regex]::Match($text, 'Session end state saved \| elapsedMs=(\d+)')
    if (-not $saved.Success) { $problems.Add('no "Session end state saved" log line') }
    elseif ([int]$saved.Groups[1].Value -gt 2000) { $problems.Add("saving took $($saved.Groups[1].Value) ms (limit 2000)") }
    if ($text -match 'Close requested; hiding to tray') { $problems.Add('the window hid to the tray while the session ended') }
    if ($text -match 'Latest settings were not confirmed') { $problems.Add('settings were not confirmed on disk') }
    if (-not (Test-Path -LiteralPath (Join-Path $testData 'settings.json') -PathType Leaf)) { $problems.Add('settings.json was not written') }
    $savedMs = if ($saved.Success) { $saved.Groups[1].Value } else { '?' }
    [pscustomobject]@{ Id = "session-end.$Name"; Problems = $problems; Details = "answeredMs=$answerMs savedMs=$savedMs windows=$($windows.Count)" }
}

# Both Windows paths; writes SESSION-END-REPORT.txt and returns the number of failed checks.
function Invoke-SessionEndChecks {
    $lines = @("WorkChat Mini session-end check - $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", "Binary: $exe", '')
    $failed = 0
    foreach ($check in @(@{ Name = 'query-then-end'; Skip = $false }, @{ Name = 'end-only'; Skip = $true })) {
        $result = Invoke-SessionEndCheck -Name $check.Name -SkipQuery:$check.Skip
        if ($result.Problems.Count -eq 0) {
            $lines += "PASS $($result.Id) $($result.Details)"
            Write-Host "PASS $($result.Id) $($result.Details)" -ForegroundColor Green
        }
        else {
            $failed++
            $lines += "FAIL $($result.Id) $($result.Details)"
            foreach ($problem in $result.Problems) { $lines += "    | $problem"; Write-Host "FAIL $($result.Id): $problem" -ForegroundColor Red }
        }
    }
    $lines | Set-Content -LiteralPath (Join-Path $reportDir 'SESSION-END-REPORT.txt') -Encoding UTF8
    $failed
}

function Get-Percentile([double[]]$Sorted, [double]$Fraction) {
    $Sorted[[Math]::Min($Sorted.Count - 1, [int][Math]::Ceiling($Fraction * $Sorted.Count) - 1)]
}

$started = [Diagnostics.Stopwatch]::StartNew()
try {
    if ($modeName -eq 'lifecycle') {
        $failedChecks = Invoke-SessionEndChecks
        if ($failedChecks -gt 0) { Write-Host "FAILED lifecycle - $failedChecks check(s)" -ForegroundColor Red; exit 1 }
        Write-Host "PASSED lifecycle -> $(Join-Path $reportDir 'SESSION-END-REPORT.txt')" -ForegroundColor Green
        exit 0
    }

    if ($modeName -eq 'benchmark') {
        $series = [ordered]@{}
        for ($round = 1; $round -le $Rounds; $round++) {
            $run = Invoke-SelfTestProcess @('--selftest', 'benchmark')
            $parsed = Read-Report $run 'benchmark'
            Copy-Item -LiteralPath $appReport -Destination (Join-Path $reportDir "BENCHMARK-ROUND-$round.txt") -Force
            if ($parsed.Problems.Count -gt 0 -or @($parsed.Cases | Where-Object Status -ne 'PASS').Count -gt 0) {
                Show-Failure $run.Text $parsed.Cases
                throw "FAIL: benchmark round $round. $($parsed.Problems -join '; ')"
            }
            foreach ($metric in [regex]::Matches($run.Text, '(?m)^METRIC (\S+) (\S+) ([\d.;-]+)\s*$')) {
                $key = "$($metric.Groups[1].Value) [$($metric.Groups[2].Value)]"
                if (-not $series.Contains($key)) { $series[$key] = [System.Collections.Generic.List[double]]::new() }
                foreach ($value in $metric.Groups[3].Value.Split(';')) {
                    $series[$key].Add([double]::Parse($value, [Globalization.CultureInfo]::InvariantCulture))
                }
            }
            Write-Host "Benchmark round $round/$Rounds done."
        }
        $summary = @("WorkChat Mini benchmark - $Rounds round(s), offline workload, memory pressure pinned to Normal",
                     "Binary: $exe", "Time: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')",
                     'p95 is shown only for 20 or more samples.', '')
        foreach ($key in $series.Keys) {
            $sorted = [double[]]@($series[$key] | Sort-Object)
            $line = '{0,-44} n={1,-4} median={2,10:0.##}' -f $key, $sorted.Count, (Get-Percentile $sorted 0.5)
            if ($sorted.Count -ge 20) { $line += '  p95={0,10:0.##}' -f (Get-Percentile $sorted 0.95) }
            else { $line += '  min={0:0.##} max={1:0.##}' -f $sorted[0], $sorted[$sorted.Count - 1] }
            $summary += $line
        }
        $target = Join-Path $reportDir 'BENCHMARK-REPORT.txt'
        $summary | Set-Content -LiteralPath $target -Encoding UTF8
        $summary | ForEach-Object { Write-Host $_ }
        Write-Host "Report: $target"
        exit 0
    }

    $arguments = @('--selftest', $modeName)
    if ($Case) { $arguments += @('--case', $Case) }
    if ($Shuffle -ne 0) { $arguments += @('--shuffle', "$Shuffle") }
    $run = Invoke-SelfTestProcess $arguments
    $target = Join-Path $reportDir "SELFTEST-REPORT-$($Mode.ToUpperInvariant()).txt"
    Copy-Item -LiteralPath $appReport -Destination $target -Force
    $parsed = Read-Report $run $modeName
    $problems = $parsed.Problems
    if (-not $Case -and $modeName -ne 'capture') {
        foreach ($id in $requiredCases) {
            if (@($parsed.Cases | Where-Object { $_.Id -eq $id -and $_.Status -eq 'PASS' }).Count -ne 1) {
                $problems.Add("required case did not pass: $id")
            }
        }
    }
    $count = @{}
    foreach ($status in @('PASS','FAIL','SKIP','BLOCKED')) { $count[$status] = @($parsed.Cases | Where-Object Status -eq $status).Count }
    $totals = "{0} passed, {1} failed, {2} skipped, {3} blocked ({4:0} s)" -f $count.PASS, $count.FAIL, $count.SKIP, $count.BLOCKED, $started.Elapsed.TotalSeconds
    foreach ($item in @($parsed.Cases | Where-Object Status -eq 'SKIP')) { Write-Host "SKIP $($item.Id): $($item.Details)" -ForegroundColor Yellow }
    if ($count.FAIL -gt 0 -or $problems.Count -gt 0) {
        Show-Failure $run.Text $parsed.Cases
        foreach ($problem in $problems) { Write-Host "FAIL: $problem" -ForegroundColor Red }
        Write-Host "FAILED $modeName - $totals -> $target" -ForegroundColor Red
        exit 1
    }
    if ($count.BLOCKED -gt 0) {
        Show-Failure $run.Text $parsed.Cases
        Write-Host "BLOCKED $modeName - $totals -> $target" -ForegroundColor Yellow
        exit 2
    }
    # The session-end messages end the app, so they run in their own processes after the suite.
    if ($modeName -eq 'full' -and -not $Case) {
        $failedChecks = Invoke-SessionEndChecks
        if ($failedChecks -gt 0) {
            Write-Host "FAILED full - $totals; $failedChecks session-end check(s) failed" -ForegroundColor Red
            exit 1
        }
    }
    if ($modeName -eq 'capture') {
        $shots = Join-Path $reportDir 'screenshots'
        New-Item -ItemType Directory -Force -Path $shots | Out-Null
        Remove-Item -Path (Join-Path $shots '*.png') -Force   # Only this run's pictures.
        Copy-Item -Path (Join-Path $testData 'Shots\*.png') -Destination $shots -Force
        Write-Host "Screenshots (review them yourself; capturing is not a visual pass): $shots"
    }
    Write-Host "PASSED $modeName - $totals -> $target" -ForegroundColor Green
    exit 0
}
catch {
    $message = "$($_.Exception.Message)"
    Write-Host $message -ForegroundColor Red
    if ($message.StartsWith('BLOCKED')) { exit 2 }
    exit 1
}
