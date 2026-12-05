# Shared by SOURCE-CHECK.ps1 and Ship-GitHub.ps1. The repository is public,
# so private audits must be refused by name even when .gitignore is bypassed
# (the publish script builds its own file inventory).
function Test-WorkChatPrivatePath {
    param([Parameter(Mandatory=$true)][string]$RelativePath)
    $path = $RelativePath.Replace([char]92, [char]47).TrimStart([char]47)
    # Document extensions only: .NET output contains System.Private.*.dll.
    return $path -match '(?i)(^|/)(WORKCHAT_AUDIT[^/]*|[^/]+\.private\.(md|txt|json))$|(^|/)private/'
}

# Publishing only copies and overwrites outside _Internal/Source, so a file deleted
# locally would stay on GitHub. retired-paths.txt names each such file exactly; folders,
# wildcards and anything outside these prefixes are refused.
function Read-WorkChatRetiredPaths {
    param([Parameter(Mandatory=$true)][string]$SourceRoot)
    $list = Join-Path $SourceRoot '_Internal/Tools/retired-paths.txt'
    if (-not (Test-Path -LiteralPath $list -PathType Leaf)) {
        throw 'Retired path list is missing: _Internal/Tools/retired-paths.txt'
    }
    $seen = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $paths = [System.Collections.Generic.List[string]]::new()
    foreach ($line in [IO.File]::ReadAllLines($list)) {
        if ($line.Length -eq 0 -or $line.StartsWith('#')) { continue }
        $segments = $line.Split([char]47)
        $unsafe = $line -cnotmatch '^(docs|_Internal/AI|_Internal/Tools)(/[A-Za-z0-9._-]+)+$' -or
                  @($segments | Where-Object { $_ -match '^\.+$' -or $_.EndsWith('.') }).Count -gt 0
        if ($unsafe) { throw "Unsafe retired path entry: $line" }
        if (-not $seen.Add($line)) { throw "Duplicate retired path entry: $line" }
        if (Test-Path -LiteralPath (Join-Path $SourceRoot $line)) {
            throw "Path is listed as retired but still exists in the source: $line"
        }
        $paths.Add($line)
    }
    return ,$paths.ToArray()
}

# Deletes only listed files that Git tracks in the given checkout. Returns what it removed.
function Remove-WorkChatRetiredFiles {
    param(
        [Parameter(Mandatory=$true)][string]$RepositoryRoot,
        [Parameter(Mandatory=$true)][AllowEmptyCollection()][string[]]$RetiredPaths
    )
    $tracked = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($entry in @(& git -C $RepositoryRoot ls-files)) { [void]$tracked.Add([string]$entry) }
    if ($LASTEXITCODE -ne 0) { throw 'Unable to list tracked files; refusing retired file cleanup.' }
    $removed = [System.Collections.Generic.List[string]]::new()
    foreach ($path in $RetiredPaths) {
        if (-not $tracked.Contains($path)) { continue }
        $target = Join-Path $RepositoryRoot $path
        if (Test-Path -LiteralPath $target -PathType Leaf) {
            if (((Get-Item -LiteralPath $target -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Symlink / reparse point rejected: $path"
            }
            Remove-Item -LiteralPath $target -Force
        }
        $removed.Add($path)
    }
    return ,$removed.ToArray()
}

# A publish must be tied to one reviewed Git commit. InventoryOnly remains usable
# for extracted source packages, but an actual publish requires a Git checkout.
function Assert-WorkChatPublishCheckpoint {
    param([string]$SourceRoot, [string[]]$Inventory, [string]$ExpectedHead = '')
    $top = (& git -C $SourceRoot rev-parse --show-toplevel 2>$null)
    if ($LASTEXITCODE -ne 0 -or -not $top -or
        [IO.Path]::GetFullPath($top).TrimEnd([char]92,[char]47) -ine $SourceRoot.TrimEnd([char]92,[char]47)) {
        throw 'Publishing requires the root of a Git checkout at a reviewed commit.'
    }
    $head = (& git -C $SourceRoot rev-parse --verify 'HEAD^{commit}')
    if ($LASTEXITCODE -ne 0 -or $head -notmatch '^[0-9a-f]{40}$') { throw 'Cannot verify source commit.' }
    if ($ExpectedHead -and $head -cne $ExpectedHead) { throw 'Source HEAD changed during publishing.' }
    & git -C $SourceRoot diff --quiet --cached HEAD --
    if ($LASTEXITCODE -ne 0) { throw 'Tracked source has staged changes; commit and review first.' }
    & git -C $SourceRoot diff --quiet --
    if ($LASTEXITCODE -ne 0) { throw 'Tracked source has unstaged changes; commit and review first.' }
    foreach ($file in $Inventory) {
        $relative = $file.Substring($SourceRoot.TrimEnd([char]92,[char]47).Length).TrimStart([char]92,[char]47).Replace([char]92,[char]47)
        $expected = (& git -C $SourceRoot rev-parse --verify "${head}:$relative" 2>$null)
        if ($LASTEXITCODE -ne 0) { throw "Inventory contains a file outside the reviewed commit: $relative" }
        $actual = (& git -C $SourceRoot hash-object --path=$relative -- $file)
        if ($LASTEXITCODE -ne 0 -or $actual -cne $expected) { throw "Inventory differs from reviewed commit: $relative" }
    }
    return $head
}
