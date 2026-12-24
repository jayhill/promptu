param([string]$BaseCommit)

$ErrorActionPreference = 'Stop'
$project = 'Promptu/Promptu.csproj'
$xpath = '/Project/PropertyGroup/Version'
$version = ([xml](Get-Content -Raw $project)).SelectSingleNode($xpath).InnerText

# Require three numeric parts and optional SemVer prerelease identifiers. Keep
# build metadata out of GitHub tags and asset names.
if ($version -cnotmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$' -or ([semver]$version).ToString() -cne $version) {
    throw "Expected a release version like 1.0.0 or 1.1.0-rc.1 in $project"
}

if ($BaseCommit) {
    $previous = git show "${BaseCommit}:$project"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read $project at $BaseCommit" }
    # git show can leave a UTF-8 byte-order mark in older project files.
    $oldVersion = ([xml]($previous -join "`n").TrimStart([char]0xFEFF)).SelectSingleNode($xpath).InnerText
    if ($oldVersion -and [semver]$version -le [semver]$oldVersion) {
        throw "Release PRs must increase the version in $project (previously $oldVersion)."
    }
}

Write-Output $version
