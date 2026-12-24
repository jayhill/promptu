param(
    [Parameter(Mandatory)][ValidateSet('x64', 'arm64')][string]$Architecture,
    [Parameter(Mandatory)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$rid = "win-$($Architecture.ToLowerInvariant())"
$version = & "$PSScriptRoot/release-version.ps1"
$machine = if ($Architecture -eq 'x64') { 'Amd64' } else { 'Arm64' }

function Assert-Architecture([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try {
        $reader = [System.Reflection.PortableExecutable.PEReader]::new($stream)
        $actual = $reader.PEHeaders.CoffHeader.Machine.ToString()
        if ($actual -ne $machine) { throw "Expected $machine in $Path, found $actual" }
    } finally {
        if ($reader) { $reader.Dispose() }
        $stream.Dispose()
    }
}

# Always publish into fresh directories. A locally run copy may contain personal profiles.
$output = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$staging = Join-Path $output ([guid]::NewGuid().ToString())
foreach ($profile in 'Compact', 'Standalone') {
    $dir = Join-Path $staging $profile
    dotnet publish Promptu/Promptu.csproj -c Release -r $rid "-p:PublishProfile=$profile" -o $dir
    if ($LASTEXITCODE -ne 0) { throw "Publishing $profile for $rid failed" }

    Assert-Architecture "$dir/Promptu.exe"
    Assert-Architecture "$dir/Common/Promptu.WpfUI.dll"
    if ($profile -eq 'Compact') {
        $assembly = "$dir/Common/ref/Promptu.dll"
        if ((Get-ChildItem $dir -File).Count -ne 1) { throw 'Unexpected loose files in compact package' }
    } else {
        $assembly = "$dir/Promptu.dll"
        Assert-Architecture "$dir/coreclr.dll"
        Assert-Architecture "$dir/PresentationFramework.dll"
    }
    Assert-Architecture $assembly
    $numericVersion = $version.Split('-')[0] + '.0'
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($assembly)
    if ($info.ProductVersion -cne $version -or $info.FileVersion -ne $numericVersion -or
        [Reflection.AssemblyName]::GetAssemblyName($assembly).Version.ToString() -ne $numericVersion) {
        throw "Version metadata for $assembly does not match $version ($numericVersion)"
    }
    $archive = Join-Path $output "promptu-$version-$rid-$($profile.ToLowerInvariant()).zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($dir, $archive)
    Write-Host "Verified $archive"
}
