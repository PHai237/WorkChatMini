# Shared by SOURCE-CHECK.ps1 and Ship-GitHub.ps1. The repository is public,
# so private audits must be refused by name even when .gitignore is bypassed
# (the publish script builds its own file inventory).
function Test-WorkChatPrivatePath {
    param([Parameter(Mandatory=$true)][string]$RelativePath)
    $path = $RelativePath.Replace([char]92, [char]47).TrimStart([char]47)
    # Document extensions only: .NET output contains System.Private.*.dll.
    return $path -match '(?i)(^|/)(WORKCHAT_AUDIT[^/]*|[^/]+\.private\.(md|txt|json))$|(^|/)private/'
}
