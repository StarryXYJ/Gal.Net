[CmdletBinding()]
param(
    [ValidateSet('All', 'Format', 'BuildTest')][string]$Stage = 'All',
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [string]$OutputRoot,
    [switch]$Coverage,
    [switch]$FixFormat
)

$ErrorActionPreference = 'Stop'
if ($FixFormat -and $Stage -ne 'Format') { throw '-FixFormat requires -Stage Format.' }
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Join-Path $PSScriptRoot 'Common.ps1')
if (!$OutputRoot) { $OutputRoot = Join-Path $repo "out/ci/$([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))-$([guid]::NewGuid().ToString('N').Substring(0, 8))" }
$OutputRoot = [IO.Path]::GetFullPath($OutputRoot)
New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:AVALONIA_TELEMETRY_OPTOUT = '1'
$results = [Collections.Generic.List[object]]::new()
$previousCI = $env:CI
$env:CI = 'true'
$succeeded = $false
$totalTimer = [Diagnostics.Stopwatch]::StartNew()

function Invoke-Check([string]$Name, [string[]]$Arguments, [switch]$ContinueOnFailure) {
    $log = Join-Path $OutputRoot "$Name.log"
    Write-Host "[$Name] dotnet $($Arguments -join ' ')"
    $timer = [Diagnostics.Stopwatch]::StartNew()
    & dotnet @Arguments *> $log
    $code = $LASTEXITCODE
    $results.Add([ordered]@{ name = $Name; exitCode = $code; log = $log; elapsedSeconds = $timer.Elapsed.TotalSeconds })
    if ($code -ne 0) {
        Get-Content -LiteralPath $log -Tail 65 | Write-Host
        if ($ContinueOnFailure) { Write-Warning "CI check '$Name' failed ($code). Full log: $log"; return }
        throw "CI check '$Name' failed ($code). Full log: $log"
    }
    Get-Content -LiteralPath $log -Tail 3 | Write-Host
}

Push-Location $repo
try {
    $expected = [version](Get-Content global.json -Raw | ConvertFrom-Json).sdk.version
    $actual = (& dotnet --version).Trim()
    $actualVersion = $null
    $validVersion = [version]::TryParse($actual, [ref]$actualVersion)
    $sameFeatureBand = $validVersion -and $actualVersion.Major -eq $expected.Major -and
        $actualVersion.Minor -eq $expected.Minor -and [math]::Floor($actualVersion.Build / 100) -eq [math]::Floor($expected.Build / 100)
    if ($LASTEXITCODE -ne 0 -or !$sameFeatureBand -or $actualVersion -lt $expected) {
        throw "Expected .NET SDK $expected or a later patch in the same feature band; selected $actual."
    }
    $guardRoot = Join-Path $OutputRoot "guards-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
    $guardLog = Join-Path $OutputRoot 'release-guards.log'
    $guardTimer = [Diagnostics.Stopwatch]::StartNew()
    & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'Test-ReleaseGuards.ps1') -OutputRoot $guardRoot *> $guardLog
    $guardCode = $LASTEXITCODE
    $results.Add([ordered]@{ name = 'release-guards'; exitCode = $guardCode; log = $guardLog; elapsedSeconds = $guardTimer.Elapsed.TotalSeconds })
    if ($guardCode -ne 0) { throw "Release guard checks failed. Log: $guardLog" }
    $planTimer = [Diagnostics.Stopwatch]::StartNew()
    $planLog = Join-Path $OutputRoot 'release-plan.log'
    & (Join-Path $PSScriptRoot 'Test-ReleasePlan.ps1') -OutputRoot (Join-Path $OutputRoot 'release-plan') *> $planLog
    $results.Add([ordered]@{ name = 'release-plan'; exitCode = 0; log = $planLog; elapsedSeconds = $planTimer.Elapsed.TotalSeconds })
    $solution = New-DesktopSolutionFilter -Path (Join-Path $OutputRoot 'desktop.slnf')
    # Configuration affects the Sample and integration restore graphs. Use it in every phase.
    Invoke-Check 'restore' @('restore', $solution, '--locked-mode', "-p:Configuration=$Configuration", '-m:1', '-nr:false')
    # Formatting is an explicit local action, never a build or release gate.
    if ($Stage -eq 'Format') {
        $formatArguments = @($solution, '--no-restore', '--verbosity', 'quiet')
        if (!$FixFormat) { $formatArguments += '--verify-no-changes' }
        Invoke-Check 'whitespace' (@('format', 'whitespace') + $formatArguments)
        Invoke-Check 'imports' (@('format', 'style') + $formatArguments + @('--diagnostics', 'IDE0005'))
    }
    if ($Stage -in @('All', 'BuildTest')) {
        Invoke-Check 'build' @('build', $solution, '-c', $Configuration, '--no-restore', '-m:1', '-nr:false', '-p:UseSharedCompilation=false')
        # ProjectContractSource resolves an application project's Debug TargetDir.
        # Release tests exercise that real path and need the fixture built there.
        if ($Configuration -ne 'Debug') {
            Invoke-Check 'build-schema-a-debug' @('build', 'test/Fixtures/SchemaA/SchemaA.csproj', '-c', 'Debug', '--no-restore', '-m:1', '-nr:false', '-p:UseSharedCompilation=false')
        }
        $projects = @(Get-DesktopProjects | Where-Object { $_ -match '^test/GalNet\.[^/]+\.Tests/|^test/GalNet\.IntegrationTests/' } | Sort-Object)
        if ($projects.Count -lt 14) { throw "Unexpected test project count: $($projects.Count)." }
        foreach ($project in $projects) {
            $name = [IO.Path]::GetFileNameWithoutExtension($project)
            $arguments = @('test', $project, '-c', $Configuration, '--no-build', '--no-restore', '--logger', "trx;LogFileName=$name.trx", '--results-directory', (Join-Path $OutputRoot 'test-results'))
            if ($Coverage) { $arguments += '--collect:XPlat Code Coverage' }
            Invoke-Check $name $arguments -ContinueOnFailure
        }
        $failed = @($results | Where-Object { $_.exitCode -ne 0 })
        if ($failed.Count) { throw "Failed CI checks: $(($failed | ForEach-Object name) -join ', '). Evidence: $OutputRoot" }
    }
    $succeeded = $true
}
finally {
    $sourceCommit = (& git rev-parse HEAD).Trim()
    $report = [ordered]@{ schemaVersion = 2; passed = $succeeded; stage = $Stage; configuration = $Configuration; sourceCommit = $sourceCommit; elapsedSeconds = $totalTimer.Elapsed.TotalSeconds; checks = @($results.ToArray()); completedUtc = [DateTime]::UtcNow.ToString('O') }
    $report | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $OutputRoot 'ci-results.json') -Encoding utf8
    $env:CI = $previousCI
    Pop-Location
    Write-Host "CI evidence: $OutputRoot"
}
