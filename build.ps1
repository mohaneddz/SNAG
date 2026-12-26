<#
.SYNOPSIS
    Builds SNAG into bin\SNAG.exe.
.DESCRIPTION
    Uses the C# compiler that ships with the .NET Framework 4.x (present on every
    Windows 10/11 machine), so no SDK or Visual Studio is required.
.PARAMETER Run
    Start the app after a successful build.
#>
param([switch]$Run)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'C# compiler not found. SNAG needs the .NET Framework 4.8 (built into Windows 10/11).' }

$icon = Join-Path $root 'assets\app.ico'
if (-not (Test-Path $icon)) { & (Join-Path $root 'tools\make-icon.ps1') -Out $icon }

$bin = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $bin | Out-Null
$exe = Join-Path $bin 'SNAG.exe'
$sources = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object FullName

$cscArgs = @(
    '/nologo', '/target:winexe', '/optimize+', '/unsafe+', '/platform:anycpu', '/utf8output', '/codepage:65001',
    "/out:$exe",
    "/win32icon:$icon",
    "/win32manifest:$(Join-Path $root 'assets\app.manifest')",
    "/resource:$icon,SmartClipboard.app.ico",
    "/resource:$(Join-Path $root 'assets\emojis.tsv'),SmartClipboard.emojis.tsv",
    "/resource:$(Join-Path $root 'assets\snag-primary.png'),SmartClipboard.snag-primary.png",
    "/resource:$(Join-Path $root 'assets\snag-accent.png'),SmartClipboard.snag-accent.png",
    '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll', '/reference:System.Security.dll'
) + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed (csc exit code $LASTEXITCODE)" }
Write-Host "Built $exe" -ForegroundColor Green

if ($Run) { Start-Process $exe }
