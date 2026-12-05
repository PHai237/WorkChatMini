# Publishes this checked source to the EXISTING public WorkChatMini repository.
# Does not build locally, alter the installed WorkChat app, or touch Story data.
param(
    [Parameter(Mandatory=$true)][string]$SourceRoot,
    # Offline dry run: print the publish inventory and stop before any network use.
    [switch]$InventoryOnly
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# This BAT runs in an interactive terminal. Never launch Git/gh's `less`
# pager: it shows `(END)` and blocks the publish confirmation prompt.
$env:GIT_PAGER = 'cat'
$env:GH_PAGER = 'cat'
$env:PAGER = 'cat'
$root = [IO.Path]::GetFullPath($SourceRoot)
$repository = 'PHai237/WorkChatMini'
$version = (Get-Content -LiteralPath (Join-Path $root '_Internal/VERSION.txt') -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Release version must be x.y.z without a preview suffix.' }
. (Join-Path $PSScriptRoot 'ReleaseGate.Common.ps1')
if (-not (Test-Path -LiteralPath (Join-Path $root '.github/workflows/release-windows.yml') -PathType Leaf)) {
    throw 'Run PUSH.bat only from the extracted WorkChat.zip source root.'
}
# Explicit allowlist. Never publish local .git or user data, even if placed in this folder.
$allowedRoots = @('.github','_Internal','docs','.gitattributes','.gitignore','AGENTS.md','CLAUDE.md',
                  'README.md','BUILD.bat','AUTO-TEST.bat','SOURCE-CHECK.bat','PUSH.bat',
                  'RESOURCE-BENCHMARK.md','RESOURCE-REPORT.bat')
# Root metadata must be present, rather than silently disappearing at publish.
$requiredMetadata = @('AGENTS.md', '.gitattributes', '.gitignore')
foreach ($name in $requiredMetadata) {
    if (-not (Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf)) {
        throw "Required publish metadata missing from source: $name"
    }
}
# A local .git is tolerated so a working copy can publish; it is never in the inventory.
$unexpected = @(Get-ChildItem -LiteralPath $root -Force | Where-Object { $_.Name -ne '.git' -and $_.Name -notin $allowedRoots })
if ($unexpected.Count -gt 0) { throw ('Unexpected files at source root: ' + (($unexpected | ForEach-Object Name) -join ', ')) }
$allowedExts = @('.cs','.xaml','.csproj','.md','.ps1','.bat','.txt','.json','.yml','.yaml','.ico','.png','.iss','.manifest')
# .NET may return an empty Extension for dotfiles. Explicitly admit only
# the two known root dotfiles, rather than allowing arbitrary dotfiles.
$allowedRootDotfiles = @((Join-Path $root '.gitattributes'), (Join-Path $root '.gitignore'))
# The one MSBuild file admitted by exact path (.props is otherwise not published).
$allowedExactFiles = $allowedRootDotfiles + (Join-Path $root '_Internal\Source\Directory.Build.props')
$reportsDir = (Join-Path $root '_Internal\Reports') + '\'
$files = @(Get-ChildItem -LiteralPath $root -File -Force -Recurse | Where-Object {
    $_.FullName -notmatch '[\\/](\.git|bin|obj|Build|Releases|Logs|CrashReports)[\\/]' -and
    -not $_.FullName.StartsWith($reportsDir, [StringComparison]::OrdinalIgnoreCase) -and
    ($_.Extension -in $allowedExts -or $_.FullName -in $allowedExactFiles) -and
    $_.Name -notin @('desktop.ini','Thumbs.db')
})
if ($files.Count -lt 120) { throw 'Source package looks incomplete. Publishing stopped.' }
$inventoryPaths = @($files | ForEach-Object { $_.FullName })
foreach ($name in $requiredMetadata) {
    if ($inventoryPaths -notcontains (Join-Path $root $name)) {
        throw "Required publish metadata excluded from source inventory: $name"
    }
}
# Scan the whole tree (not only the filtered inventory) before anything leaves
# this PC: the preflight branch is as public as main.
$rootPrefix = $root.TrimEnd([char]92, [char]47).Length
$private = @(Get-ChildItem -LiteralPath $root -File -Force -Recurse | ForEach-Object {
    $_.FullName.Substring($rootPrefix).TrimStart([char]92, [char]47)
} | Where-Object { $_ -notmatch '^\.git[\\/]' -and (Test-WorkChatPrivatePath $_) })
if ($private.Count -gt 0) { throw ('Private audit files must stay outside the source tree: ' + ($private -join ', ')) }
$retiredPaths = Read-WorkChatRetiredPaths -SourceRoot $root
if ($InventoryOnly) {
    $files | ForEach-Object { $_.FullName.Substring($rootPrefix).TrimStart([char]92, [char]47).Replace([char]92, [char]47) } | Sort-Object
    return
}
$sourceHead = Assert-WorkChatPublishCheckpoint -SourceRoot $root -Inventory $inventoryPaths
Write-Host "Reviewed source commit: $sourceHead" -ForegroundColor Cyan
$confirmedHead = (Read-Host 'Type the full reviewed source commit SHA to continue').Trim()
if ($confirmedHead -cne $sourceHead) { throw 'Source checkpoint was not confirmed; publishing stopped.' }
if (-not $InventoryOnly) {
    foreach ($name in @('gh','git')) {
        if (-not (Get-Command $name -ErrorAction SilentlyContinue)) { throw "Missing $name. Install Git and GitHub CLI first." }
    }
    & gh auth status
    if ($LASTEXITCODE -ne 0) { throw 'GitHub CLI login missing: run gh auth login first.' }
}
$repoWork = Join-Path ([IO.Path]::GetTempPath()) ('WorkChatShip-' + [Guid]::NewGuid().ToString('N'))
$preflightBranch = ''
$preflightPushed = $false
$preflightOutcomeVerified = $false

# Isolate API result parsing so its empty/malformed cases can be tested offline.
. (Join-Path $PSScriptRoot 'Ship-GitHub.RunDiscovery.ps1')

# A rejected Git transport response does not prove a ref was not created.
# Match the exact SHA on the remote before deciding success or failure.
function Assert-RemoteRefAfterPush {
    param(
        [Parameter(Mandatory=$true)][string]$BranchName,
        [Parameter(Mandatory=$true)][string]$ExpectedSha,
        [Parameter(Mandatory=$true)][string]$Description
    )
    $refName = "refs/heads/$BranchName"
    $pushCode = 1
    $originalPreference = $ErrorActionPreference
    try {
        # Windows PowerShell 5.1 turns native stderr into error records even
        # when Git is only reporting progress. Restore normal error handling
        # immediately afterward. A failed push is checked by remote SHA.
        $ErrorActionPreference = 'Continue'
        & git -C $repoWork push --porcelain origin "HEAD:$refName" 2>&1 | ForEach-Object { Write-Host ([string]$_) }
        $pushCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $originalPreference }

    $observedSha = ''
    $remoteQueryCode = 1
    for ($check = 0; $check -lt 6; $check++) {
        # Reading the server ref is authoritative: no force push, no guessing
        # from local branches, and no assumption that upload failure = failure.
        $remoteLines = @(& git -C $repoWork ls-remote --refs origin $refName)
        $remoteQueryCode = $LASTEXITCODE
        $observedSha = ''
        if ($remoteQueryCode -eq 0 -and $remoteLines.Count -eq 1) {
            $fields = ([string]$remoteLines[0]).Trim() -split '\s+'
            if ($fields.Count -ge 2 -and $fields[1] -eq $refName) {
                $observedSha = $fields[0]
            }
        }
        if ($observedSha -eq $ExpectedSha) { break }
        if ($check -lt 5) { Start-Sleep -Seconds 2 }
    }
    if ($observedSha -ne $ExpectedSha) {
        throw ("$Description was NOT verified on GitHub. gitExit=$pushCode " +
               "lsRemoteExit=$remoteQueryCode remoteSha=$observedSha " +
               "expectedSha=$ExpectedSha. Stop safely; do not force push.")
    }
    if ($pushCode -ne 0) {
        Write-Warning ("Git reported exit $pushCode but remote '$refName' points to " +
                       "the EXACT expected SHA $ExpectedSha. Continuing safely.")
    }
    Write-Host "REMOTE SHA VERIFIED: $refName = $ExpectedSha" -ForegroundColor Green
}
try {
    Write-Host "Cloning $repository into a temporary directory..."
    & gh repo clone $repository $repoWork -- --quiet
    if ($LASTEXITCODE -ne 0) { throw 'Could not clone repository. Check gh auth and permissions.' }
    $branch = (& git -C $repoWork branch --show-current).Trim()
    if ($branch -ne 'main') { throw "Expected main branch; found '$branch'." }
    $dirty = @(& git -C $repoWork status --porcelain)
    if ($dirty.Count -gt 0) { throw 'Fresh repository checkout is unexpectedly dirty.' }
    foreach ($file in $files) {
        if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Symlink / reparse point rejected: $($file.FullName)"
        }
        $rel = $file.FullName.Substring($root.TrimEnd([char]92, [char]47).Length).TrimStart([char]92, [char]47)
        if ($rel -match '(^|[\\/])\.env(?:\.|$)|(?i)\.(?:key|pem|pfx|p12|zip|exe|dll)$') {
            throw "Sensitive or binary file in source: $rel"
        }
        $target = Join-Path $repoWork $rel
        $targetDir = Split-Path -Parent $target
        if (-not (Test-Path -LiteralPath $targetDir)) { New-Item -ItemType Directory -Force -Path $targetDir | Out-Null }
        Copy-Item -LiteralPath $file.FullName -Destination $target -Force
    }
    # Recheck both the original tree and the bytes actually copied before any push.
    [void](Assert-WorkChatPublishCheckpoint -SourceRoot $root -Inventory $inventoryPaths -ExpectedHead $sourceHead)
    foreach ($file in $files) {
        $rel = $file.FullName.Substring($root.TrimEnd([char]92, [char]47).Length).TrimStart([char]92, [char]47).Replace([char]92, [char]47)
        $expected = (& git -C $root rev-parse --verify "${sourceHead}:$rel")
        $copied = Join-Path $repoWork $rel
        $actual = (& git -C $root hash-object --path=$rel -- $copied)
        if ($LASTEXITCODE -ne 0 -or $actual -cne $expected) { throw "Copied file differs from reviewed commit: $rel" }
    }
    # The shipped source tree is authoritative for _Internal/Source.
    # Merely copying a slimmer Core package over the GitHub checkout leaves
    # compiled old AI Story .cs files behind. Those orphan files are still
    # included by the SDK-style csproj and break the Windows compile.
    # Prune ONLY tracked source files in the temporary clone, never AppData,
    # the installed app, or files outside _Internal/Source.
    $expectedSource = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in $files) {
        $relativePath = $file.FullName.Substring($root.TrimEnd([char]92, [char]47).Length).TrimStart([char]92, [char]47)
        $gitPath = $relativePath.Replace([char]92, [char]47)
        if ($gitPath.StartsWith('_Internal/Source/', [StringComparison]::OrdinalIgnoreCase)) {
            [void]$expectedSource.Add($gitPath)
        }
    }
    if ($expectedSource.Count -lt 45) {
        throw "Source file manifest incomplete ($($expectedSource.Count) files); refusing to prune GitHub source."
    }
    $trackedSource = @(& git -C $repoWork ls-files -- '_Internal/Source')
    if ($LASTEXITCODE -ne 0) { throw 'Unable to list tracked GitHub source files; refusing source cleanup.' }
    $removedLegacySource = [System.Collections.Generic.List[string]]::new()
    foreach ($trackedFile in $trackedSource) {
        $gitPath = ([string]$trackedFile).Trim()
        if (-not $gitPath.StartsWith('_Internal/Source/', [StringComparison]::Ordinal)) { continue }
        if ($expectedSource.Contains($gitPath)) { continue }
        $staleFile = Join-Path $repoWork ($gitPath.Replace([char]47, [IO.Path]::DirectorySeparatorChar))
        if (Test-Path -LiteralPath $staleFile -PathType Leaf) {
            Remove-Item -LiteralPath $staleFile -Force
        }
        $removedLegacySource.Add($gitPath)
    }
    if ($removedLegacySource.Count -gt 0) {
        Write-Host "Pruned $($removedLegacySource.Count) obsolete tracked source files from temporary GitHub checkout." -ForegroundColor Cyan
        foreach ($old in @($removedLegacySource | Select-Object -First 12)) {
            Write-Host "  REMOVE $old" -ForegroundColor DarkGray
        }
    }
    # Files retired outside _Internal/Source are removed by exact listed path only.
    $removedRetired = Remove-WorkChatRetiredFiles -RepositoryRoot $repoWork -RetiredPaths $retiredPaths
    if ($removedRetired.Count -gt 0) {
        Write-Host "Removing $($removedRetired.Count) retired files from temporary GitHub checkout." -ForegroundColor Cyan
    }
    # Validate source inventory after staging. No stale Story .cs file may
    # remain in the compiler's default glob, even if the repository had it
    # previously. This is not a blanket git clean and never touches AppData.
    # Remove only obsolete top-level developer BATs from the old release bridge.
    foreach ($obsolete in @('INSTALL-APP.bat','RESTORE-PREVIOUS.bat','UPDATE-NOW.bat',
                           'FIRST-AND-LAST-LOCAL-BUILD.bat','PUBLISH-GITHUB-ONCE.bat')) {
        $old = Join-Path $repoWork $obsolete
        if (Test-Path -LiteralPath $old -PathType Leaf) { Remove-Item -LiteralPath $old -Force }
    }
    & git -C $repoWork add -A
    if ($LASTEXITCODE -ne 0) { throw 'git add failed' }
    $retiredLeft = @(& git -C $repoWork ls-files | Where-Object { $retiredPaths -ccontains $_ })
    if ($retiredLeft.Count -gt 0) { throw ('Retired files survived the cleanup: ' + ($retiredLeft -join ', ')) }
    # Validate the actual index before preflight: copied != staged.
    $metadataInGit = @(& git -C $repoWork ls-files --cached -- 'AGENTS.md' '.gitattributes' '.gitignore')
    if ($LASTEXITCODE -ne 0) { throw 'Unable to verify staged source metadata.' }
    foreach ($name in $requiredMetadata) {
        if ($metadataInGit -notcontains $name) {
            throw "Required metadata missing from staged Git index: $name"
        }
    }
    Write-Host 'GIT METADATA VERIFIED: AGENTS.md, .gitattributes, .gitignore' -ForegroundColor Green
    $staged = @(& git -C $repoWork diff --cached --name-only)
    $stagedSource = @(& git -C $repoWork ls-files -- '_Internal/Source')
    if ($LASTEXITCODE -ne 0) { throw 'Cannot verify staged source inventory.' }
    foreach ($trackedFile in $stagedSource) {
        $gitPath = ([string]$trackedFile).Trim()
        if (-not $expectedSource.Contains($gitPath)) {
            throw "Obsolete tracked source survived the cleanup: $gitPath. Refusing preflight."
        }
    }
    if ($stagedSource.Count -ne $expectedSource.Count) {
        throw "Staged source inventory mismatch: GitHub=$($stagedSource.Count), package=$($expectedSource.Count). Refusing preflight."
    }
    Write-Host "CORE SOURCE SYNC VERIFIED: $($stagedSource.Count) source files match package." -ForegroundColor Green
    if ($staged.Count -eq 0) {
        $checkedOutVersion = (& git -C $repoWork show 'HEAD:_Internal/VERSION.txt').Trim()
        if ($LASTEXITCODE -ne 0 -or $checkedOutVersion -ne $version) {
            throw "No staged changes but GitHub checkout version is $checkedOutVersion (expected $version)."
        }
        Write-Host "GitHub already contains the $version source. Skipping commit; you can still request the release workflow." -ForegroundColor Green
    }
    $unsafe = @($staged | Where-Object { $_ -match '(?i)(^|/)(\.env(?:\.|$)|[^/]+\.(exe|dll|zip|pfx|pem|key)|[^/]+\.secrets\.json$|Logs|CrashReports)(/|$)' })
    if ($unsafe.Count -gt 0) { throw ('Refusing sensitive/generated files: ' + ($unsafe -join ', ')) }
    Write-Host "Version: $version | Staged changes: $($staged.Count)" -ForegroundColor Cyan
    if ($staged.Count -gt 0) {
        Write-Host 'Changes to publish (pager disabled):' -ForegroundColor Cyan
        & git --no-pager -C $repoWork diff --cached --stat
        if ($LASTEXITCODE -ne 0) { throw 'Could not summarize staged changes.' }
    }
    Write-Host 'This will first compile source on Windows in a temporary branch, then publish ONLY if it passes.' -ForegroundColor Yellow
    $ok = (Read-Host 'Type YES to continue').Trim()
    if ($ok -cne 'YES') { throw 'Cancelled. You must type YES in capitals. No new workflow was started.' }
    # Validate even when there are no new staged files: an unchanged source
    # might have failed last time, and never deserves a release without compile.
    $hasSourceChanges = $staged.Count -gt 0
    # Push to a disposable branch first. A REAL Windows WPF compile must pass
    # before this exact commit reaches main or starts a release. Static
    # SOURCE-CHECK.bat alone cannot catch CS0176/CS0104 semantic errors.
    $preflightBranch = 'workchat-preflight/v' + $version + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 10)
    & git -C $repoWork checkout -b $preflightBranch
    if ($LASTEXITCODE -ne 0) { throw 'Could not create temporary preflight branch.' }
    if ($hasSourceChanges) {
        & git -C $repoWork commit -m "WorkChat $version - Windows compile preflight"
        if ($LASTEXITCODE -ne 0) { throw 'Git commit failed. Set git user.name/email once if needed.' }
    }
    $testedSha = (& git -C $repoWork rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or !$testedSha) { throw 'Could not determine preflight commit SHA.' }
    Write-Host 'Uploading to temporary validation branch (main is unchanged)...' -ForegroundColor Cyan
    # GitHub sometimes reports "fatal error in commit_refs" AFTER the ref was
    # successfully created. Never treat the git exit code alone as the truth.
    # Verify the exact commit SHA on remote; do not accept any different ref.
    Assert-RemoteRefAfterPush -BranchName $preflightBranch -ExpectedSha $testedSha -Description 'Windows preflight branch'
    $preflightPushed = $true
    Write-Host 'Waiting for Windows compile preflight. No local .NET SDK needed.' -ForegroundColor Cyan
    $preflightRunId = $null
    $preflightWorkflow = 'WorkChat Mini - Windows Compile Preflight'
    $encodedBranch = [uri]::EscapeDataString($preflightBranch)
    $runsApi = "repos/$repository/actions/runs?branch=$encodedBranch&event=push&per_page=100"
    $apiFailures = 0
    for ($attempt = 0; $attempt -lt 90; $attempt++) {
        # A temporary HTTP 502/503 from GitHub does not mean that Actions
        # failed to start. Retry discovery as well as status polling.
        $pollPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $runsJson = @(& gh api $runsApi 2>&1)
            $apiExitCode = $LASTEXITCODE
        }
        finally { $ErrorActionPreference = $pollPreference }
        $discoveryError = ''
        if ($apiExitCode -ne 0) {
            $discoveryError = "GitHub Actions run listing returned exit $apiExitCode"
        }
        else {
            try {
                $runsText = $runsJson -join "`n"
                $preflightRunId = Find-WorkChatPreflightRunId -Json $runsText -ExpectedSha $testedSha -ExpectedWorkflowName $preflightWorkflow
            }
            catch { $discoveryError = "Unverifiable run listing: $($_.Exception.Message)" }
        }
        if ($discoveryError) {
            $apiFailures++
            Write-Warning "$discoveryError ($apiFailures/18); retrying, main unchanged."
            if ($apiFailures -ge 18) {
                throw "Cannot VERIFY GitHub preflight run listing because the GitHub API is unavailable. main remains unchanged; the temporary branch is retained."
            }
        }
        else { $apiFailures = 0 }
        if ($preflightRunId) { break }
        Start-Sleep -Seconds 6
    }
    if (-not $preflightRunId) {
        throw 'GitHub did not start Windows compile preflight. main is unchanged. Check Actions settings.'
    }
    Write-Host "Windows preflight run: https://github.com/$repository/actions/runs/$preflightRunId"
    # Do NOT use `gh run watch --exit-status` as the release gate. `gh run
    # watch` can exit nonzero on a transient GitHub API 502 even while the
    # compile job remains queued/running. Poll authoritative run status instead.
    $runEndpoint = "repos/$repository/actions/runs/$preflightRunId"
    $runOutcome = $null
    $consecutiveApiFailures = 0
    $maxConsecutiveApiFailures = 18
    $lastReportedPreflightStatus = ''
    # Ask at most once every 20 seconds. One workflow is already running;
    # repeated status queries do NOT recompile it or speed up GitHub runners.
    # 90 polls x 20 seconds retains the existing ~30-minute safety window.
    for ($poll = 0; $poll -lt 90; $poll++) {
        $statusPreference = $ErrorActionPreference
        try {
            # Windows PowerShell 5.1 may turn native stderr into ErrorRecords.
            # Capture it without short-circuiting our retry logic.
            $ErrorActionPreference = 'Continue'
            $runJsonLines = @(& gh api $runEndpoint 2>&1)
            $statusExitCode = $LASTEXITCODE
        }
        finally { $ErrorActionPreference = $statusPreference }
        $responseProblem = ''
        if ($statusExitCode -ne 0) {
            $responseProblem = "GitHub API command returned exit $statusExitCode"
        }
        else {
            try {
                $runOutcome = Get-WorkChatPreflightRunState `
                    -Json ($runJsonLines -join "`n") `
                    -ExpectedRunId ([string]$preflightRunId) `
                    -ExpectedSha $testedSha `
                    -ExpectedWorkflowName $preflightWorkflow
            }
            catch {
                $runOutcome = $null
                $responseProblem = "Unverifiable GitHub API response: $($_.Exception.Message)"
            }
        }
        if ($responseProblem) {
            $consecutiveApiFailures++
            if ($consecutiveApiFailures -eq 1) {
                Write-Warning "GitHub API temporarily unavailable; retrying quietly. Preflight result still UNKNOWN; main unchanged."
            }
            if ($consecutiveApiFailures -ge $maxConsecutiveApiFailures) {
                throw "Cannot VERIFY Windows preflight after repeated GitHub API errors (run $preflightRunId). main remains unchanged. Check the run URL and retry later."
            }
        }
        else {
            if ($consecutiveApiFailures -gt 0) {
                Write-Host 'GitHub API connection restored.' -ForegroundColor DarkCyan
            }
            $consecutiveApiFailures = 0
            if ($runOutcome.State -eq 'Passed') {
                $preflightOutcomeVerified = $true
                break
            }
            if ($runOutcome.State -eq 'Failed') {
                $preflightOutcomeVerified = $true
                Write-Host "GitHub preflight concluded '$($runOutcome.Conclusion)' (run $preflightRunId)." -ForegroundColor Red
                # Logs are diagnostic only. Failure to fetch logs cannot change
                # the authoritative terminal status we just verified.
                $logPreference = $ErrorActionPreference
                try {
                    $ErrorActionPreference = 'Continue'
                    & gh run view $preflightRunId --repo $repository --log-failed 2>&1 | ForEach-Object { Write-Host ([string]$_) }
                }
                catch { Write-Warning "Could not retrieve failed-job logs: $($_.Exception.Message)" }
                finally { $ErrorActionPreference = $logPreference }
                throw "Windows compile preflight concluded '$($runOutcome.Conclusion)' (run $preflightRunId). main remains unchanged."
            }
            if ($runOutcome.Status -ne $lastReportedPreflightStatus) {
                $lastReportedPreflightStatus = $runOutcome.Status
                Write-Host "Windows preflight: $lastReportedPreflightStatus (run $preflightRunId). Waiting for GitHub; no duplicate build started." -ForegroundColor DarkCyan
            }
        }
        # No tight-loop polling: GitHub Actions queueing is outside our control.
        if ($poll -lt 89) { Start-Sleep -Seconds 20 }
    }
    if (-not $preflightOutcomeVerified) {
        throw "Windows preflight still unverified after 30 minutes (run $preflightRunId). GitHub may be queued or delayed. main remains unchanged; check the run URL before retrying PUSH."
    }
    Write-Host 'WINDOWS COMPILE PREFLIGHT PASSED.' -ForegroundColor Green
    if ($hasSourceChanges) {
        Write-Host 'Publishing only this tested commit to main...' -ForegroundColor Green
        # Non-force fast-forward push fails if main moved meanwhile. Never erase
        # another contributor's commits or silently ship untested content.
        Assert-RemoteRefAfterPush -BranchName 'main' -ExpectedSha $testedSha -Description 'verified main promotion'
    }
    # Verify the *remote* branch points at the newly pushed commit. Do not
    # mistake a successful local commit / queued workflow for published source.
    $localSha = (& git -C $repoWork rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or !$localSha) { throw 'Cannot resolve local pushed commit.' }
    $remoteRef = @(& git -C $repoWork ls-remote origin refs/heads/main)
    if ($LASTEXITCODE -ne 0 -or $remoteRef.Count -ne 1) { throw 'Cannot verify GitHub main after push.' }
    $remoteSha = ($remoteRef[0] -split '\s+')[0]
    if ($remoteSha -ne $localSha) {
        throw "GitHub main verification failed: remote=$remoteSha; pushed=$localSha. Do not run update yet."
    }
    # Confirm the actual version file hosted by GitHub, not merely the local copy.
    $encoded = (& gh api "repos/$repository/contents/_Internal/VERSION.txt?ref=main" --jq '.content')
    if ($LASTEXITCODE -ne 0 -or !$encoded) { throw 'GitHub version file cannot be read after push.' }
    # PowerShell binds -replace inside a method argument list as an extra argument.
    # Compute the cleaned Base64 string separately: FromBase64String takes ONE string.
    $cleanBase64 = (($encoded -join '') -replace '\s', '')
    $remoteVersion = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($cleanBase64)).Trim()
    if ($remoteVersion -ne $version) {
        throw "GitHub still serves $remoteVersion but this package is $version. Publish verification FAILED."
    }
    Write-Host "VERIFIED GITHUB MAIN VERSION: $remoteVersion | commit $remoteSha" -ForegroundColor Green
    Write-Host 'Source pushed and verified. Requesting GitHub Windows build...' -ForegroundColor Green
    & gh workflow run release-windows.yml --repo $repository --ref main
    if ($LASTEXITCODE -ne 0) { throw 'Push succeeded, but starting workflow failed. Run it manually from GitHub Actions.' }
    Write-Host "DONE: GitHub MAIN SOURCE is $version, workflow requested (NOT YET BUILT)." -ForegroundColor Green
    Write-Host 'Watch https://github.com/PHai237/WorkChatMini/actions' -ForegroundColor Green
    Write-Host 'After ALL jobs pass, open WorkChat > More > Updates > Check.'
}
catch {
    # Keep the real cause visible even when the cleanup phase runs afterward.
    Write-Host ("PUSH FAILED before cleanup: " + $_.Exception.Message) -ForegroundColor Red
    throw
}
finally {
    # Git writes routine progress to stderr even on success. Windows PowerShell
    # 5.1 can promote redirected native stderr to NativeCommandError when
    # ErrorActionPreference is Stop. Cleanup must NEVER hide the original error.
    # If GitHub never provided a terminal status (for example prolonged 502),
    # retain the disposable branch for inspection. Removing it while a job is
    # running makes diagnosing/resuming the incident much harder.
    if ($preflightPushed -and (-not $preflightOutcomeVerified)) {
        Write-Warning "Preserving preflight branch ${preflightBranch}: GitHub run result not verified. main was NOT promoted."
    }
    if ($preflightPushed -and $preflightOutcomeVerified -and $preflightBranch -and (Test-Path -LiteralPath $repoWork)) {
        $cleanupExitCode = 1
        $originalErrorPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            & git -C $repoWork push --quiet origin ":refs/heads/$preflightBranch" 2>&1 | Out-Null
            $cleanupExitCode = $LASTEXITCODE
        }
        catch {
            # A failed attempt to remove a disposable branch is nonfatal.
            Write-Host ("Temporary branch cleanup warning: " + $_.Exception.Message) -ForegroundColor Yellow
        }
        finally {
            $ErrorActionPreference = $originalErrorPreference
        }
        if ($cleanupExitCode -ne 0) {
            Write-Warning "Could not delete temporary branch $preflightBranch; remove it from GitHub when convenient."
        }
    }
    if (Test-Path -LiteralPath $repoWork) {
        Remove-Item -LiteralPath $repoWork -Recurse -Force -ErrorAction SilentlyContinue
    }
}
