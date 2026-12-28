<#
    Update test (docs/PLAN.md "One-press update") on a clean Windows runner (pwsh, elevated), Server and Station setup side
    by side on one PC:

      ./installer/tests/update-smoke.ps1 -SetupsDir artifacts/update -OldDir artifacts/v0.8.0 -Key update-key.pem -LogDir artifacts/update-logs

    -SetupsDir has the folders 0.8.101 (N), 0.8.102 (N+1, one more migration) and 0.8.103 (its migration damages the data and
    then fails), signed here with a throwaway key; -OldDir the released v0.8.0 setups. The two update addresses of these
    builds are update-host.ps1: the first (like the owner's server) has only the switch, the second (like GitHub) the files.

     1. v0.8.0 with data -> N by hand (both setups): data and settings kept, the updater is there, its folders are closed.
     2. No address answers; only the second one answers; the switch (switch.json) is missing, broken or off; then with the
        switch on: a wrong signature; another product; a changed file; an older version; the same version: no button, a clear
        reason, the gym works on.
     3. A standard Windows user can neither write into the updater's folders nor make a task of it.
     4. N+1 with a cut download: goes on where it stopped (ranges), then the button. The switch off takes
        it back, on gives it again. Outside the hours of the button the
        server refuses it, and a receptionist has no other one.
     5. The press comes from a standard Windows user with a receptionist's login; stations keep writing meanwhile. The
        setup and the updater are killed in the middle; the task goes on: N+1 runs, nothing the server confirmed is lost.
     5. also: before it the installed Cafeteria app (N) sells while the server is off; that sale waits on the PC.
     6. The Station setup follows by itself from the server, with no update address alive.
        a. It fails in the middle (another program holds one of the apps): the station goes back to N by itself, its data
           is unchanged, byte for byte, with the unsent sale in it.
        b. The Cafeteria app of version N signs in at the updated server: the sale arrives there, once.
        c. The update is tried again with that app open: it waits for the app (two minutes), installs, the app opens again.
           The new version syncs and sells; the first sale is still there once.
     7. A setup changed on the disk after its check, started with the manager's button outside the hours: refused by the
        elevated updater; nothing is changed.
     8. The failing migration: the old version comes back by itself with the data as it was; no confirmed write is lost.
     9. The uninstallers remove the service, the tasks and the files.
#>
param(
    [Parameter(Mandatory = $true)][string]$SetupsDir,
    [Parameter(Mandatory = $true)][string]$OldDir,
    [Parameter(Mandatory = $true)][string]$Key,
    [Parameter(Mandatory = $true)][string]$LogDir
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$PSNativeCommandUseErrorActionPreference = $false

New-Item -ItemType Directory -Force -Path $LogDir | Out-Null
$LogDir = (Resolve-Path $LogDir).Path
$SetupsDir = (Resolve-Path $SetupsDir).Path
$OldDir = (Resolve-Path $OldDir).Path
$installerDir = Split-Path -Parent $PSScriptRoot
$env:UPDATE_SIGNING_KEY = Get-Content -Raw $Key
$n, $good, $bad = '0.8.101', '0.8.102', '0.8.103'
$productFile = Join-Path $SetupsDir 'product.json'
$product = Get-Content -Raw $productFile | ConvertFrom-Json
$api = 'http://localhost:5080'
$appDir = Join-Path $env:ProgramFiles $product.appFolder
$dataRoot = Join-Path $env:ProgramData $product.dataFolder
$serverUpdates = Join-Path $appDir 'Updates\server'
$stationUpdates = Join-Path $appDir 'Updates\station'
$hostRoot = Join-Path $env:RUNNER_TEMP 'update-host'
$hostLog = Join-Path $LogDir 'update-host.log'
$hostPort = 8092
$ownRoot = Join-Path $env:RUNNER_TEMP 'own-host'   # the first address
$ownLog = Join-Path $LogDir 'own-host.log'
$ownPort = 8091
$adminUser = 'update.admin'
$receptionUser = 'update.reception'
$password = 'Update-' + [guid]::NewGuid().ToString('N').Substring(0, 12)
$standardUser = 'gym-update-std'
$standardPassword = 'Tf9!' + [guid]::NewGuid().ToString('N').Substring(0, 10)
. (Join-Path $PSScriptRoot 'cafeteria-ui.ps1')
$script:checks = 0
$script:started = Get-Date
$progressFile = Join-Path $LogDir 'progress.txt'   # for the watchdog (smoke-watchdog.ps1)

function Get-Stamp { '{0:HH:mm:ss} +{1:hh\:mm\:ss}' -f (Get-Date), ((Get-Date) - $script:started) }
function Add-ProgressLine([string]$Text) { Add-Content -LiteralPath $progressFile -Value "$(Get-Stamp) $Text" -Encoding utf8 }
function Write-Step([string]$Text) { Write-Host "`n=== [$(Get-Stamp)] $Text"; Add-ProgressLine "=== $Text" }

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAILED: $Message" }
    $script:checks++
    Write-Host "  ok  $Message"
    Add-ProgressLine "ok $Message"
}

function Wait-Until([scriptblock]$Condition, [int]$Seconds, [string]$What) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while (-not (& $Condition)) {
        if ((Get-Date) -gt $deadline) { throw "FAILED: not within $Seconds s: $What" }
        Start-Sleep -Milliseconds 500
    }
}

function Invoke-Setup([string]$Exe, [string]$LogName, [string[]]$Arguments = @()) {
    $all = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$(Join-Path $LogDir $LogName)`"") + $Arguments
    Write-Host "  > [$(Get-Stamp)] $(Split-Path -Leaf $Exe) $($all -join ' ')"
    $process = Start-Process -FilePath $Exe -ArgumentList $all -Wait -PassThru
    Assert-True ($process.ExitCode -eq 0) "$(Split-Path -Leaf $Exe): exit code $($process.ExitCode)"
}

function Get-Json([string]$Path, [string]$Token) {
    Invoke-RestMethod -Uri "$api$Path" -Headers @{ Authorization = "Bearer $Token" } -TimeoutSec 20
}

function Send-Json([string]$Path, $Body, [string]$Token, [string]$Method = 'Post') {
    $status = 0
    $headers = if ($Token) { @{ Authorization = "Bearer $Token" } } else { @{} }
    $answer = Invoke-RestMethod -Method $Method -Uri "$api$Path" -Headers $headers -ContentType 'application/json; charset=utf-8' `
        -Body (ConvertTo-Json $Body -Compress -Depth 5) -SkipHttpErrorCheck -StatusCodeVariable status -TimeoutSec 60
    [pscustomobject]@{ Status = [int]$status; Body = $answer }
}

