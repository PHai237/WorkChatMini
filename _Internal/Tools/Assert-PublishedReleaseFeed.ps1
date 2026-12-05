# Read-only verification before deploying an existing release feed from main.
param(
    [Parameter(Mandatory=$true)][string]$SourceRunId,
    [Parameter(Mandatory=$true)][string]$FeedDirectory
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($SourceRunId -notmatch '^\d+$') { throw 'Invalid source run ID.' }
$repository = 'PHai237/WorkChatMini'
function Read-GitHub([string]$Endpoint) {
    $json = @(& gh api $Endpoint)
    if ($LASTEXITCODE -ne 0) { throw "GitHub query failed: $Endpoint" }
    return ($json -join "`n" | ConvertFrom-Json)
}
$run = Read-GitHub "repos/$repository/actions/runs/$SourceRunId"
if ($run.path -ne '.github/workflows/release-windows.yml' -or $run.status -ne 'completed' -or
    $run.repository.full_name -ne $repository -or $run.event -notin @('push','workflow_dispatch')) {
    throw 'Artifact source is not a completed release workflow from this repository.'
}
$jobs = Read-GitHub "repos/$repository/actions/runs/$SourceRunId/jobs?per_page=100"
$build = @($jobs.jobs | Where-Object { $_.name -eq 'build-test-release' -and $_.conclusion -eq 'success' })
if ($build.Count -ne 1 -or @($build[0].steps | Where-Object {
    $_.name -eq 'Publish GitHub Release assets (after tests)' -and $_.conclusion -eq 'success'
}).Count -ne 1) { throw 'Source run did not successfully validate and publish release assets.' }
$feed = Get-Content -LiteralPath (Join-Path $FeedDirectory 'latest.json') -Raw | ConvertFrom-Json
if ($feed.version -notmatch '^\d+\.\d+\.\d+$' -or $feed.packageSha256 -notmatch '^[a-fA-F0-9]{64}$' -or
    $feed.packageUrl -cne "https://github.com/$repository/releases/download/v$($feed.version)/WorkChat-Update.zip") {
    throw 'Invalid release feed fields.'
}
$release = Read-GitHub "repos/$repository/releases/tags/v$($feed.version)"
$latest = Read-GitHub "repos/$repository/releases/latest"
$tag = Read-GitHub "repos/$repository/git/ref/tags/v$($feed.version)"
if ($release.draft -or $release.prerelease -or $release.id -ne $latest.id -or
    $tag.object.type -ne 'commit' -or $tag.object.sha -cne $run.head_sha) {
    throw 'Feed must match the current published release and exact source commit.'
}
$asset = @($release.assets | Where-Object { $_.name -eq 'latest.json' })
$checksum = @($release.assets | Where-Object { $_.name -eq 'checksums-sha256.txt' })
if ($asset.Count -ne 1 -or $checksum.Count -ne 1) { throw 'Release feed or checksums asset missing.' }
function Read-PublishedText([string]$Url) {
    $content = (Invoke-WebRequest -Uri $Url -UseBasicParsing).Content
    if ($content -is [byte[]]) { return [Text.Encoding]::UTF8.GetString($content) }
    return [string]$content
}
$published = Read-PublishedText $asset[0].browser_download_url | ConvertFrom-Json
foreach ($name in @('version','packageUrl','packageSha256')) {
    if ($published.$name -cne $feed.$name) { throw "Feed differs from published asset: $name" }
}
$localSignature = ''
$publishedSignature = ''
if ($null -ne $feed.PSObject.Properties['signature']) { $localSignature = [string]$feed.signature }
if ($null -ne $published.PSObject.Properties['signature']) { $publishedSignature = [string]$published.signature }
if ($localSignature -cne $publishedSignature) { throw 'Feed signature differs from release.' }
$checksums = Read-PublishedText $checksum[0].browser_download_url
if ($checksums -notmatch "(?im)^$($feed.packageSha256)\s+WorkChat-Update\.zip\s*$") {
    throw 'Feed hash differs from published package checksums.'
}
Write-Host "VERIFIED: v$($feed.version), source=$($run.head_sha), run=$SourceRunId"
