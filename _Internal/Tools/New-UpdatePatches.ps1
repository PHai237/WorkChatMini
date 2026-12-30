<#
  Writes small update patches from the latest published versions to a new build (see docs/ONE-CLICK-UPDATE.md).
  Every patch is applied again and compared before it is kept. The app falls back to the full package, so a
  missing patch only costs download size.
#>
param(
    [Parameter(Mandatory=$true)][string]$NewExecutable,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [Parameter(Mandatory=$true)][string]$Repository,
    [Parameter(Mandatory=$true)][string]$Tag,
    [ValidateRange(1, 10)][int]$Versions = 4
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Set-StrictMode -Version Latest
Add-Type -Path (Join-Path $PSScriptRoot '../Source/BinaryPatch.cs')
$new = (Resolve-Path -LiteralPath $NewExecutable).Path
$newHash = (Get-FileHash -LiteralPath $new -Algorithm SHA256).Hash
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$target = (Resolve-Path -LiteralPath $OutputDirectory).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ('TapplePatches-' + [guid]::NewGuid().ToString('N'))
$patches = @()
try {
    $releases = (@(& gh api "repos/$Repository/releases?per_page=12") -join "`n") | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0) { throw 'The published releases could not be listed.' }
    $older = @($releases | Where-Object { -not $_.draft -and -not $_.prerelease -and $_.tag_name -cne $Tag -and
        $_.tag_name -match '^v\d+\.\d+\.\d+$' } | Select-Object -First $Versions)
    foreach ($release in $older) {
        $version = $release.tag_name.Substring(1)
        $folder = Join-Path $work $version
        New-Item -ItemType Directory -Force -Path $folder | Out-Null
        $asset = @($release.assets | Where-Object { $_.name -ceq 'WorkChat-Update.zip' })
        if ($asset.Count -ne 1) { Write-Warning "No package for $version."; continue }
        $package = Join-Path $folder 'WorkChat-Update.zip'
        Invoke-WebRequest -Uri $asset[0].browser_download_url -OutFile $package
        $old = Join-Path $folder 'old.exe'
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead($package)
        try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('WorkChatMini.exe'), $old) }
        finally { $zip.Dispose() }
        $name = "WorkChat-From-$version.patch"
        $patch = Join-Path $target $name
        [WorkChatMini.BinaryPatch]::Create($old, $new, $patch)
        $check = Join-Path $folder 'check.exe'
        [WorkChatMini.BinaryPatch]::Apply($old, $patch, $check, 700MB, [Threading.CancellationToken]::None)
        if ((Get-FileHash -LiteralPath $check -Algorithm SHA256).Hash -cne $newHash) { throw "The patch from $version does not rebuild the new EXE." }
        $size = (Get-Item -LiteralPath $patch).Length
        # After a .NET update nearly everything differs, and the full package is as good.
        if ($size -gt (Get-Item -LiteralPath $package).Length / 2) { Remove-Item -LiteralPath $patch; Write-Host "$version`: too different"; continue }
        $patches += [ordered]@{
            baseSha256 = (Get-FileHash -LiteralPath $old -Algorithm SHA256).Hash
            url = "https://github.com/$Repository/releases/download/$Tag/$name"
            size = $size
        }
        Write-Host ("Patch from {0}: {1:N0} KB" -f $version, ($size / 1KB))
        Remove-Item -LiteralPath $folder -Recurse -Force
    }
    $result = [ordered]@{ exeSha256 = $newHash; patches = @($patches) }
    [IO.File]::WriteAllText((Join-Path $target 'patches.json'), ($result | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
} catch {
    # Half a set must not be published.
    Get-ChildItem -LiteralPath $target -File | Remove-Item -Force
    throw
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