function Get-Token([string]$User) {
    $login = Send-Json '/api/auth/login' @{ username = $User; password = $password }
    if ($login.Status -ne 200) { throw "FAILED: login of $User (HTTP $($login.Status))" }
    $login.Body.token
}

function Get-RunningVersion {
    try { ([string](Invoke-RestMethod -Uri "$api/health" -TimeoutSec 5).version).Split('+')[0] } catch { '' }
}

function Get-InstalledVersion([string]$Role) {
    [string](Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$($product.$Role.appId)_is1" -ErrorAction SilentlyContinue).DisplayVersion
}

function Invoke-Sql([string]$Sql) {
    $admin = Get-Content -Raw (Join-Path $dataRoot 'database-admin.json') | ConvertFrom-Json
    $env:PGPASSWORD = $admin.password
    try {
        $out = & (Join-Path $appDir 'pgsql\bin\psql.exe') -h localhost -p $admin.port -U $admin.username -d $product.server.database -X -q -A -t -v ON_ERROR_STOP=1 -c $Sql 2>&1
        $code = $LASTEXITCODE
    } finally {
        Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    }
    if ($code -ne 0) { throw "psql failed ($code): $out" }
    ($out -join "`n").Trim()
}

function Get-LastResult([string]$Folder) {
    $file = Join-Path $Folder 'result.json'
    if (Test-Path $file) { Get-Content -Raw $file | ConvertFrom-Json }
}

function Test-UpdateTask([string]$Role) {
    & schtasks.exe /Query /TN "$($product.name) Update ($Role)" 2>&1 | Out-Null
    $LASTEXITCODE -eq 0
}

# --- The update address -------------------------------------------------------------------------------------------
function Start-Host([string]$Root, [int]$Port, [string]$LogFile) {
    Remove-Item (Join-Path $Root 'stop') -ErrorAction SilentlyContinue
    $process = Start-Process pwsh -WindowStyle Hidden -PassThru -ArgumentList @('-NoProfile', '-File',
        "`"$(Join-Path $PSScriptRoot 'update-host.ps1')`"", '-Root', "`"$Root`"", '-Port', $Port, '-LogFile', "`"$LogFile`"")
    Wait-Until { (Test-NetConnection localhost -Port $Port -InformationLevel Quiet -WarningAction SilentlyContinue) } 60 "the update address on port $Port listens"
    $process
}

function Stop-Host($Process, [string]$Root) {
    if (-not $Process) { return }
    New-Item -ItemType File -Force (Join-Path $Root 'stop') | Out-Null
    if (-not $Process.WaitForExit(20000)) { Stop-Process -Id $Process.Id -Force }
}

function Start-UpdateHost { $script:hostProcess = Start-Host $hostRoot $hostPort $hostLog }
function Start-OwnHost { $script:ownProcess = Start-Host $ownRoot $ownPort $ownLog }

function Stop-UpdateHost {
    Stop-Host $script:hostProcess $hostRoot
    Stop-Host $script:ownProcess $ownRoot
    $script:hostProcess = $script:ownProcess = $null
}

# The owner's switch at the first address; $null: no file.
function Set-Switch($Content) {
    $file = Join-Path $ownRoot 'switch.json'
    if ($null -eq $Content) { Remove-Item $file -ErrorAction SilentlyContinue } else { [IO.File]::WriteAllText($file, $Content) }
}

function Clear-Offer { Get-ChildItem $hostRoot -File | Where-Object Name -ne 'stop' | Remove-Item -Force }

# The signed release of one of the three builds; hard links, the setups are large.
function Set-Offer([string]$Version) {
    Clear-Offer
    foreach ($file in Get-ChildItem (Join-Path $SetupsDir $Version) -Filter *.exe) {
        try {
            New-Item -ItemType HardLink -Path (Join-Path $hostRoot $file.Name) -Target $file.FullName | Out-Null
        } catch {
            Copy-Item $file.FullName $hostRoot   # not on the same disk
        }
    }
    & (Join-Path $installerDir 'sign-update.ps1') -SetupsDir $hostRoot -Version $Version -ProductFile $productFile | Out-Null
}

# A signed release with small files instead of setups (it is never run).
function Set-SmallOffer([string]$Version, [string]$ProductPath = $productFile) {
    Clear-Offer
    foreach ($role in 'server', 'station') {
        [IO.File]::WriteAllText((Join-Path $hostRoot "$($product.$role.setupName)-$Version.exe"), "not a setup: $role $Version")
    }
    & (Join-Path $installerDir 'sign-update.ps1') -SetupsDir $hostRoot -Version $Version -ProductFile $ProductPath | Out-Null
}

# "Check now" in the settings, until it is over.
function Invoke-Check([string]$Token) {
    $status = (Send-Json '/api/updates/check' @{} $Token).Body
    $deadline = (Get-Date).AddMinutes(5)
    while ($status.isChecking) {
        if ((Get-Date) -gt $deadline) { throw 'FAILED: the check does not end' }
        Start-Sleep -Seconds 1
        $status = Get-Json '/api/updates/status' $Token
    }
    Write-Host "    check: available '$($status.availableVersion)', error '$($status.checkError)'"
    $status
}

# The hours of the update button, in hours from now (the server's time), also over midnight: this test runs at any hour.
function Set-ButtonHours([string]$Token, [int]$From, [int]$Until) {
    $invariant = [Globalization.CultureInfo]::InvariantCulture
    $script:buttonFrom, $script:buttonUntil = $From, $Until | ForEach-Object { (Get-Date).AddHours($_).ToString('HH:mm', $invariant) }
    $saved = Send-Json '/api/updates/settings' @{ time = "$($script:updateTime):00"; addresses = @(); buttonFrom = "$($script:buttonFrom):00"; buttonUntil = "$($script:buttonUntil):00" } $Token 'Put'
    Assert-True ($saved.Status -eq 200 -and $saved.Body.buttonFrom -eq "$($script:buttonFrom):00" -and $saved.Body.buttonUntil -eq "$($script:buttonUntil):00") `
        "the update button works from $($script:buttonFrom) to $($script:buttonUntil), now it is $((Get-Date).ToString('HH:mm', $invariant))"
}

function Assert-OutsideHours([string]$Version, [string]$Token, [string]$Who) {
    $status = Get-Json '/api/updates/status' $Token
    Assert-True ($status.availableVersion -eq $Version -and $status.isOutsideHours) "$Version waits, but outside its hours the button does not show ($Who)"
    $press = Send-Json '/api/updates/start' @{ version = $Version } $Token
    Assert-True ($press.Status -eq 409 -and $press.Body.code -eq 'update_outside_hours') "a normal start outside the hours is refused ($Who, HTTP $($press.Status), $($press.Body.code))"
}

function Assert-NoOffer([string]$Token, [string]$ExpectedError, [string]$What) {
    $status = Invoke-Check $Token
    Assert-True (-not $status.availableVersion -and [string]$status.checkError -eq $ExpectedError) "${What}: no button, reason '$ExpectedError'"
}

# --- A station that keeps writing ---------------------------------------------------------------------------------
# Adds a member every 300 ms in its own process and notes every one the server confirmed.
function Start-Writer([string]$Token, [string]$Name) {
    $script:writerFile = Join-Path $LogDir "writer-$Name.txt"
    $script:writerStop = Join-Path $env:RUNNER_TEMP "writer-$Name.stop"
    $code = @'
param($Api, $Token, $Name, $File, $Stop)
$i = 0
while (-not (Test-Path $Stop)) {
    $i++
    $member = "$Name$i"
    try {
        $body = @{ firstName = $member; lastName = 'Writer' } | ConvertTo-Json -Compress
        $answer = Invoke-RestMethod -Method Post -Uri "$Api/api/members" -Headers @{ Authorization = "Bearer $Token" } -ContentType 'application/json' -Body $body -TimeoutSec 20
        if ($answer.id) { [IO.File]::AppendAllText($File, "$member`n") }
    } catch { Start-Sleep -Milliseconds 700 }
    Start-Sleep -Milliseconds 300
}
'@
    $script = Join-Path $env:RUNNER_TEMP 'writer.ps1'
    Set-Content -Path $script -Value $code -Encoding utf8
    $script:writer = Start-Process pwsh -WindowStyle Hidden -PassThru -ArgumentList @('-NoProfile', '-File', "`"$script`"", $api, $Token, $Name, "`"$($script:writerFile)`"", "`"$($script:writerStop)`"")
    Wait-Until { (Test-Path $script:writerFile) -and @(Get-Content $script:writerFile).Count -ge 3 } 60 "the writer $Name works"
}

