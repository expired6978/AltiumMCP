#Requires -Version 5.1
<#
.SYNOPSIS
    Deploys AltiumMCP from the dist\ folder into Altium Designer and registers
    the extension. This script is self-contained and can be shipped as part of
    a release archive alongside the dist\ folder.

.DESCRIPTION
    Copies plugin and CLI files from dist\ (located next to this script) into
    the Altium Designer extensions directory, then ensures the extension is
    registered in ExtensionsRegistry.xml.

    The Altium installation is discovered automatically - no hardcoded GUIDs.

.PARAMETER Force
    Deploy even if Altium Designer is currently running. Altium must be
    restarted for the updated plugin to take effect.

.PARAMETER SkipPlugin
    Skip deploying the plugin files.

.PARAMETER SkipCli
    Skip deploying the CLI files.

.EXAMPLE
    .\Deploy.ps1
    .\Deploy.ps1 -Force
    .\Deploy.ps1 -SkipCli
#>
[CmdletBinding()]
param(
    [switch]$Force,
    [switch]$SkipPlugin,
    [switch]$SkipCli
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# --- Helpers -----------------------------------------------------------------

function Write-Header([string]$Text) {
    Write-Host ""
    Write-Host "  $Text" -ForegroundColor Cyan
    Write-Host "  $('-' * $Text.Length)" -ForegroundColor DarkGray
}
function Write-Ok([string]$Text)   { Write-Host "  [OK]   $Text" -ForegroundColor Green  }
function Write-Info([string]$Text) { Write-Host "  [ ]   $Text" -ForegroundColor Gray   }
function Write-Warn([string]$Text) { Write-Host "  [!!]  $Text" -ForegroundColor Yellow }
function Write-Fail([string]$Text) { Write-Host "  [ERR] $Text" -ForegroundColor Red    }

# Returns the Extensions folder of the most-recently-modified Altium Designer
# installation that has an Extensions subfolder, or $null if none found.
function Find-AltiumExtRoot {
    $altiumBase = 'C:\ProgramData\Altium'
    if (-not (Test-Path $altiumBase)) { return $null }

    $candidates = Get-ChildItem $altiumBase -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^Altium Designer \{[0-9A-Fa-f\-]+\}$' } |
        Where-Object { Test-Path (Join-Path $_.FullName 'Extensions') } |
        Sort-Object LastWriteTime -Descending

    if (-not $candidates) { return $null }

    if (@($candidates).Count -gt 1) {
        Write-Warn "Multiple Altium Designer installations found with an Extensions folder:"
        $candidates | ForEach-Object { Write-Info "  $($_.Name)" }
        Write-Info "Using most recently modified: $($candidates[0].Name)"
    }

    return Join-Path $candidates[0].FullName 'Extensions'
}

# Ensures AltiumMCP is present in ExtensionsRegistry.xml, inserting an entry
# if missing or refreshing the Path if the entry already exists.
function Update-ExtensionsRegistry([string]$RegistryPath, [string]$DeployDir) {
    [xml]$xml = Get-Content $RegistryPath -Encoding UTF8

    $existing = $xml.Extensions.Item | Where-Object { $_.HRID -eq 'AltiumMCP' }
    if ($existing) {
        $existing.Path = $DeployDir
        Write-Ok "Registry: AltiumMCP already registered - path refreshed."
    } else {
        $item = $xml.CreateElement('Item')
        $item.SetAttribute('HRID', 'AltiumMCP')
        $item.SetAttribute('Guid', '0AD61C7D-101C-48DE-B0CF-E353572AA96A')

        $oleDate = ([datetime]::Today - [datetime]'1899-12-30').TotalDays.ToString('F7')
        $fields = [ordered]@{
            Path             = $DeployDir
            Status           = '0'
            VaultGuid        = ''
            CreatedBy        = 'Altium, Inc.'
            CategoryGuid     = '793A1F67-0B22-4E01-A5DE-3176A1E8C60D'
            CategoryName     = ''
            ReadMe           = ''
            Help             = ''
            Requirements     = ''
            Title            = 'AltiumMCP'
            ShortDescription = 'Altium MCP Plugin'
            LongDescription  = 'Model Context Protocol plugin for Altium Designer'
            SmallImage       = ''
            LargeImage       = ''
            Version          = '1.0.0.0'
            VersionGuid      = 'D0E5634E-6219-4E69-94E2-2DCBB4DB97D5'
            ReleasedDate     = $oleDate
            ReleaseNotes     = ''
            DateInstalled    = $oleDate
        }
        foreach ($key in $fields.Keys) {
            $el = $xml.CreateElement($key)
            $el.InnerText = $fields[$key]
            $item.AppendChild($el) | Out-Null
        }

        $pv = $xml.CreateElement('PlatformVersions')
        foreach ($name in @('DXP', 'EDP', 'MaxDXP', 'MaxEDP')) {
            $el = $xml.CreateElement($name)
            $el.SetAttribute('BuildNumber', $(if ($name -like 'Max*') { '0.0.0.0' } else { '1.0.16.41' }))
            $pv.AppendChild($el) | Out-Null
        }
        $item.AppendChild($pv) | Out-Null

        $xml.Extensions.AppendChild($item) | Out-Null
        Write-Ok "Registry: AltiumMCP entry added."
    }

    $settings = New-Object System.Xml.XmlWriterSettings
    $settings.Indent = $true
    $settings.IndentChars = '  '
    $settings.Encoding = New-Object System.Text.UTF8Encoding($false)  # UTF-8, no BOM
    $writer = [System.Xml.XmlWriter]::Create($RegistryPath, $settings)
    try   { $xml.Save($writer) }
    finally { $writer.Flush(); $writer.Close() }
}

# --- Paths -------------------------------------------------------------------

$DistDir    = Join-Path $PSScriptRoot 'dist'
$CliDistDir = Join-Path $DistDir 'cli'

# --- Pre-flight checks -------------------------------------------------------

Write-Header "Pre-flight checks"

$altiumProcs = Get-Process -Name 'X2' -ErrorAction SilentlyContinue
if ($altiumProcs -and -not $Force) {
    Write-Warn "Altium Designer is currently running."
    Write-Warn "The deployed plugin will only take effect after restarting Altium."
    $answer = Read-Host "  Continue anyway? [y/N]"
    if ($answer -notmatch '^[Yy]') { Write-Info "Aborted."; exit 0 }
} elseif ($altiumProcs) {
    Write-Warn "Altium Designer is running - restart it after deployment to load the new plugin."
} else {
    Write-Ok "Altium Designer is not running."
}

if (-not $SkipPlugin -and -not (Test-Path (Join-Path $DistDir 'AltiumMcpPlugin.dll'))) {
    Write-Fail "dist\AltiumMcpPlugin.dll not found next to this script."
    Write-Fail "Ensure the dist\ folder is present alongside Deploy.ps1."
    exit 1
}
if (-not $SkipCli -and -not (Test-Path $CliDistDir)) {
    Write-Fail "dist\cli\ not found next to this script."
    Write-Fail "Ensure the dist\ folder is present alongside Deploy.ps1."
    exit 1
}

# --- Find Altium extensions root ---------------------------------------------

$ExtRoot = Find-AltiumExtRoot
if (-not $ExtRoot) {
    Write-Fail "No Altium Designer Extensions folder found under C:\ProgramData\Altium\"
    Write-Fail "Verify that Altium Designer is installed."
    exit 1
}
Write-Ok "Altium extensions: $ExtRoot"

$DeployDir    = Join-Path $ExtRoot 'AltiumMCP'
$CliDeployDir = Join-Path $DeployDir 'cli'

# --- Deploy files ------------------------------------------------------------

Write-Header "Deploying to $DeployDir"

New-Item -ItemType Directory -Path $DeployDir    -Force | Out-Null
New-Item -ItemType Directory -Path $CliDeployDir -Force | Out-Null

if (-not $SkipPlugin) {
    $pluginFiles = Get-ChildItem $DistDir -File
    foreach ($f in $pluginFiles) {
        Copy-Item $f.FullName -Destination (Join-Path $DeployDir $f.Name) -Force
        Write-Ok "Plugin:  $($f.Name)"
    }
}

if (-not $SkipCli) {
    $cliFiles = Get-ChildItem $CliDistDir -File
    foreach ($f in $cliFiles) {
        Copy-Item $f.FullName -Destination (Join-Path $CliDeployDir $f.Name) -Force
    }
    Write-Ok "CLI:     $($cliFiles.Count) file(s) -> $CliDeployDir"
}

# --- Update ExtensionsRegistry.xml -------------------------------------------

Write-Header "Updating ExtensionsRegistry.xml"

$registryPath = Join-Path $ExtRoot 'ExtensionsRegistry.xml'
if (Test-Path $registryPath) {
    Update-ExtensionsRegistry -RegistryPath $registryPath -DeployDir $DeployDir
} else {
    Write-Warn "ExtensionsRegistry.xml not found at $registryPath - skipping registry update."
}

# --- Summary -----------------------------------------------------------------

Write-Header "Deployment complete"
Write-Host ""
Write-Host "  Plugin : $DeployDir\AltiumMcpPlugin.dll" -ForegroundColor White
Write-Host "  CLI    : $CliDeployDir\altium-mcp.exe"   -ForegroundColor White
Write-Host ""
Write-Host "  Next steps:" -ForegroundColor Gray
Write-Host "    1. (Re)start Altium Designer." -ForegroundColor Gray
Write-Host "    2. Open a schematic or PCB and run: Extensions > Altium MCP > Run." -ForegroundColor Gray
Write-Host "    3. Launch the CLI:  $CliDeployDir\altium-mcp.exe" -ForegroundColor Gray
Write-Host ""
