[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $GameDir,
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string] $Version
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'src/NijiiroScoreMod.csproj'
$projectXml = [xml](Get-Content -LiteralPath $project -Raw)
$projectVersion = [version]$projectXml.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
$artifactRoot = Join-Path $PSScriptRoot 'builds'
New-Item -ItemType Directory -Path $artifactRoot -Force | Out-Null

$previous = Get-ChildItem -LiteralPath $artifactRoot -Directory |
    Where-Object Name -Match '^v\d+\.\d+\.\d+$' |
    ForEach-Object { [version]$_.Name.Substring(1) } |
    Sort-Object -Descending |
    Select-Object -First 1
if (-not $Version) {
    $Version = if ($previous -and $previous -ge $projectVersion) {
        '{0}.{1}.{2}' -f $previous.Major, $previous.Minor, ($previous.Build + 1)
    } else {
        $projectVersion.ToString()
    }
}
if ($previous -and [version]$Version -le $previous) {
    throw "Version $Version must be greater than the latest archived version $previous."
}

$release = Join-Path $artifactRoot "v$Version"
$stage = Join-Path $artifactRoot ('.build-' + [guid]::NewGuid().ToString('N'))
dotnet build $project -c Release "-p:GameDir=$GameDir" "-p:Version=$Version" -o $stage
if ($LASTEXITCODE -ne 0) {
    throw "Nijiiro Score Mod $Version failed to build."
}

$dll = Join-Path $stage 'NijiiroScoreMod.dll'
if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
    throw "Build did not produce $dll"
}
Rename-Item -LiteralPath $dll -NewName "NijiiroScoreMod-v$Version.dll"
Get-ChildItem -LiteralPath $stage -File |
    Where-Object Name -NE "NijiiroScoreMod-v$Version.dll" |
    ForEach-Object { Remove-Item -LiteralPath $_.FullName }
Rename-Item -LiteralPath $stage -NewName "v$Version"
Write-Output (Join-Path $release "NijiiroScoreMod-v$Version.dll")