function Stop-Writer {
    if (-not $script:writer) { return }
    New-Item -ItemType File -Force $script:writerStop | Out-Null
    if (-not $script:writer.WaitForExit(40000)) { Stop-Process -Id $script:writer.Id -Force }
    $script:writer = $null
}

function Assert-NothingLost([string]$When) {
    Wait-Until { $before = @(Get-Content $script:writerFile).Count; Start-Sleep 3; @(Get-Content $script:writerFile).Count -gt $before } 60 'the station writes again'
    Stop-Writer
    $confirmed = @(Get-Content $script:writerFile | Where-Object { $_ })
    $stored = @((Invoke-Sql "SELECT first_name FROM members WHERE last_name = 'Writer'").Split("`n") | ForEach-Object { $_.Trim() })
    $lost = @($confirmed | Where-Object { $stored -notcontains $_ })
    Assert-True ($lost.Count -eq 0) "all $($confirmed.Count) members the server confirmed before, during and after are there ($When) $($lost -join ' ')"
}

function Assert-Data([string]$When) {
    Assert-True ((Invoke-Sql "SELECT count(*) FROM members WHERE first_name = 'Before'") -eq '3') "the three members of v0.8.0 are there ($When)"
    Assert-True ((Invoke-Sql "SELECT count(*) FROM members WHERE first_name = 'DAMAGED'") -eq '0') "no member is damaged ($When)"
    Assert-True ((Invoke-Sql "SELECT count(*) || ' ' || coalesce(sum(quantity), 0)::int FROM sale_lines") -eq $script:salesBefore) "the sale of v0.8.0 is there: $($script:salesBefore) ($When)"
    $settings = Get-Json '/api/updates/settings' (Get-Token $adminUser)
    Assert-True ($settings.time -like "$($script:updateTime)*") "the gym's update hour is kept: $($settings.time) ($When)"
    Assert-True ($settings.buttonFrom -like "$($script:buttonFrom)*" -and $settings.buttonUntil -like "$($script:buttonUntil)*") `
        "the hours of the update button are kept: $($settings.buttonFrom) to $($settings.buttonUntil) ($When)"
    Assert-True ((Get-FileHash (Join-Path $dataRoot 'server.json')).Hash -eq $script:serverJsonHash) "server.json is unchanged ($When)"
    Assert-True ((Get-FileHash $script:stationData).Hash -eq $script:stationDataHash) "the station's own data folder is untouched ($When)"
}

# --- The standard Windows user -------------------------------------------------------------------------------------
# Runs a script as that user (its own process, no administrator rights); its output.
function Invoke-AsStandardUser([string]$Script) {
    $folder = Join-Path $env:PUBLIC 'gym-update-test'
    New-Item -ItemType Directory -Force $folder | Out-Null
    & icacls.exe $folder /grant "${standardUser}:(OI)(CI)M" /Q | Out-Null
    $file = Join-Path $folder 'run.ps1'
    $out = Join-Path $folder 'out.txt'
    Remove-Item $out -ErrorAction SilentlyContinue
    Set-Content -Path $file -Encoding utf8 -Value "& { $Script } *>&1 | Out-String -Width 400 | Set-Content -Path '$out' -Encoding utf8"
    $credential = [pscredential]::new("$env:COMPUTERNAME\$standardUser", (ConvertTo-SecureString $standardPassword -AsPlainText -Force))
    $process = Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') -Credential $credential -LoadUserProfile `
        -WorkingDirectory $folder -PassThru -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $file)
    $null = $process.Handle
    if (-not $process.WaitForExit(120000)) { $process.Kill(); throw 'FAILED: the standard user''s script does not end' }
    if (-not (Test-Path $out)) { throw "FAILED: the standard user's script gave no output (exit code $($process.ExitCode))" }
    (Get-Content -Raw $out).Trim()
}

# --- The station's own data ----------------------------------------------------------------------------------------
# Every file in the station's data folder and its hash (while no app is open).
function Get-StationData {
    $local = Join-Path $dataRoot 'local'
    (@(Get-ChildItem $local -Recurse -File | Sort-Object FullName | ForEach-Object { "$($_.FullName.Substring($local.Length + 1)) $((Get-FileHash $_.FullName).Hash)" })) -join "`n"
}

