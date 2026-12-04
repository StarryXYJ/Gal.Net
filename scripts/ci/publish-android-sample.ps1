[CmdletBinding()]
param(
    [Parameter(Mandatory)][Alias('Out')][string]$OutputDirectory,
    [Alias('Rid')][ValidateSet('android-arm64')][string]$RuntimeIdentifier = 'android-arm64',
    [string]$Pak,
    [string]$AndroidNdkDirectory,
    [string]$CMakePath = 'cmake',
    [string]$NinjaPath = 'ninja',
    [ValidateSet('IL', 'MonoAOT', 'AOT')][string]$Compilation = 'MonoAOT',
    [string]$Version = '0.0.0-dev.1'
)

$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw "Use a new Android publish output directory: $OutputDirectory" }
if ($Pak) {
    $Pak = [IO.Path]::GetFullPath($Pak)
    if ([IO.Path]::GetExtension($Pak) -ine '.galpak' -or !(Test-Path -LiteralPath $Pak -PathType Leaf)) { throw '-Pak must name an existing .galpak file.' }
}
if ($Version -notmatch '^\d+\.\d+\.\d+(?:-(?:dev|preview)\.\d+)?$') { throw 'Use a release or numbered dev/preview version.' }
if ([string]::IsNullOrWhiteSpace($AndroidNdkDirectory)) { $AndroidNdkDirectory = $env:ANDROID_NDK_ROOT }
if ([string]::IsNullOrWhiteSpace($AndroidNdkDirectory) -or !(Test-Path -LiteralPath (Join-Path $AndroidNdkDirectory 'build/cmake/android.toolchain.cmake'))) {
    throw 'Android NDK r28+ is required. Pass -AndroidNdkDirectory or set ANDROID_NDK_ROOT.'
}

New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
$logs = Join-Path $OutputDirectory 'logs'
New-Item -ItemType Directory -Path $logs | Out-Null
$steps = [Collections.Generic.List[object]]::new()

function Invoke-AndroidDotNet([string]$Name, [string[]]$Arguments) {
    $log = Join-Path $logs "$Name.log"
    & dotnet @Arguments *> $log
    $exitCode = $LASTEXITCODE
    $steps.Add([ordered]@{ name = $Name; command = "dotnet $($Arguments -join ' ')"; exitCode = $exitCode; log = $log })
    if ($exitCode -ne 0) {
        $tail = Get-Content -LiteralPath $log -Tail 80 | Out-String
        throw "Android step '$Name' failed with exit code $exitCode. Log: $log`n$tail"
    }
}

