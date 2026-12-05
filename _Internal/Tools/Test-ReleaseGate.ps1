# Offline regression test for the release gate. Works on a throwaway copy of
# the source tree; never builds, pushes or touches app data.
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$work = Join-Path ([IO.Path]::GetTempPath()) ('WorkChatGate-' + [Guid]::NewGuid().ToString('N'))
$script:failures = 0

function Invoke-GateScript {
    param([string[]]$Arguments)
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $output = @(& powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File @Arguments 2>&1 |
            ForEach-Object { [string]$_ })
        return [pscustomobject]@{ Code = $LASTEXITCODE; Output = $output }
    }
    finally { $ErrorActionPreference = $previous }
}
function Invoke-SourceCheck { Invoke-GateScript @((Join-Path $work '_Internal\Tools\SOURCE-CHECK.ps1')) }
function Invoke-Inventory {
    Invoke-GateScript @((Join-Path $work '_Internal\Tools\Ship-GitHub.ps1'), '-SourceRoot', $work, '-InventoryOnly')
}
function Assert-Gate {
    param([string]$Name, [bool]$Condition)
    if ($Condition) { Write-Host "PASS: $Name" }
    else { Write-Host "FAIL: $Name" -ForegroundColor Red; $script:failures++ }
}
function Add-Probe {
    param([string]$RelativePath)
    $path = Join-Path $work $RelativePath
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path) | Out-Null
    [IO.File]::WriteAllText($path, 'probe')
    return $path
}