# The sales made at the station that are on the server: "sales, different station numbers, pieces".
function Get-StationSales {
    Invoke-Sql "SELECT count(DISTINCT s.id) || ', ' || count(DISTINCT s.local_number) || ', ' || coalesce(sum(l.quantity), 0)::int FROM sales s JOIN sale_lines l ON l.sale_id = s.id WHERE s.local_number IS NOT NULL"
}

# The text of a file another program writes and replaces, without being in its way.
function Read-Shared([string]$Path) {
    try {
        $reader = [IO.StreamReader]::new([IO.File]::Open($Path, 'Open', 'Read', 'ReadWrite, Delete'))
        try { $reader.ReadToEnd() } finally { $reader.Dispose() }
    } catch { '' }
}

function Get-AppVersion([string]$App) { (Get-Item (Join-Path $appDir $App)).VersionInfo.FileVersion }

function Get-CafeteriaProcess { Get-Process 'Gym.Cafeteria' -ErrorAction SilentlyContinue | Where-Object Path -eq $cafeteriaExe | Select-Object -First 1 }

function Close-Cafeteria {
    Get-CafeteriaProcess | Stop-Process -Force
    Wait-Until { -not (Get-CafeteriaProcess) } 30 'the Cafeteria app is closed'
}

function Copy-UpdaterLogs {
    foreach ($role in 'server', 'station') {
        $from = Join-Path $appDir "Updates\$role"
        $to = Join-Path $LogDir "updater-$role"
        New-Item -ItemType Directory -Force $to | Out-Null
        foreach ($path in "$from\logs\*", "$from\*.json") { Copy-Item $path $to -Force -ErrorAction SilentlyContinue }
    }
    New-Item -ItemType Directory -Force (Join-Path $LogDir 'server-logs') | Out-Null
    Copy-Item (Join-Path $dataRoot 'logs\*') (Join-Path $LogDir 'server-logs') -Recurse -Force -ErrorAction SilentlyContinue
}

$exitCode = 0
try {
    New-Item -ItemType Directory -Force $hostRoot, $ownRoot | Out-Null
    & net.exe user $standardUser $standardPassword /add /comment:'Update test' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'net user /add failed' }

    # 1. ---------------------------------------------------------------------------------------------------------------
    Write-Step '1. v0.8.0 with data, then N by hand'
    Invoke-Setup (Get-Item (Join-Path $OldDir 'TitanFit-Server-Setup-0.8.0.exe')).FullName 'server-0.8.0.log'
    Invoke-Setup (Get-Item (Join-Path $OldDir 'TitanFit-Station-Setup-0.8.0.exe')).FullName 'station-0.8.0.log' @('/COMPONENTS="reception,cafeteria"', "/SERVERURL=$api")
    Assert-True ((Get-RunningVersion) -eq '0.8.0') 'v0.8.0 runs'
    $token = (Send-Json '/api/setup/admin' @{ fullName = 'Update Test'; username = $adminUser; password = $password }).Body.token
    Assert-True ([bool]$token) 'the first admin is made'
    [void](Send-Json '/api/exchange-rates' @{ sypPerUsd = 11500 } $token)
    foreach ($i in 1..3) {
        $member = Send-Json '/api/members' @{ firstName = 'Before'; lastName = "Update$i" } $token
        if ($member.Status -ge 300) { throw "FAILED: member $i (HTTP $($member.Status)) $($member.Body | ConvertTo-Json -Compress)" }
    }
    $category = @(Get-Json '/api/product-categories' $token | ForEach-Object { $_ })[0].id
    $item = Send-Json '/api/products' @{ nameEn = 'Water'; nameAr = 'Water'; categoryId = $category; price = 1 } $token
    [void](Send-Json '/api/stock/in' @{ productId = $item.Body.id; quantity = 20 } $token)
    $shift = Send-Json '/api/shifts/open' @{ station = 'Cafeteria 1'; openingCash = 0 } $token
    $sale = Send-Json '/api/sales' @{ station = 'Cafeteria 1'; lines = @(@{ productId = $item.Body.id; quantity = 2 }) } $token
    Assert-True ($sale.Status -lt 300) "a sale is made (shift HTTP $($shift.Status), sale HTTP $($sale.Status))"
    $script:salesBefore = Invoke-Sql "SELECT count(*) || ' ' || coalesce(sum(quantity), 0)::int FROM sale_lines"
    $position = @(Get-Json '/api/permissions' $token | ForEach-Object { $_ }) | Where-Object code -eq 'receptionist'
    $staff = Send-Json '/api/staff' @{ fullName = 'Reception Test'; type = 'Reception'; username = $receptionUser; password = $password; positionId = $position.positionId } $token
    Assert-True ($staff.Status -lt 300) "a receptionist is made (HTTP $($staff.Status))"
    # Stands for the encrypted local database with unsent work: no setup may touch this folder.
    $script:stationData = Join-Path $dataRoot 'local\update-test.db'
    New-Item -ItemType Directory -Force (Split-Path $script:stationData) | Out-Null
    [IO.File]::WriteAllText($script:stationData, [guid]::NewGuid().ToString())
    $script:stationDataHash = (Get-FileHash $script:stationData).Hash

    Invoke-Setup (Get-Item (Join-Path $SetupsDir "$n\$($product.server.setupName)-$n.exe")).FullName "server-$n.log"
    Invoke-Setup (Get-Item (Join-Path $SetupsDir "$n\$($product.station.setupName)-$n.exe")).FullName "station-$n.log"
    Assert-True ((Get-RunningVersion) -eq $n) "version $n runs after the setup by hand"
    Assert-True ((Get-Service $product.station.service).Status -eq 'Running') "the service $($product.station.service) runs"
    foreach ($role in 'server', 'station') {
        $kept = Join-Path $appDir "Updates\$role\installed\setup.exe"
        $own = Join-Path $SetupsDir "$n\$($product.$role.setupName)-$n.exe"
        Assert-True ((Test-Path $kept) -and (Get-FileHash $kept).Hash -eq (Get-FileHash $own).Hash) "the $role setup keeps itself for a way back"
        Assert-True (-not (Test-UpdateTask $role)) "no $role update task while nothing is updated"
    }
    $script:serverJsonHash = (Get-FileHash (Join-Path $dataRoot 'server.json')).Hash
    $token = Get-Token $adminUser
    $reception = Get-Token $receptionUser
    $script:updateTime = '05:15'
    $saved = Send-Json '/api/updates/settings' @{ time = '05:15:00'; addresses = @() } $token 'Put'
    Assert-True ($saved.Status -eq 200 -and @($saved.Body.addresses).Count -eq 2) "the update hour is saved; two addresses: $(@($saved.Body.addresses) -join ' ')"
    $script:buttonFrom, $script:buttonUntil = '00:00', '07:00'   # what a gym has that never changed them
    Assert-Data "after $n by hand"
    Assert-True ((Get-Json '/api/updates/status' $reception).isOn) 'a receptionist sees the update status without any change of permissions'

    # 2. ---------------------------------------------------------------------------------------------------------------
    Write-Step '2. What must not show a button'
    Assert-NoOffer $token 'update_no_connection' 'no address answers (no internet)'
    Start-UpdateHost
    Set-SmallOffer '0.9.0'
    Assert-NoOffer $token 'update_no_connection' 'the first address is dead, the second has a release'
    Assert-True (-not (Test-Path $hostLog)) 'the second address was not even asked'
    Start-OwnHost
    Assert-NoOffer $token 'update_bad_switch' 'no switch.json'
    Set-Switch '{ "download": tru'
    Assert-NoOffer $token 'update_bad_switch' 'a broken switch.json'
    Set-Switch '{ "download": false }'
    Assert-NoOffer $token '' 'the switch is off'
    foreach ($file in 'update.json', 'update.json.sig') { Copy-Item (Join-Path $hostRoot $file) $ownRoot }
    $status = Invoke-Check $token
    Assert-True (-not $status.availableVersion -and $status.notApprovedVersion -eq '0.9.0') "the switch is off, the settings can say that $($status.notApprovedVersion) is not approved yet"
    foreach ($file in 'update.json', 'update.json.sig') { Remove-Item (Join-Path $ownRoot $file) }
    Assert-True (-not (Test-Path $hostLog)) 'still nothing was asked from the second address'
    Assert-True (@(Get-ChildItem (Join-Path $serverUpdates 'packages') -ErrorAction SilentlyContinue).Count -eq 0) 'nothing was downloaded'
    Set-Switch '{ "download": true }'
    Clear-Offer
    Assert-NoOffer $token 'update_no_connection' 'the switch is on, but no address has a release'

    $realKey = $env:UPDATE_SIGNING_KEY
    $otherKeyFile = Join-Path $env:RUNNER_TEMP 'other-key.pem'
    $otherProduct = Get-Content -Raw $productFile | ConvertFrom-Json
    $otherProduct.publicKeys = @(& (Join-Path $installerDir 'sign-update.ps1') -NewKey -OutFile $otherKeyFile)
    $otherProductFile = Join-Path $env:RUNNER_TEMP 'other-product.json'
    $otherProduct | ConvertTo-Json -Depth 8 | Set-Content $otherProductFile
    $env:UPDATE_SIGNING_KEY = Get-Content -Raw $otherKeyFile
    Set-SmallOffer '0.9.0' $otherProductFile
    $env:UPDATE_SIGNING_KEY = $realKey
    Assert-NoOffer $token 'update_bad_signature' 'signed with another key'

    $bakery = Get-Content -Raw $productFile | ConvertFrom-Json
    $bakery.id = 'bakery'
    $bakery | ConvertTo-Json -Depth 8 | Set-Content $otherProductFile
    Set-SmallOffer '0.9.0' $otherProductFile
    Assert-NoOffer $token 'update_other_product' 'another product, signed with the same key'

    Set-SmallOffer '0.9.0'
    $changed = Join-Path $hostRoot "$($product.server.setupName)-0.9.0.exe"
    $bytes = [IO.File]::ReadAllBytes($changed)
    $bytes[3] = $bytes[3] -bxor 1
    [IO.File]::WriteAllBytes($changed, $bytes)
    Assert-NoOffer $token 'update_bad_file' 'a changed setup'

    Set-SmallOffer '0.8.100'
    Assert-NoOffer $token '' 'an older version'
    $start = Send-Json '/api/updates/start' @{ version = '0.8.100' } $token
    Assert-True ($start.Status -eq 409 -and $start.Body.code -eq 'update_changed') "a press for the older version is refused (HTTP $($start.Status), $($start.Body.code))"

    Set-Offer $n
    Assert-NoOffer $token '' 'the same version'
    Assert-True ((Get-RunningVersion) -eq $n) 'nothing of this disturbed the server'

    # 3. ---------------------------------------------------------------------------------------------------------------
    Write-Step '3. A standard Windows user cannot reach the updater'
    $out = Invoke-AsStandardUser @"
