#Requires -Version 7.0
<#
.SYNOPSIS
    Builds and packages HCalc for Windows 11 x64.

.DESCRIPTION
    Runs the Core test suite, publishes HCalc.App self-contained for win-x64,
    zips the publish output and compiles installer/HCalc.iss with Inno Setup.
    Everything lands in <repo>\artifacts:

        HCalc-<version>-win-x64.zip     portable publish output
        HCalc-Setup-<version>.exe       Inno Setup installer

    The script resolves every path from its own location, so it can be run
    from any working directory.

.PARAMETER Version
    Version string to stamp into the publish output and the installer.

.PARAMETER IsccPath
    Full path to the Inno Setup compiler (ISCC.exe).

.EXAMPLE
    pwsh build/release.ps1 -Version 0.1.0
#>
[CmdletBinding()]
param(
    [string] $Version = '0.1.0',
    [string] $IsccPath = 'D:\Dev\KBBackLight\.tools\InnoSetup\ISCC.exe'
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$artifactsDir = Join-Path $repoRoot 'artifacts'
$publishDir = Join-Path $artifactsDir 'publish'
$zipPath = Join-Path $artifactsDir "HCalc-$Version-win-x64.zip"
$setupPath = Join-Path $artifactsDir "HCalc-Setup-$Version.exe"
$issPath = Join-Path $repoRoot 'installer\HCalc.iss'
$testProject = Join-Path $repoRoot 'tests\HCalc.Core.Tests'
$appProject = Join-Path $repoRoot 'src\HCalc.App'

Write-Host "HCalc $Version" -ForegroundColor Cyan
Write-Host "  repo      : $repoRoot"
Write-Host "  artifacts : $artifactsDir"

# 0. Clean staging folder so nothing stale is packaged.
if (Test-Path -LiteralPath $artifactsDir) {
    Write-Host '==> Cleaning artifacts folder'
    Remove-Item -LiteralPath $artifactsDir -Recurse -Force
}
New-Item -ItemType Directory -Path $artifactsDir -Force | Out-Null

# 1. Tests.
Write-Host '==> dotnet test'
& dotnet test $testProject -c Release
if ($LASTEXITCODE -ne 0) {
    throw "dotnet test failed with exit code $LASTEXITCODE."
}

# 2. Self-contained publish for win-x64.
Write-Host '==> dotnet publish'
& dotnet publish $appProject -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:Version=$Version -o $publishDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

# 3. Zip the publish output. The files sit at the root of the archive, so
#    extracting it yields the runnable app directly.
Write-Host '==> Compressing publish output'
Compress-Archive -Path (Join-Path $publishDir '*') -DestinationPath $zipPath -CompressionLevel Optimal -Force

# 4. Compile the installer.
if (-not (Test-Path -LiteralPath $IsccPath -PathType Leaf)) {
    throw "Inno Setup compiler not found at '$IsccPath'. Install Inno Setup or pass -IsccPath <full path to ISCC.exe>."
}
if (-not (Test-Path -LiteralPath $issPath -PathType Leaf)) {
    throw "Inno Setup script not found at '$issPath'."
}
Write-Host '==> Inno Setup'
& $IsccPath "/DAppVersion=$Version" "/DSourceDir=$publishDir" "/O$artifactsDir" $issPath
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compilation failed with exit code $LASTEXITCODE."
}

# 5. Assert the artifacts and report them.
Write-Host ''
Write-Host 'Release artifacts:' -ForegroundColor Green
foreach ($artifact in @($zipPath, $setupPath)) {
    if (-not (Test-Path -LiteralPath $artifact -PathType Leaf)) {
        throw "Expected release artifact was not produced: $artifact"
    }
    $item = Get-Item -LiteralPath $artifact
    Write-Host ("  {0}  ({1:N1} MB)" -f $item.FullName, ($item.Length / 1MB))
}