try {
    $rootPrefix = $root.TrimEnd([char]92, [char]47).Length
    foreach ($file in Get-ChildItem -LiteralPath $root -File -Force -Recurse) {
        $relative = $file.FullName.Substring($rootPrefix).TrimStart([char]92, [char]47)
        if ($relative -match '^(\.git|_Internal\\(Build|Releases|Reports)|_Internal\\Source\\(bin|obj))\\') { continue }
        $target = Join-Path $work $relative
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target
    }

    Assert-Gate 'clean source passes SOURCE-CHECK' ((Invoke-SourceCheck).Code -eq 0)

    foreach ($probe in @('_Internal\Source\stray.dll', '_Internal\Source\stray.exe',
                         '_Internal\Source\Assets\stray.pdb', '_Internal\Source\obj\stale.cs',
                         '_Internal\Source\bin\stale.txt')) {
        $path = Add-Probe $probe
        $result = Invoke-SourceCheck
        Assert-Gate "SOURCE-CHECK rejects $probe" ($result.Code -ne 0 -and
            ($result.Output -join "`n") -match 'Built binary or generated artifact')
        Remove-Item -LiteralPath $path
    }
    # Remove the now-empty probe folders.
    Remove-Item -LiteralPath (Join-Path $work '_Internal\Source\obj'), (Join-Path $work '_Internal\Source\bin')

    foreach ($probe in @('docs\WORKCHAT_AUDIT.md', 'docs\private\notes.md', 'docs\review.private.md',
                         '_Internal\Build\WORKCHAT_AUDIT.md')) {
        $path = Add-Probe $probe
        $check = Invoke-SourceCheck
        $inventory = Invoke-Inventory
        Assert-Gate "SOURCE-CHECK rejects private $probe" ($check.Code -ne 0 -and
            ($check.Output -join "`n") -match 'Private audit files')
        Assert-Gate "publish script rejects private $probe" ($inventory.Code -ne 0 -and
            ($inventory.Output -join "`n") -match 'Private audit files')
        Remove-Item -LiteralPath $path
    }

    $props = Join-Path $work '_Internal\Source\Directory.Build.props'
    $saved = [IO.File]::ReadAllBytes($props)
    Remove-Item -LiteralPath $props
    Assert-Gate 'SOURCE-CHECK requires redirected build output' ((Invoke-SourceCheck).Code -ne 0)
    [IO.File]::WriteAllBytes($props, $saved)

    $outputs = @('_Internal\Build\WorkChatMini.exe', '_Internal\Build\obj\generated.cs',
                 '_Internal\Build\bin\app.json', '_Internal\Releases\WorkChat-Update.zip',
                 '_Internal\Reports\selftest.json', '_Internal\Reports\selftest.txt',
                 '_Internal\Build\bin\System.Private.CoreLib.dll')
    foreach ($probe in $outputs) { [void](Add-Probe $probe) }
    Assert-Gate 'SOURCE-CHECK passes with build output outside source' ((Invoke-SourceCheck).Code -eq 0)
    $inventory = Invoke-Inventory
    $listed = @($inventory.Output)
    Assert-Gate 'publish inventory dry run succeeds' ($inventory.Code -eq 0 -and $listed.Count -ge 120)
    Assert-Gate 'inventory has no build output or test reports' (
        @($listed | Where-Object { $_ -match '^_Internal/(Build|Releases|Reports)/|(^|/)(bin|obj)/' }).Count -eq 0)
    Assert-Gate 'inventory has no binaries or archives' (
        @($listed | Where-Object { $_ -match '(?i)\.(exe|dll|pdb|zip|pfx|pem|key)$' }).Count -eq 0)
    Assert-Gate 'inventory ships Directory.Build.props and CLAUDE.md' (
        $listed -contains '_Internal/Source/Directory.Build.props' -and $listed -contains 'CLAUDE.md')

    [void](Add-Probe '.git\notes.txt')
    $inventory = Invoke-Inventory
    Assert-Gate 'a git working copy can be inventoried and .git is not published' (
        $inventory.Code -eq 0 -and @($inventory.Output | Where-Object { $_ -match '(^|/)\.git/' }).Count -eq 0)

    $path = Add-Probe 'stray-root-file.txt'
    Assert-Gate 'publish script still rejects unknown root files' ((Invoke-Inventory).Code -ne 0)
    Remove-Item -LiteralPath $path

    $retiredList = Join-Path $work '_Internal\Tools\retired-paths.txt'
    $savedList = [IO.File]::ReadAllBytes($retiredList)
    foreach ($entry in @('../outside.md', 'docs/../README.md', 'docs/*', 'docs/?.md', 'docs', 'docs/',
                         '/docs/a.md', 'C:/docs/a.md', 'docs\a.md', 'README.md', '.github/workflows/x.yml',
                         '_Internal/Source/App.xaml.cs', '_Internal/VERSION.txt', 'Docs/a.md')) {
        [IO.File]::WriteAllText($retiredList, $entry + "`r`n")
        $result = Invoke-Inventory
        Assert-Gate "retired list refuses '$entry'" ($result.Code -ne 0 -and
            ($result.Output -join "`n") -match 'Unsafe retired path')
    }
    [IO.File]::WriteAllText($retiredList, "docs/CHAT_HANDOFF.md`r`n")
    $result = Invoke-Inventory
    Assert-Gate 'a file that still exists cannot be retired' ($result.Code -ne 0 -and
        ($result.Output -join "`n") -match 'still exists')
    Assert-Gate 'SOURCE-CHECK reports a bad retired list' ((Invoke-SourceCheck).Code -ne 0)
    [IO.File]::WriteAllBytes($retiredList, $savedList)

    # Exercise the checkpoint guard in an isolated local repository.
    . (Join-Path $work '_Internal\Tools\ReleaseGate.Common.ps1')
    $checkpoint = Join-Path $work 'checkpoint-probe'
    New-Item -ItemType Directory -Path $checkpoint | Out-Null
    $tracked = Join-Path $checkpoint 'source.txt'
    [IO.File]::WriteAllText($tracked, 'reviewed')
    & git -C $checkpoint init --quiet
    & git -C $checkpoint -c user.name=Fixture -c user.email=fixture@example.invalid add source.txt
    & git -C $checkpoint -c user.name=Fixture -c user.email=fixture@example.invalid commit --quiet -m fixture
    $head = Assert-WorkChatPublishCheckpoint $checkpoint @($tracked)
    Assert-Gate 'checkpoint accepts reviewed clean content' ($head -match '^[0-9a-f]{40}$')
    $rejected = $false
    [IO.File]::WriteAllText($tracked, 'dirty')
    try { [void](Assert-WorkChatPublishCheckpoint $checkpoint @($tracked)) } catch { $rejected = $true }
    Assert-Gate 'checkpoint rejects dirty tracked content' $rejected
    & git -C $checkpoint add source.txt
    $rejected = $false
    try { [void](Assert-WorkChatPublishCheckpoint $checkpoint @($tracked)) } catch { $rejected = $true }
    Assert-Gate 'checkpoint rejects staged content' $rejected
    [IO.File]::WriteAllText($tracked, 'reviewed')
    & git -C $checkpoint add source.txt
    $untracked = Join-Path $checkpoint 'untracked.txt'
    [IO.File]::WriteAllText($untracked, 'unreviewed')
    $rejected = $false
    try { [void](Assert-WorkChatPublishCheckpoint $checkpoint @($tracked,$untracked)) } catch { $rejected = $true }
    Assert-Gate 'checkpoint rejects untracked inventory content' $rejected
    $rejected = $false
    try { [void](Assert-WorkChatPublishCheckpoint $checkpoint @($tracked) ('0' * 40)) } catch { $rejected = $true }
    Assert-Gate 'checkpoint rejects a different expected commit' $rejected

    # Deletion in a throwaway Git checkout standing in for the GitHub clone.
    . (Join-Path $work '_Internal\Tools\ReleaseGate.Common.ps1')
    $clone = Join-Path $work '.git\clone-probe'
    $kept = @('docs/keep.md', 'docs/old.md.bak.md', '_Internal/Source/App.cs', 'README.md', 'docs/untracked.md')
    $retired = @('docs/old.md', '_Internal/AI/Docs/story.md')
    foreach ($name in $kept + $retired) { [void](Add-Probe ('.git\clone-probe\' + $name)) }
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        & git -C $clone init --quiet 2>&1 | Out-Null
        & git -C $clone add -- ($kept + $retired | Where-Object { $_ -ne 'docs/untracked.md' }) 2>&1 | Out-Null
    }
    finally { $ErrorActionPreference = $previous }
    $removed = Remove-WorkChatRetiredFiles -RepositoryRoot $clone -RetiredPaths (
        $retired + @('docs/never-tracked.md', 'docs/untracked.md'))
    Assert-Gate 'retired cleanup removes exactly the listed tracked files' (
        (($removed | Sort-Object) -join '|') -ceq (($retired | Sort-Object) -join '|') -and
        @($retired | Where-Object { Test-Path -LiteralPath (Join-Path $clone $_) }).Count -eq 0)
    Assert-Gate 'retired cleanup leaves every other file' (
        @($kept | Where-Object { -not (Test-Path -LiteralPath (Join-Path $clone $_)) }).Count -eq 0)
    Assert-Gate 'an empty retired list removes nothing' (
        (Remove-WorkChatRetiredFiles -RepositoryRoot $clone -RetiredPaths @()).Count -eq 0)
}
finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}
if ($script:failures -gt 0) { Write-Host "RELEASE GATE TEST FAILED: $($script:failures)" -ForegroundColor Red; exit 1 }
Write-Host 'RELEASE GATE TEST PASS' -ForegroundColor Green
exit 0
