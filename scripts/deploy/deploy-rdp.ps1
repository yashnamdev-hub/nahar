<#
.SYNOPSIS
    Deploys Nahar Developers DMS (Angular Frontend, .NET 10 API, and optional Python OCR service)
    onto a Windows Server (IIS + NSSM) from a GitHub Actions self-hosted runner.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$FrontendSource,

    [Parameter(Mandatory = $true)]
    [string]$ApiSource,

    [Parameter(Mandatory = $false)]
    [string]$OcrSource = "",

    [Parameter(Mandatory = $true)]
    [string]$FrontendTarget,

    [Parameter(Mandatory = $true)]
    [string]$ApiTarget,

    [Parameter(Mandatory = $false)]
    [string]$OcrTarget = "C:\inetpub\wwwroot\nahar\ocr-service",

    [Parameter(Mandatory = $false)]
    [string]$FrontendAppPool = "",

    [Parameter(Mandatory = $false)]
    [string]$ApiAppPool = "",

    [Parameter(Mandatory = $false)]
    [string]$OcrServiceName = "",

    [switch]$DeployFrontend = $true,
    [switch]$DeployApi = $true,
    [switch]$DeployOcr = $false,
    [switch]$UpdateOcrDeps = $false
)

$ErrorActionPreference = "Stop"

function Invoke-RobocopySync {
    param(
        [string]$Source,
        [string]$Destination,
        [string[]]$ExtraArgs = @()
    )

    if (-not (Test-Path $Destination)) {
        New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    }

    $args = @($Source, $Destination, "/MIR", "/R:5", "/W:3", "/NP", "/NFL", "/NDL") + $ExtraArgs
    & robocopy @args
    $code = $LASTEXITCODE
    $global:LASTEXITCODE = 0

    if ($code -ge 8) {
        throw "robocopy failed syncing '$Source' -> '$Destination' with exit code $code"
    }
    Write-Host "Synced '$Source' -> '$Destination' (robocopy exit code: $code)"
}

function Stop-IisAppPoolSafe {
    param([string]$PoolName)
    if ([string]::IsNullOrWhiteSpace($PoolName)) { return }

    $appcmd = "$env:SystemRoot\System32\inetsrv\appcmd.exe"
    if (-not (Test-Path $appcmd)) {
        Write-Warning "IIS appcmd.exe not found; skipping AppPool stop for '$PoolName'."
        return
    }

    try {
        $state = & $appcmd list apppool "$PoolName" /text:state 2>$null
        $exit = $LASTEXITCODE
        $global:LASTEXITCODE = 0
        if ($exit -ne 0) {
            Write-Warning "Cannot query IIS AppPool '$PoolName' (exit $exit, likely running as NETWORK SERVICE without IIS admin rights). Falling back to app_offline.htm."
            return
        }

        if ($state -eq "Started") {
            Write-Host "Stopping IIS AppPool '$PoolName'..."
            & $appcmd stop apppool /apppool.name:"$PoolName" 2>$null | Out-Null
            $global:LASTEXITCODE = 0

            for ($i = 0; $i -lt 15; $i++) {
                Start-Sleep -Seconds 2
                $cur = & $appcmd list apppool "$PoolName" /text:state 2>$null
                $global:LASTEXITCODE = 0
                if ($cur -eq "Stopped") {
                    Write-Host "IIS AppPool '$PoolName' stopped."
                    return
                }
            }
            Write-Warning "IIS AppPool '$PoolName' did not confirm Stopped within 30s; proceeding with app_offline.htm."
        } else {
            Write-Host "IIS AppPool '$PoolName' state is '$state'."
        }
    } catch {
        Write-Warning "Skipping appcmd stop for '$PoolName': $_"
    }
}

function Start-IisAppPoolSafe {
    param([string]$PoolName)
    if ([string]::IsNullOrWhiteSpace($PoolName)) { return }

    $appcmd = "$env:SystemRoot\System32\inetsrv\appcmd.exe"
    if (-not (Test-Path $appcmd)) { return }

    try {
        Write-Host "Starting IIS AppPool '$PoolName'..."
        & $appcmd start apppool /apppool.name:"$PoolName" 2>$null | Out-Null
        $global:LASTEXITCODE = 0
    } catch {
        Write-Warning "Could not start IIS AppPool '$PoolName': $_"
    }
}

$appOfflinePath = Join-Path $ApiTarget "app_offline.htm"
$placedAppOffline = $false