foreach (`$path in '$serverUpdates\job.json', '$serverUpdates\hold', '$serverUpdates\packages\x.txt', '$stationUpdates\job.json', '$stationUpdates\run\x.exe', '$appDir\Setup\product.json', '$appDir\Updater\Gym.Updater.exe', '$dataRoot\update-settings.json') {
  try { [IO.File]::OpenWrite(`$path).Dispose(); "WRITTEN `$path" } catch { "denied" }
}
try { New-Item -ItemType Directory '$dataRoot\update-answers\folder' -ErrorAction Stop | Out-Null; 'WRITTEN folder' } catch { 'denied' }
schtasks.exe /Create /F /RU SYSTEM /SC ONSTART /TN '$($product.name) Update (Server)' /TR notepad.exe 2>&1 | Out-Null
"schtasks `$LASTEXITCODE"
"admin: `$(([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) user `$([Security.Principal.WindowsIdentity]::GetCurrent().Name)"
"@
    Write-Host ($out -split "`n" | ForEach-Object { "    | $($_.Trim())`n" })
    Assert-True ($out -match "admin: False user \S+\\$standardUser") 'the script ran as a standard user'
    Assert-True ($out -notmatch 'WRITTEN' -and [regex]::Matches($out, 'denied').Count -eq 9) 'every write into the updater''s files is denied'
    Assert-True ($out -match 'schtasks [1-9]' -and -not (Test-UpdateTask 'Server')) 'no SYSTEM task can be made'

    # 4. ---------------------------------------------------------------------------------------------------------------
    Write-Step '4. N+1 waits, its download is cut twice'
    Set-Offer $good
    Set-Content (Join-Path $hostRoot 'cut.txt') '20000000 2'
    Remove-Item $hostLog -ErrorAction SilentlyContinue
    $status = Invoke-Check $token
    Assert-True ($status.availableVersion -eq $good) "the button shows $good"
    $ranges = @(Get-Content $hostLog | ForEach-Object { if ($_ -match "^$($product.server.setupName)-$good\.exe bytes=(\d+)-$") { [long]$Matches[1] } })
    Assert-True ($ranges.Count -eq 2 -and $ranges[0] -gt 0 -and $ranges[1] -gt $ranges[0]) "the cut download went on where it stopped, at $($ranges -join ' and at ') bytes"
    Assert-True ((Get-Json '/api/updates/status' $reception).availableVersion -eq $good) 'the receptionist sees the button too'
    $served = [Text.Encoding]::UTF8.GetString((Invoke-WebRequest -Uri "$api/api/updates/station/update.json" -TimeoutSec 20).RawContentStream.ToArray()) | ConvertFrom-Json
    Assert-True ($served.version -eq $n) "the stations are not offered $good before the server runs it (they get $($served.version))"
    Set-Switch '{ "download": false }'
    $status = Invoke-Check $token
    Assert-True (-not $status.availableVersion -and $status.notApprovedVersion -eq $good) "the switch is off again: the button for $good is gone"
    $press = Send-Json '/api/updates/start-at-any-hour' @{ version = $good } $token
    Assert-True ($press.Status -eq 409 -and $press.Body.code -eq 'update_not_approved') "its start is refused, also the manager's (HTTP $($press.Status), $($press.Body.code))"
    Set-Switch '{ "download": true }'
    Assert-True ((Invoke-Check $token).availableVersion -eq $good) 'the switch is on again: the button is back'
    Stop-UpdateHost   # from here to step 7 no update address is alive
    Set-ButtonHours $token 2 4
    Assert-OutsideHours $good $reception 'the receptionist'
    $press = Send-Json '/api/updates/start-at-any-hour' @{ version = $good } $reception
    Assert-True ($press.Status -eq 403) "the manager's button is not for a receptionist (HTTP $($press.Status))"
    Assert-True (-not (Test-UpdateTask 'Server') -and (Get-RunningVersion) -eq $n) 'nothing was started'
    Set-ButtonHours $token -1 6
    Assert-True (-not (Get-Json '/api/updates/status' $reception).isOutsideHours) 'in its hours the button shows'

    # 5. ---------------------------------------------------------------------------------------------------------------
    Write-Step '5. One press by a standard user; the setup is killed in the middle'
    # The station's unsent work: its app signs in, then the server goes off and the cashier sells.
    $cafeteriaExe = Join-Path $appDir 'Cafeteria\Gym.Cafeteria.exe'
    $stationFile = Join-Path $dataRoot 'station.json'
    $settings = Get-Content -Raw $stationFile | ConvertFrom-Json
    $settings | Add-Member printerName 'No printer (update test)' -Force   # never the "save as PDF" window of a PC without a printer
    [IO.File]::WriteAllText($stationFile, ($settings | ConvertTo-Json -Depth 10))
    Assert-True ((Get-AppVersion 'Cafeteria\Gym.Cafeteria.exe') -like "$n*") "the Cafeteria app is version $n"
    $window = Enter-Cafeteria (Start-Process $cafeteriaExe -PassThru) $adminUser $password 'Water'
    Stop-Service $product.server.service
    Assert-True ((Get-RunningVersion) -eq '') 'the server is off'
    $said = Invoke-CafeteriaSale $window 'Water' 'sent when the server is back|عند عودة الاتصال'
    Assert-True ([bool]$said) "a sale without the server, the app says: $said"
    Close-Cafeteria   # at once, like a power cut: the sale is only on this PC
    Start-Service $product.server.service
    Wait-Until { (Get-RunningVersion) -eq $n } 120 'the server runs again'
    Assert-True ((Get-StationSales) -eq '0, 0, 0') 'the server does not have that sale'
    $stationDataBefore = Get-StationData
    Assert-True ($stationDataBefore -match 'cafeteria\.db [0-9A-F]{64}') "the station's data: $(@($stationDataBefore -split "`n").Count) files"
    # Another program holds the Cafeteria app's file: the station setup will not be able to replace it (step 6).
    $holder = [IO.File]::Open($cafeteriaExe, 'Open', 'Read', 'Read')

    Start-Writer $token 'A'
    $adminApp = Start-Process (Join-Path $appDir 'Admin\Gym.Admin.exe') -PassThru
    Start-Sleep -Seconds 15
    $out = Invoke-AsStandardUser @"
`$answer = Invoke-RestMethod -Method Post -Uri '$api/api/updates/start' -Headers @{ Authorization = 'Bearer $reception' } -ContentType 'application/json' -Body '{"version":"$good"}' -UseBasicParsing
"installing: `$(`$answer.isInstalling)"
"@
    Assert-True ($out -match 'installing: True') "a standard user pressed the button: $out"
    $setupName = "$($product.server.setupName)-$good"
    Wait-Until { @(Get-Process -Name $setupName, "$setupName.tmp" -ErrorAction SilentlyContinue).Count -gt 0 } 180 'the setup runs'
    Assert-True (Test-Path (Join-Path $serverUpdates 'hold')) 'the server takes no work while the new version is tried'
    $dump = @(Get-ChildItem (Join-Path $dataRoot 'backups') -Filter "$($product.server.database)-before-update-*.dump")
    Assert-True ($dump.Count -eq 1 -and $dump[0].Length -gt 10KB) "the database copy is outside the backup names: $($dump[0].Name)"
    $setupLog = Join-Path $serverUpdates "logs\setup-$good.log"
    Wait-Until { (Test-Path $setupLog) -and (Select-String -Path $setupLog -Pattern 'Dest filename' -Quiet -ErrorAction SilentlyContinue) } 180 'the setup copies files'
    # Like a power cut: updater and setup are gone at once. The task starts the updater again (at the start of the PC, or
    # after at most 5 minutes; here it is run at once).
    Get-Process -Name 'Gym.Updater' -ErrorAction SilentlyContinue | Where-Object Path -like "$serverUpdates\run\*" | Stop-Process -Force
    Get-Process -Name $setupName, "$setupName.tmp" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 3
    Assert-True (@(Get-Process -Name $setupName, "$setupName.tmp" -ErrorAction SilentlyContinue).Count -eq 0) 'the setup and the updater were killed in the middle'
    Assert-True (Test-UpdateTask 'Server') 'the update task is still there'
    & schtasks.exe /Run /TN "$($product.name) Update (Server)" | Out-Null
    Wait-Until { $r = Get-LastResult $serverUpdates; $r -and $r.to -eq $good -and -not (Test-UpdateTask 'Server') } 900 "the update to $good ends"
    $result = Get-LastResult $serverUpdates
    Assert-True ($result.outcome -eq 'Succeeded') "result: $($result.outcome) $($result.message)"
    Assert-True ((Get-RunningVersion) -eq $good -and (Get-InstalledVersion 'server') -eq $good) "version $good runs"
    Assert-True ((Invoke-Sql 'SELECT note FROM update_test') -eq 'good') 'its migration ran once'
    Assert-True (-not (Test-Path (Join-Path $serverUpdates 'hold')) -and -not (Test-Path (Join-Path $serverUpdates 'rollback'))) 'nothing of the update is left behind'
    Assert-NothingLost "update to $good with a killed setup"
    Assert-Data "after $good"
    $adminApp.Refresh()
    Assert-True $adminApp.HasExited 'the open Admin app was closed'
    Wait-Until { @(Get-Process 'Gym.Admin' -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $appDir 'Admin\Gym.Admin.exe')).Count -gt 0 } 60 'the Admin app opens again by itself'
    $script:checks++
    Write-Host '  ok  the Admin app opened again by itself'
    Get-Process 'Gym.Admin' -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $appDir 'Admin\Gym.Admin.exe') | Stop-Process -Force

    # 6. ---------------------------------------------------------------------------------------------------------------
    Write-Step '6a. The station follows from the server, but its setup fails in the middle'
    $stationLog = Join-Path $stationUpdates 'logs\station.log'
    $stationJob = Join-Path $stationUpdates 'job.json'
    Wait-Until { (Read-Shared $stationJob) -match '"phase":\s*"RollingBack"' } 600 'the station setup fails'
    # The way back waits for the held file (close-apps.ps1, 60 s): time to look at what the failed setup left.
    Assert-True ((Get-AppVersion 'Reception\Gym.Reception.exe') -like "$good*" -and (Get-AppVersion 'Cafeteria\Gym.Cafeteria.exe') -like "$n*") `
        "it stopped half way: Reception $(Get-AppVersion 'Reception\Gym.Reception.exe'), Cafeteria $(Get-AppVersion 'Cafeteria\Gym.Cafeteria.exe')"
    $holder.Dispose()
    $holder = $null
    Wait-Until { (Get-LastResult $stationUpdates) -and -not (Test-UpdateTask 'Station') } 600 'the failed station update ends'
    $result = Get-LastResult $stationUpdates
    Assert-True ($result.outcome -eq 'RolledBack' -and $result.from -eq $n -and $result.to -eq $good) "station result: $($result.outcome) $($result.from) <- $($result.to): $($result.message)"
    Assert-True ((Get-InstalledVersion 'station') -eq $n) "Windows says the station has $n"
    foreach ($app in 'Reception\Gym.Reception.exe', 'Cafeteria\Gym.Cafeteria.exe') { Assert-True ((Get-AppVersion $app) -like "$n*") "$app is $n again" }
    Assert-True ((Get-StationData) -eq $stationDataBefore) "the station's data is unchanged, byte for byte, with the unsent sale"
    Assert-True ((Get-RunningVersion) -eq $good) "the server still runs $good"
    Wait-Until { (Get-Service $product.station.service).Status -eq 'Running' } 60 'the station updater runs again'
    Start-Sleep -Seconds 45
    Assert-True ((Get-InstalledVersion 'station') -eq $n -and -not (Test-UpdateTask 'Station')) 'the station does not try the same version again at once'

    Write-Step "6b. The station's version $n sends its sale to the server's version $good"
    Assert-True ((Get-StationSales) -eq '0, 0, 0') 'the sale is still only on the station'
    $cafeteria = Start-Process $cafeteriaExe -PassThru
    $window = Enter-Cafeteria $cafeteria $adminUser $password 'Water'
    Wait-Until { (Get-StationSales) -ne '0, 0, 0' } 120 'the sale arrives at the server'
    Start-Sleep -Seconds 75   # one more round of the sync (every minute)
    Assert-True ((Get-StationSales) -eq '1, 1, 1') "the sale is on the server once (sales, numbers, pieces: $(Get-StationSales))"
    $firstSale = Invoke-Sql 'SELECT local_number FROM sales WHERE local_number IS NOT NULL'
    $lines, $pieces = $script:salesBefore.Split(' ')
    $script:salesBefore = "$([int]$lines + 1) $([int]$pieces + 1)"
    Assert-Data 'with the station''s sale'

    Write-Step '6c. The update is tried again, with the app open'
    # A version that failed is tried again after six hours: the failure is made seven hours old.
    $resultFile = Join-Path $stationUpdates 'result.json'
    $failed = Get-Content -Raw $resultFile | ConvertFrom-Json
    $failed.at = [DateTimeOffset]::Now.AddHours(-7).ToString('o')
    $seen = @(Get-Content $stationLog).Count
    [IO.File]::WriteAllText($resultFile, ($failed | ConvertTo-Json))
    Wait-Until { $r = Get-LastResult $stationUpdates; $r -and $r.outcome -ne 'RolledBack' -and -not (Test-UpdateTask 'Station') } 900 "the station update to $good ends"
    $lines = @(Get-Content $stationLog | Select-Object -Skip $seen)
    $taken = $lines | Where-Object { $_ -match "The server runs $([regex]::Escape($good)): taking" } | Select-Object -First 1
    $installing = $lines | Where-Object { $_ -match "Installing $([regex]::Escape($good)) \(\d+ app" } | Select-Object -First 1
    Assert-True ($taken -and $installing) "the station took the setup from the server: $installing"
    $waited = [int]([datetime]$installing.Substring(0, 19) - [datetime]$taken.Substring(0, 19)).TotalSeconds
    Assert-True ($waited -ge 115) "the open Cafeteria app had its two minutes ($waited s)"
    $cafeteria.Refresh()
    Assert-True $cafeteria.HasExited 'the old Cafeteria app is closed'
    Wait-Until { Get-CafeteriaProcess } 60 'the Cafeteria app opens again by itself'
    $script:checks++
    Write-Host '  ok  the Cafeteria app opened again by itself'
    $result = Get-LastResult $stationUpdates
    Assert-True ($result.outcome -eq 'Succeeded') "station result: $($result.outcome) $($result.message)"
    Assert-True ((Get-InstalledVersion 'station') -eq $good -and (Get-Item $cafeteriaExe).VersionInfo.FileVersion -like "$good*") "the station has $good"
    Assert-True ((Get-Service $product.station.service).Status -eq 'Running') 'the station updater runs again'
    Assert-True (@(Get-Content $hostLog | Where-Object { $_ -match $product.station.setupName }).Count -eq 1) 'the station setup came from the server, not from the update address'
    Assert-True ((Get-StationSales) -eq '1, 1, 1') 'the sale is on the server once after the update'
    $window = Enter-Cafeteria (Get-CafeteriaProcess) $adminUser $password 'Water'
    [void](Invoke-CafeteriaSale $window 'Water' 'Synced with the server|تمت مزامنة')
    Wait-Until { (Get-StationSales) -ne '1, 1, 1' } 120 'the new version sells'
    Start-Sleep -Seconds 75
    Assert-True ((Get-StationSales) -eq '2, 2, 2') "version $good synced and sold once more (sales, numbers, pieces: $(Get-StationSales))"
    Assert-True ((Invoke-Sql "SELECT count(*) FROM sales WHERE local_number = '$firstSale'") -eq '1') "the sale made without the server, $firstSale, is on the server exactly once"
    $lines, $pieces = $script:salesBefore.Split(' ')
    $script:salesBefore = "$([int]$lines + 1) $([int]$pieces + 1)"
    Close-Cafeteria
    Assert-Data 'after the station update'

    # 7. ---------------------------------------------------------------------------------------------------------------
    Write-Step '7. A setup changed on the disk after its check'
    Start-UpdateHost
    Start-OwnHost
    Set-Offer $bad
    $token = Get-Token $adminUser
    Assert-True ((Invoke-Check $token).availableVersion -eq $bad) "the button shows $bad"
    $package = Join-Path $serverUpdates "packages\$bad\$($product.server.setupName)-$bad.exe"
    $stream = [IO.File]::Open($package, 'Open', 'ReadWrite')
    try { $stream.Position = 5000; $old = $stream.ReadByte(); $stream.Position = 5000; $stream.WriteByte($old -bxor 1) } finally { $stream.Dispose() }
    Set-ButtonHours $token 2 4
    Assert-OutsideHours $bad $token 'the manager'
    Assert-True ((Send-Json '/api/updates/start-at-any-hour' @{ version = $bad } $token).Status -eq 200) "the manager's button works outside the hours: pressed"
    Wait-Until { $r = Get-LastResult $serverUpdates; $r.to -eq $bad -and -not (Test-UpdateTask 'Server') } 240 'the updater looks at the setup'
    $result = Get-LastResult $serverUpdates
    Assert-True ($result.outcome -eq 'Cancelled' -and $result.error -eq 'update_bad_file') "refused before anything was changed: $($result.outcome), $($result.error)"
    Assert-True ((Get-RunningVersion) -eq $good) "version $good still runs"
    $token = Get-Token $adminUser
    Assert-True ((Invoke-Check $token).availableVersion -eq $bad) 'the button is still there'
    Assert-True ((Get-FileHash $package).Hash -eq (Get-FileHash (Join-Path $SetupsDir "$bad\$($product.server.setupName)-$bad.exe")).Hash) 'the next look downloaded the damaged file again'

    # 8. ---------------------------------------------------------------------------------------------------------------
    Write-Step '8. The new version''s migration fails'
    $rows = Invoke-Sql 'SELECT count(*) FROM members'
    Start-Writer $token 'B'
    Remove-Item (Join-Path $serverUpdates 'result.json')
    Set-ButtonHours $token -1 6
    Assert-True ((Send-Json '/api/updates/start' @{ version = $bad } $token).Status -eq 200) 'pressed'
    Wait-Until { (Get-LastResult $serverUpdates) -and -not (Test-UpdateTask 'Server') } 1200 'the update ends'
    $result = Get-LastResult $serverUpdates
    Assert-True ($result.outcome -eq 'RolledBack') "result: $($result.outcome) $($result.error) $($result.message)"
    $rolledBack = Get-Content -Raw (Join-Path $serverUpdates 'logs\update.log')
    Assert-True ($rolledBack -match 'The database is as it was before the update') 'the database copy was restored'
    Assert-True ((Get-RunningVersion) -eq $good -and (Get-InstalledVersion 'server') -eq $good) "version $good is back"
    Assert-NothingLost 'after the failed update'
    Assert-Data 'after the failed update'
    Assert-True ([int](Invoke-Sql 'SELECT count(*) FROM members') -gt [int]$rows) 'and the gym works on'
    Assert-True ((Invoke-Sql "SELECT count(*) FROM pg_database WHERE datname LIKE '%update%'") -eq '0') 'no helper database is left'
    $token = Get-Token $adminUser
    $status = Get-Json '/api/updates/status' $token
    Assert-True ($status.lastResult.outcome -eq 'RolledBack' -and $status.lastResult.from -eq $good) "the apps can say it: $($status.lastResult.outcome), $($status.lastResult.errorCode)"
    Start-Sleep -Seconds 40
    Assert-True ((Get-InstalledVersion 'station') -eq $good) "the station stayed at $good"

    # 9. ---------------------------------------------------------------------------------------------------------------
    Write-Step '9. Uninstall'
    Copy-UpdaterLogs   # the uninstallers remove them
    foreach ($role in 'station', 'server') {
        $key = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$($product.$role.appId)_is1"
        Invoke-Setup (Get-ItemProperty $key).UninstallString.Trim('"') "uninstall-$role.log"
        Wait-Until { -not (Test-Path $key) } 180 "the $role uninstaller ends"
    }
    Assert-True (-not (Get-Service $product.station.service -ErrorAction SilentlyContinue)) 'the updater service is gone'
    Assert-True (-not (Test-Path (Join-Path $appDir 'Updates')) -and -not (Test-Path (Join-Path $appDir 'Updater'))) 'the updater''s files are gone'
    Assert-True (-not (Test-Path (Join-Path $dataRoot 'update-answers'))) 'the answers folder is gone'

    Write-Host "`nAll $($script:checks) checks passed in $([int]((Get-Date) - $script:started).TotalMinutes) minutes."
} catch {
    Write-Host "::error::$($_.Exception.Message)"
    Write-Host $_.ScriptStackTrace
    $exitCode = 1
} finally {
    if ($holder) { $holder.Dispose() }
    Stop-Writer
    Stop-UpdateHost
    Copy-UpdaterLogs
    if ($exitCode -ne 0) {
        foreach ($file in Get-ChildItem $LogDir -Recurse -Include 'update.log', 'station.log') {
            Write-Host "===== $($file.FullName)"
            Get-Content $file -Tail 60 | Write-Host
        }
    }
    & net.exe user $standardUser /delete 2>&1 | Out-Null
}
exit $exitCode
