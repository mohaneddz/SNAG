<#
.SYNOPSIS
    Runs SNAG in dev mode: rebuilds and restarts automatically whenever src\*.cs changes.
#>
$ErrorActionPreference = 'Continue'
$root = $PSScriptRoot
$srcDir = Join-Path $root 'src'
$exe = Join-Path $root 'bin\SNAG.exe'
$buildScript = Join-Path $root 'build.ps1'

function Stop-App {
    Get-Process -Name 'SNAG' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Get-Process -Name 'SmartClipboard' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 150
}

function Get-Snapshot {
    $map = @{}
    Get-ChildItem -Path $srcDir -Filter '*.cs' -ErrorAction SilentlyContinue | ForEach-Object {
        $map[$_.FullName] = $_.LastWriteTimeUtc.Ticks
    }
    return $map
}

function Rebuild-And-Run {
    Write-Host "[dev] Rebuilding SNAG..." -ForegroundColor Cyan
    Stop-App
    try {
        & $buildScript
        if ($LASTEXITCODE -eq 0 -and (Test-Path $exe)) {
            Start-Process -FilePath $exe
            Write-Host "[dev] Running SNAG.exe ($(Get-Date -Format 'HH:mm:ss'))" -ForegroundColor Green
        } else {
            Write-Host "[dev] Build failed — waiting for next change..." -ForegroundColor Red
        }
    } catch {
        Write-Host "[dev] Build error: $_" -ForegroundColor Red
    }
}

$last = Get-Snapshot
Rebuild-And-Run
Write-Host "[dev] Watching $srcDir for changes..." -ForegroundColor Yellow

while ($true) {
    Start-Sleep -Milliseconds 500
    $curr = Get-Snapshot
    $changed = $false
    if ($curr.Count -ne $last.Count) {
        $changed = $true
    } else {
        foreach ($k in $curr.Keys) {
            if (-not $last.ContainsKey($k) -or $last[$k] -ne $curr[$k]) {
                $changed = $true
                break
            }
        }
    }
    if ($changed) {
        Start-Sleep -Milliseconds 250 # debounce rapid saves
        $last = Get-Snapshot
        Rebuild-And-Run
    }
}