try {
    if ($DeployFrontend) {
        Write-Host "=== Deploying Angular Frontend ==="
        Stop-IisAppPoolSafe -PoolName $FrontendAppPool
        Invoke-RobocopySync -Source $FrontendSource -Destination $FrontendTarget
    }

    if ($DeployApi) {
        Write-Host "=== Deploying .NET 10 Web API ==="
        Stop-IisAppPoolSafe -PoolName $ApiAppPool

        # Place app_offline.htm so AspNetCoreModuleV2 gracefully unloads MC.DMS.Api.exe/DLLs
        # even when the runner runs as NT AUTHORITY\NETWORK SERVICE without appcmd admin rights.
        if (Test-Path $ApiTarget) {
            "<!DOCTYPE html><html><body><h3>Nahar Developers DMS is updating. Please refresh in a few seconds.</h3></body></html>" |
                Set-Content -Path $appOfflinePath -Encoding UTF8
            $placedAppOffline = $true
            Start-Sleep -Seconds 4
        }

        # Preserve server-side runtime folders, app_offline.htm, and production/dev secret files
        Invoke-RobocopySync `
            -Source $ApiSource `
            -Destination $ApiTarget `
            -ExtraArgs @("/XD", "Uploads", "logs", "/XF", "app_offline.htm", "appsettings.Production.json", "appsettings.Development.json")

        # Ensure runtime directories exist
        foreach ($dir in @("Uploads", "logs")) {
            $full = Join-Path $ApiTarget $dir
            if (-not (Test-Path $full)) {
                New-Item -ItemType Directory -Path $full -Force | Out-Null
            }
        }

        # Write appsettings.Production.json from GitHub Secret if provided
        if (-not [string]::IsNullOrWhiteSpace($env:APPSETTINGS_PRODUCTION_JSON)) {
            $prodConfigPath = Join-Path $ApiTarget "appsettings.Production.json"
            $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
            [System.IO.File]::WriteAllText($prodConfigPath, $env:APPSETTINGS_PRODUCTION_JSON, $utf8NoBom)
            Write-Host "Updated '$prodConfigPath' from APPSETTINGS_PRODUCTION_JSON secret."
        } else {
            $prodConfigPath = Join-Path $ApiTarget "appsettings.Production.json"
            if (-not (Test-Path $prodConfigPath)) {
                Write-Warning "No '$prodConfigPath' found and APPSETTINGS_PRODUCTION_JSON secret is empty! Create appsettings.Production.json in '$ApiTarget' before using the API."
            }
        }
    }

    if ($DeployOcr -and -not [string]::IsNullOrWhiteSpace($OcrSource)) {
        Write-Host "=== Deploying Python OCR Service ==="
        if (-not [string]::IsNullOrWhiteSpace($OcrServiceName)) {
            $svc = Get-Service -Name $OcrServiceName -ErrorAction SilentlyContinue
            if ($svc -and $svc.Status -ne "Stopped") {
                Write-Host "Stopping OCR service '$OcrServiceName'..."
                Stop-Service -Name $OcrServiceName -Force
                $svc.WaitForStatus("Stopped", [TimeSpan]::FromSeconds(30))
            }
        }

        Invoke-RobocopySync `
            -Source $OcrSource `
            -Destination $OcrTarget `
            -ExtraArgs @("/XD", ".venv", "venv", "__pycache__", "logs", "/XF", "*.log", "*.pyc")

        $logsDir = Join-Path $OcrTarget "logs"
        if (-not (Test-Path $logsDir)) {
            New-Item -ItemType Directory -Path $logsDir -Force | Out-Null
        }

        $venvPython = Join-Path $OcrTarget ".venv\Scripts\python.exe"
        if ($UpdateOcrDeps -and (Test-Path $venvPython)) {
            Write-Host "Updating Python OCR dependencies..."
            & $venvPython -m pip install -r (Join-Path $OcrTarget "requirements.txt")
            if ($LASTEXITCODE -ne 0) {
                throw "pip install failed with exit code $LASTEXITCODE"
            }
        }

        if (-not [string]::IsNullOrWhiteSpace($OcrServiceName)) {
            Write-Host "Starting OCR service '$OcrServiceName'..."
            Start-Service -Name $OcrServiceName
        }
    }
}
finally {
    if ($placedAppOffline -and (Test-Path $appOfflinePath)) {
        Remove-Item -Path $appOfflinePath -Force -ErrorAction SilentlyContinue
        Write-Host "Removed app_offline.htm; IIS will bring the updated API online."
    }
    if ($DeployApi) { Start-IisAppPoolSafe -PoolName $ApiAppPool }
    if ($DeployFrontend) { Start-IisAppPoolSafe -PoolName $FrontendAppPool }
}

Write-Host "Deployment completed successfully."
