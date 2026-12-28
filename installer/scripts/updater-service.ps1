<#
    The updater on this PC (docs/PLAN.md "One-press update"). Run by both setups (Windows PowerShell 5.1, elevated). Every
    name comes from product.json next to this script.

      -Action stop       Stops the station's updater service, if there is one, so Updater\Gym.Updater.exe can be replaced.
      -Action start      Starts it again, if there is one (after the Server setup on a PC with both, or a cancelled setup).
      -Action install    Station setup: registers the service (LocalSystem, automatic), makes the folder for the answers of
                         the open apps (the users signed in at this PC may write there, and only there) and starts it.
      -Action remove -Role station|server
                         Uninstall: removes the update task of that setup; station: also the service and that folder.

    Exit code 0 = done, 1 = failed. Its output goes into the setup's log.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('stop', 'start', 'install', 'remove')]
    [string]$Action,

    # Install folder. Default: the parent of this script's folder ({app}\Setup).
    [string]$AppDir = '',

    [ValidateSet('station', 'server')]
    [string]$Role = 'station'
)

$ErrorActionPreference = 'Stop'
if (-not $AppDir) { $AppDir = Split-Path -Parent $PSScriptRoot }

# Setup may start the 32-bit PowerShell; services and Program Files need the 64-bit one.
if (-not [Environment]::Is64BitProcess -and [Environment]::Is64BitOperatingSystem) {
    $native = Join-Path $env:windir 'sysnative\WindowsPowerShell\v1.0\powershell.exe'
    & $native -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $PSCommandPath -Action $Action -AppDir $AppDir -Role $Role
    exit $LASTEXITCODE
}

function Invoke-Tool([string]$FilePath, [string[]]$Arguments, [switch]$AllowFailure) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'   # stderr lines must not stop the script; the exit code decides
    try {
        $output = & $FilePath @Arguments 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previous
    }
    if ($code -ne 0 -and -not $AllowFailure) { throw "$FilePath $($Arguments -join ' ') failed with exit code ${code}: $output" }
}

function Stop-Updater {
    $service = Get-Service -Name $name -ErrorAction SilentlyContinue
    if ($null -eq $service) { return }
    $processId = (Get-CimInstance Win32_Service -Filter "Name = '$name'").ProcessId
    if ($service.Status -ne 'Stopped') {
        Stop-Service -Name $name -Force
        $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(60))
    }
    if ($processId) {
        # "Stopped" comes a moment before the program lets go of its file.
        $process = Get-Process -Id $processId -ErrorAction SilentlyContinue
        if ($process -and -not $process.WaitForExit(30000)) { throw "The updater (process $processId) does not end." }
    }
    Write-Host "Service $name is stopped."
}

# A real folder owned by Administrators, not a link.
function Test-OwnFolder([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    $owner = $item.GetAccessControl().GetOwner([System.Security.Principal.SecurityIdentifier]).Value
    return $item.PSIsContainer -and -not ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -and $owner -eq 'S-1-5-32-544'
}

function Install-Updater {
    # The users signed in here may add files and change them (their apps' answers), but not make folders in it or replace the
    # folder itself. Made in one step with its permissions: a folder (or a link to another one) that somebody else put
    # there is removed first, and never gets these permissions.
    $rights = 'O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;;0x1200ab;;;IU)(A;OIIO;0x1301bf;;;IU)'
    if ((Test-Path -LiteralPath $answers) -and -not (Test-OwnFolder $answers)) {
        if ((Get-Item -LiteralPath $answers -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            [IO.Directory]::Delete($answers, $false)   # only the link
        } else {
            Remove-Item -LiteralPath $answers -Recurse -Force
        }
    }
    $security = New-Object System.Security.AccessControl.DirectorySecurity
    $security.SetSecurityDescriptorSddlForm($rights)
    [void][IO.Directory]::CreateDirectory($answers, $security)
    if (-not (Test-OwnFolder $answers)) { throw "$answers is not a folder of this setup." }

    $exe = Join-Path $AppDir 'Updater\Gym.Updater.exe'
    if (-not (Test-Path -LiteralPath $exe)) { throw "Missing file: $exe" }
    $binPath = '"' + $exe + '" service'
    $display = "$($product.name) Updater"
    $description = "Keeps $($product.name) on this PC at the version of the server. Takes updates only from the server on the local network."
    if (Get-Service -Name $name -ErrorAction SilentlyContinue) {
        Set-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$name" -Name ImagePath -Value $binPath
        Set-Service -Name $name -DisplayName $display -Description $description -StartupType Automatic
    } else {
        New-Service -Name $name -BinaryPathName $binPath -DisplayName $display -Description $description -StartupType Automatic | Out-Null
    }
    Invoke-Tool sc.exe @('failure', $name, 'reset=', '86400', 'actions=', 'restart/60000/restart/60000/restart/300000')
    Start-Service -Name $name
    Write-Host "Service $name is registered and running."
}

try {
    $product = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'product.json')) | ConvertFrom-Json
    $name = [string]$product.station.service
    $answers = Join-Path (Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) $product.dataFolder) 'update-answers'
    switch ($Action) {
        'stop' { Stop-Updater }
        'start' { if (Get-Service -Name $name -ErrorAction SilentlyContinue) { Start-Service -Name $name; Write-Host "Service $name is running." } }
        'install' { Install-Updater }
        'remove' {
            Invoke-Tool schtasks.exe @('/Delete', '/F', '/TN', "$($product.name) Update ($Role)") -AllowFailure
            if ($Role -eq 'station') {
                Stop-Updater
                if (Get-Service -Name $name -ErrorAction SilentlyContinue) { Invoke-Tool sc.exe @('delete', $name) }
                if (Test-Path -LiteralPath $answers) { Remove-Item -LiteralPath $answers -Recurse -Force }
                Write-Host "Service $name is removed."
            }
        }
    }
    exit 0
} catch {
    Write-Host "ERROR: $($_.Exception.Message)"
    exit 1
}
