#Requires -Version 5.1
<#
.SYNOPSIS
    Builds the AltiumMcpPlugin and AltiumMcpCli.

.PARAMETER Configuration
    Build configuration: Debug or Release (default: Release).

.PARAMETER SkipPlugin
    Skip building the plugin.

.PARAMETER SkipCli
    Skip building the CLI.

.PARAMETER SelfContained
    Publish the CLI as a self-contained executable (includes .NET 8 runtime, ~70 MB).
    When omitted, the CLI requires .NET 8 to be installed on the target machine.

.EXAMPLE
    .\Build.ps1
    .\Build.ps1 -Configuration Debug
    .\Build.ps1 -SelfContained
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug','Release')]
    [string]$Configuration = 'Release',

    [switch]$SkipPlugin,
    [switch]$SkipCli,
    [switch]$SelfContained
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot '_Shared.ps1')

$PluginDir     = Join-Path $PSScriptRoot 'AltiumMcpPlugin'
$CliDir        = Join-Path $PSScriptRoot 'AltiumMcpCli'
$PluginBin     = Join-Path $PluginDir "bin\$Configuration"
$CliPublishDir = Join-Path $CliDir 'publish'

# --- Pre-flight checks -------------------------------------------------------

Write-Header "Pre-flight checks"

if (-not $SkipPlugin) {
    $MSBuild = Find-MSBuild
    if (-not $MSBuild) {
        Write-Fail "MSBuild not found. Install Visual Studio or Build Tools, or use -SkipPlugin."
        exit 1
    }
    Write-Ok "MSBuild: $MSBuild"
}

$dotnet = Get-Command 'dotnet' -ErrorAction SilentlyContinue
if (-not $SkipCli) {
    if (-not $dotnet) {
        Write-Fail "dotnet CLI not found. Install .NET 8 SDK, or use -SkipCli."
        exit 1
    }
    Write-Ok "dotnet:  $($dotnet.Source)"
}

# --- Build plugin ------------------------------------------------------------

if (-not $SkipPlugin) {
    Write-Header "Building AltiumMcpPlugin ($Configuration)"
    Invoke-Cmd $MSBuild @(
        (Join-Path $PluginDir 'AltiumMcpPlugin.csproj')
        "/p:Configuration=$Configuration"
        '/p:Platform=AnyCPU'
        '/t:Build'
        '/v:minimal'
        '/nologo'
    )
    Write-Ok "Plugin built -> $PluginBin"
} else {
    Write-Header "Plugin build skipped"
    Write-Info "Using existing output in $PluginBin"
    if (-not (Test-Path (Join-Path $PluginBin 'AltiumMcpPlugin.dll'))) {
        Write-Fail "Plugin DLL not found in $PluginBin - build the project first."
        exit 1
    }
}

# --- Build CLI ---------------------------------------------------------------

if (-not $SkipCli) {
    Write-Header "Building AltiumMcpCli ($Configuration)"

    if (Test-Path $CliPublishDir) { Remove-Item $CliPublishDir -Recurse -Force }

    $publishArgs = @(
        'publish'
        (Join-Path $CliDir 'AltiumMcpCli.csproj')
        '-c', $Configuration
        '-o', $CliPublishDir
        '--nologo'
        '-v', 'minimal'
    )
    if ($SelfContained) {
        $publishArgs += '--self-contained', 'true', '-r', 'win-x64'
        Write-Info "Publishing self-contained (win-x64)..."
    } else {
        $publishArgs += '--self-contained', 'false'
        Write-Info "Publishing framework-dependent (requires .NET 8 on target machine)..."
    }

    Invoke-Cmd $dotnet.Source $publishArgs
    Write-Ok "CLI published -> $CliPublishDir"
} else {
    Write-Header "CLI build skipped"
    Write-Info "Using existing output in $CliPublishDir"
    if (-not (Test-Path $CliPublishDir)) {
        Write-Fail "CLI publish dir not found - build the CLI first."
        exit 1
    }
}

# --- Summary -----------------------------------------------------------------

Write-Header "Build complete"
Write-Host ""
Write-Host "  Plugin : $PluginBin"     -ForegroundColor White
Write-Host "  CLI    : $CliPublishDir" -ForegroundColor White
Write-Host ""
Write-Info "Run .\Package.ps1 to stage files into the dist\ folder."
Write-Host ""
