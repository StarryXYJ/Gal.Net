[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$sampleProject = Join-Path $repositoryRoot 'src/Samples/GalNet.Sample.CrossPlatform/GalNet.Sample.CrossPlatform.Desktop/GalNet.Sample.CrossPlatform.Desktop.csproj'
$sampleOutput = Join-Path $repositoryRoot "src/Samples/GalNet.Sample.CrossPlatform/GalNet.Sample.CrossPlatform.Desktop/bin/$Configuration/net10.0"
$destination = Join-Path $repositoryRoot 'out/Contracts'

& dotnet build $sampleProject -c $Configuration -m:1
if ($LASTEXITCODE -ne 0) { throw 'Sample build failed; no contracts exported.' }
New-Item -ItemType Directory -Path $destination -Force | Out-Null
foreach ($name in @('GalNet.Core.dll', 'GalNet.Contracts.Builtins.dll', 'GalNet.Project.Contracts.dll')) {
    $source = Join-Path $sampleOutput $name
    if (!(Test-Path -LiteralPath $source -PathType Leaf)) { throw "Sample output is missing $source." }
    Copy-Item -LiteralPath $source -Destination $destination -Force
}
Write-Host "Contracts exported to: $destination"
Write-Host 'Close the Editor project, copy these DLLs to its Contracts directory, then reopen it.'
Write-Host "Matching App: $(Join-Path $sampleOutput 'GalNet.Sample.CrossPlatform.Desktop.exe')"
