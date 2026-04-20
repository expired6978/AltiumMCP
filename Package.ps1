#Requires -Version 5.1
<#
.SYNOPSIS
    Stages AltiumMCP build output into the dist\ folder.

.DESCRIPTION
    Copies the plugin DLL/INS/RCS and third-party dependencies, plus the
    published CLI output, into a clean dist\ directory tree ready for Deploy.ps1.

.PARAMETER Configuration
    Build configuration whose output to package: Debug or Release (default: Release).

.PARAMETER SkipPlugin
    Skip packaging the plugin files.

.PARAMETER SkipCli
    Skip packaging the CLI files.

.EXAMPLE
    .\Package.ps1
    .\Package.ps1 -Configuration Debug
    .\Package.ps1 -SkipCli
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug','Release')]
    [string]$Configuration = 'Release',

    [switch]$SkipPlugin,
    [switch]$SkipCli
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot '_Shared.ps1')

$PluginDir     = Join-Path $PSScriptRoot 'AltiumMcpPlugin'
$CliDir        = Join-Path $PSScriptRoot 'AltiumMcpCli'
$PluginBin     = Join-Path $PluginDir "bin\$Configuration"
$CliPublishDir = Join-Path $CliDir 'publish'
$DistDir       = Join-Path $PSScriptRoot 'dist'
$CliDistDir    = Join-Path $DistDir 'cli'

Write-Header "Packaging into dist\"

# --- Validate build outputs exist -------------------------------------------

if (-not $SkipPlugin -and -not (Test-Path (Join-Path $PluginBin 'AltiumMcpPlugin.dll'))) {
    Write-Fail "Plugin DLL not found in $PluginBin"
    Write-Fail "Run .\Build.ps1 first."
    exit 1
}

if (-not $SkipCli -and -not (Test-Path $CliPublishDir)) {
    Write-Fail "CLI publish dir not found: $CliPublishDir"
    Write-Fail "Run .\Build.ps1 first."
    exit 1
}

# --- (Re)create dist ---------------------------------------------------------

if (Test-Path $DistDir) { Remove-Item $DistDir -Recurse -Force }
New-Item -ItemType Directory -Path $DistDir    -Force | Out-Null
New-Item -ItemType Directory -Path $CliDistDir -Force | Out-Null

# --- Copy plugin files -------------------------------------------------------

if (-not $SkipPlugin) {
    # Include the plugin's own files and any third-party DLLs.
    # Altium/DevExpress DLLs are excluded - they are bundled with Altium Designer.
    $bundledPattern = '^(Altium\.|DevExpress\.)'
    $pluginFiles = Get-ChildItem $PluginBin -File | Where-Object {
        $_.Name -eq 'AltiumMcpPlugin.dll' -or
        $_.Name -eq 'AltiumMcpPlugin.ins' -or
        $_.Name -eq 'AltiumMcpPlugin.rcs' -or
        ($_.Extension -eq '.dll' -and $_.Name -notmatch $bundledPattern -and $_.Name -ne 'AltiumMcpPlugin.dll')
    }

    foreach ($f in $pluginFiles) {
        Copy-Item $f.FullName -Destination (Join-Path $DistDir $f.Name) -Force
        Write-Ok "Plugin:  $($f.Name)"
    }

    if ($Configuration -eq 'Debug') {
        $pdb = Join-Path $PluginBin 'AltiumMcpPlugin.pdb'
        if (Test-Path $pdb) {
            Copy-Item $pdb -Destination (Join-Path $DistDir 'AltiumMcpPlugin.pdb') -Force
            Write-Info "PDB:     AltiumMcpPlugin.pdb (debug symbols)"
        }
    }
}

# --- Copy CLI files ----------------------------------------------------------

if (-not $SkipCli) {
    $cliFiles = Get-ChildItem $CliPublishDir -File
    foreach ($f in $cliFiles) {
        Copy-Item $f.FullName -Destination (Join-Path $CliDistDir $f.Name) -Force
    }
    Write-Ok "CLI:     $($cliFiles.Count) file(s) -> dist\cli\"
}

# --- Summary -----------------------------------------------------------------

Write-Header "Packaging complete"
Write-Host ""
Write-Host "  Dist : $DistDir" -ForegroundColor White
Write-Host ""
Write-Info "Run .\Deploy.ps1 to install into Altium Designer."
Write-Host ""