function Test-AndroidContentContracts([string]$HeadlessProject, [string]$ContentRoot, [string]$AndroidProject, [string]$Rid, [bool]$VerifyPublished = $false) {
    $inspectionLog = Join-Path $logs 'inspect-gametestcase.log'
    & dotnet run --project $HeadlessProject --configuration Release --no-launch-profile --no-build --no-restore -- game inspect $ContentRoot *> $inspectionLog
    if ($LASTEXITCODE -ne 0) { throw "Could not inspect exported GameTestCase content. Log: $inspectionLog" }
    $inspection = Get-Content -LiteralPath $inspectionLog -Raw | ConvertFrom-Json
    if (!$inspection.success -or !$inspection.data.contractFiles) { throw 'GameTestCase export did not report its contract closure.' }
    $androidProjectDirectory = Split-Path -Parent $AndroidProject
    $contractRoots = @((Join-Path $androidProjectDirectory "bin/Release/net10.0-android/$Rid"))
    if ($VerifyPublished -and $Compilation -ne 'AOT') {
        $contractRoots += @((Join-Path $androidProjectDirectory "obj/Release/net10.0-android/$Rid/linked"),
            (Join-Path $androidProjectDirectory "obj/Release/net10.0-android/$Rid/linked/shrunk"))
    }
    $contractRoots = @($contractRoots | Where-Object { Test-Path -LiteralPath $_ -PathType Container })
    if ($VerifyPublished -and $Compilation -eq 'AOT') {
        $snapshot = Join-Path $androidProjectDirectory "obj/Release/net10.0-android/$Rid/galnet-aot-contracts"
        if (!(Test-Path -LiteralPath $snapshot -PathType Container)) { throw 'Native AOT compiler contract snapshot is missing.' }
        $contractRoots += $snapshot
    }
    if (!$contractRoots.Count) { throw 'Android publish did not retain a managed contract input directory.' }
    $verified = @()
    foreach ($entry in $inspection.data.contractFiles) {
        $name = [IO.Path]::GetFileName($entry.path)
        if ($name -ne $entry.path) { throw "Invalid contract path in exported GameTestCase: $($entry.path)" }
        foreach ($root in $contractRoots) {
            $candidate = Join-Path $root $name
            if (!(Test-Path -LiteralPath $candidate -PathType Leaf)) { throw "Android runtime contract is missing: $candidate" }
            $hash = (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($hash -cne $entry.sha256 -or (Get-Item -LiteralPath $candidate).Length -ne $entry.size) {
                throw "Android runtime contract differs from GameTestCase: $name in $root"
            }
            $verified += [ordered]@{ path = "$([IO.Path]::GetRelativePath($repoRoot, $candidate).Replace('\', '/'))"; sha256 = $hash; size = (Get-Item -LiteralPath $candidate).Length }
        }
    }
    return [ordered]@{ content = $ContentRoot; projectId = $inspection.data.projectId; inspectionLog = $inspectionLog; contracts = $verified }
}

function New-GameTestCaseExportSource([string]$ContractSource) {
    $source = Join-Path $repoRoot 'GameTestCase'
    $staging = Join-Path $OutputDirectory 'game-source/GameTestCase'
    New-Item -ItemType Directory -Path $staging | Out-Null
    foreach ($name in @('Assets', 'Buildin', 'Graph', 'I18n', 'Presets', 'settings.json')) {
        $item = Join-Path $source $name
        if (!(Test-Path -LiteralPath $item)) { continue }
        Copy-Item -LiteralPath $item -Destination (Join-Path $staging $name) -Recurse -Force
    }
    $contracts = Join-Path $staging 'Contracts'
    New-Item -ItemType Directory -Path $contracts -Force | Out-Null
    foreach ($name in @('GalNet.Core.dll', 'GalNet.Contracts.Builtins.dll', 'GalNet.Project.Contracts.dll')) {
        $sourceFile = Join-Path $ContractSource $name
        if (!(Test-Path -LiteralPath $sourceFile -PathType Leaf)) { throw "Android contract build is missing $sourceFile." }
        Copy-Item -LiteralPath $sourceFile -Destination (Join-Path $contracts $name)
    }
    return $staging
}

try {
    $sdk = (& dotnet --version).Trim()
    $expectedSdk = (Get-Content -LiteralPath (Join-Path $repoRoot 'global.json') -Raw | ConvertFrom-Json).sdk.version
    if ($sdk -ne $expectedSdk) { throw "SDK must be exactly $expectedSdk; got $sdk." }

    $headless = Join-Path $repoRoot 'src/Editor/GalNet.Editor.Headless/GalNet.Editor.Headless.csproj'
    $android = Join-Path $repoRoot 'src/Samples/GalNet.Sample.CrossPlatform/GalNet.Sample.CrossPlatform.Android/GalNet.Sample.CrossPlatform.Android.csproj'
    $contentOutput = Join-Path $OutputDirectory 'content'
    $properties = @(
        '-p:Configuration=Release',
        "-p:RuntimeIdentifier=$RuntimeIdentifier",
        "-p:GalNetAndroidCompilation=$Compilation",
        "-p:PublishAot=$($Compilation -eq 'AOT')",
        "-p:UseMonoRuntime=$($Compilation -ne 'AOT')",
        "-p:RunAOTCompilation=$($Compilation -eq 'MonoAOT')",
        '-p:AndroidEnableProfiledAot=false',
        '-p:EnableGameDebugging=false',
        '-p:EnableLaunchArguments=false',
        '-p:CopyOutputSymbolsToPublishDirectory=false',
        '-p:GalNetBuildMiniaudio=false',
        "-p:GalNetAndroidNdkDirectory=$AndroidNdkDirectory",
        "-p:GalNetCMakePath=$CMakePath",
        "-p:GalNetNinjaPath=$NinjaPath",
        "-p:Version=$Version",
        '-p:ContinuousIntegrationBuild=true',
        '-p:NuGetAudit=false',
        '-p:UseSharedCompilation=false',
        '-m:1',
        '-nr:false'
    )
    # The committed Android lock graph carries both supported ABIs. Restore the
    # graph without an RID override, then use the singular RID only when
    # building/publishing the preview APK. The Android project mirrors that
    # singular RID to RuntimeIdentifiers during the no-restore build so VLC
    # assets remain architecture-specific without rewriting the locked graph.
    $restoreProperties = @(
        '-p:Configuration=Release',
        "-p:GalNetAndroidCompilation=$Compilation",
        "-p:PublishAot=$($Compilation -eq 'AOT')",
        "-p:UseMonoRuntime=$($Compilation -ne 'AOT')",
        "-p:RunAOTCompilation=$($Compilation -eq 'MonoAOT')",
        '-p:EnableGameDebugging=false',
        '-p:EnableLaunchArguments=false',
        '-p:NuGetAudit=false',
        '-m:1',
        '-nr:false'
    )

    Invoke-AndroidDotNet 'restore-headless' @('restore', $headless, '--locked-mode', '-p:Configuration=Release', "-p:Version=$Version", '-p:NuGetAudit=false', '-m:1', '-nr:false')
    Invoke-AndroidDotNet 'build-headless' @('build', $headless, '-c', 'Release', '--no-restore', "-p:Version=$Version", '-p:ContinuousIntegrationBuild=true', '-p:UseSharedCompilation=false', '-m:1', '-nr:false')
    if ($Compilation -eq 'AOT') {
        $properties += @('-p:GalNetEmitAotContracts=true', '-p:RestorePackagesWithLockFile=false', '-p:RestoreLockedMode=false')
        $restoreProperties += @("-p:RuntimeIdentifier=$RuntimeIdentifier", "-p:RuntimeIdentifiers=$RuntimeIdentifier", '-p:RestorePackagesWithLockFile=false', '-p:RestoreLockedMode=false')
    }
    Invoke-AndroidDotNet 'restore-android' (@('restore', $android) + $restoreProperties + $(if ($Compilation -ne 'AOT') { @('--locked-mode') }))
    Invoke-AndroidDotNet 'build-android-contracts' (@('build', $android, '-c', 'Release', '--no-restore') + $properties)
    $androidContractDirectory = Join-Path (Split-Path -Parent $android) "bin/Release/net10.0-android/$RuntimeIdentifier"
    $galpak = $Pak
    if (!$galpak) {
        $exportSource = New-GameTestCaseExportSource $androidContractDirectory
        Invoke-AndroidDotNet 'export-gametestcase' @('run', '--project', $headless, '--configuration', 'Release', '--no-launch-profile', '--no-build', '--no-restore',
            '--', 'export', $exportSource, '--output', $contentOutput)
        $exportReport = Get-Content -LiteralPath (Join-Path $logs 'export-gametestcase.log') -Raw | ConvertFrom-Json
        $galpak = [IO.Path]::GetFullPath([string]$exportReport.data.packagePath)
        $relativeGalpak = [IO.Path]::GetRelativePath($contentOutput, $galpak)
        if ([string]::IsNullOrWhiteSpace($galpak) -or [IO.Path]::IsPathRooted($relativeGalpak) -or $relativeGalpak -eq '..' -or $relativeGalpak.StartsWith("..$([IO.Path]::DirectorySeparatorChar)") -or [IO.Path]::GetExtension($galpak) -cne '.galpak' -or !(Test-Path -LiteralPath $galpak -PathType Leaf)) {
            throw "GameTestCase export did not produce a galpak under $contentOutput."
        }
    }
    $installedContent = Join-Path $OutputDirectory 'installed-content'
    Invoke-AndroidDotNet 'install-gametestcase' @('run', '--project', $headless, '--configuration', 'Release', '--no-launch-profile', '--no-build', '--no-restore',
        '--', 'galpak', 'install', $galpak, '--output', $installedContent)

    $binding = Test-AndroidContentContracts $headless $installedContent $android $RuntimeIdentifier
    Invoke-AndroidDotNet 'check-video-profile' @('run', '--project', $headless, '--configuration', 'Release', '--no-launch-profile', '--no-build', '--no-restore', '--', 'video-check', '--content', $galpak, '--work', (Join-Path $OutputDirectory 'video-check'))
    $videoCheck = Get-Content -LiteralPath (Join-Path $logs 'check-video-profile.log') -Raw | ConvertFrom-Json
    if (!$videoCheck.success -or $videoCheck.data.videoProfile -notin @('none', 'basic', 'extended', 'full')) { throw 'Video profile check did not return a valid profile.' }
    $publishProperties = @($properties) + @("-p:GalNetGamePackage=$galpak", '-p:GalNetPlayerMode=Bound', "-p:GalNetBoundProjectId=$($binding.projectId)")
    $publish = Join-Path $OutputDirectory 'publish'
    Invoke-AndroidDotNet 'publish-android' (@('publish', $android, '-c', 'Release', '--no-restore', '-o', $publish) + $publishProperties)
    $contractVerification = Test-AndroidContentContracts $headless $installedContent $android $RuntimeIdentifier $true
    $apks = @(Get-ChildItem -LiteralPath $publish -Filter '*-Signed.apk' -File -Recurse)
    if ($apks.Count -ne 1) { throw "Expected exactly one signed Android APK, found $($apks.Count) under $publish." }

    $verification = Join-Path $OutputDirectory 'android-package-verification.json'
    & python (Join-Path $repoRoot 'features/F-20261029-05-cross-platform-applications/probes/mobile/verify-android-package.py') $apks[0].FullName $galpak '--abi' 'arm64-v8a' '--compilation' $Compilation '--video-profile' $videoCheck.data.videoProfile '--output' $verification
    if ($LASTEXITCODE -ne 0) { throw "Android package verification failed: $verification" }
    [ordered]@{
        passed = $true
        preview = $true
        runtimeIdentifier = $RuntimeIdentifier
        gameDebugging = $false
        boundProjectId = $binding.projectId
        gameTestCaseBundled = !$Pak
        compilation = $Compilation
        monoAot = $Compilation -eq 'MonoAOT'
        selfContained = $true
        publicDotnetRuntimeRequired = $false
        apk = $apks[0].FullName
        content = $galpak
        contractVerification = $contractVerification
        packageVerification = $verification
        sdkVersion = $sdk
        steps = @($steps)
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'android-publish.json') -Encoding utf8
}
catch {
    [ordered]@{
        passed = $false
        preview = $true
        runtimeIdentifier = $RuntimeIdentifier
        error = $_.Exception.Message
        steps = @($steps)
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'android-publish.json') -Encoding utf8
    throw
}
