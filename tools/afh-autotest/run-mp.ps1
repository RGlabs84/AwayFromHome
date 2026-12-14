# run-mp.ps1 [-Keep] [-Dry] : Away From Home's TWO-PARTY test on WINDOWS (AwayFromHome 1.0.19, 2026-12-13; Order of Ops v1 step 9).
# New in 1.0.19 (AFH had no two-player rig: a gap under hard rule 1). Copied from Fatty's tools/fatty-autotest/run-mp.ps1 (itself
# Njord's); the driver's half is src/Multiplayer.cs.
#
# A throwaway dedicated server (port 2650, not public, its own save folder) running the STAGED AwayFromHome
# (HexiumDist\plugins\AwayFromHome.dll) + the driver in its server role (StoreWidth 6, StoreHeight 3, MaxSitesPerPlayer 1; the
# client is not on the admin list), and the real Valheim client (windowed 1920 x 1080) joining it twice:
#   session 1, AwayFromHome 1.0.19 (the staged DLL): M1 the version handshake accepts it; M2 the server's settings are what the client
#     runs on; M3 its own stone opens 6 by 3; M4 the server refuses its admin removal (not an admin); M5 the server accepts a leash change
#     on its own stone; M6 the server refuses a leash change on someone else's stone; M7 the hammer refuses a second stone past the cap;
#   session 2, AwayFromHome 1.0.18 (plugins/AwayFromHome.dll out of HexiumDist\AwayFromHome-v1.0.18.zip, the published package):
#     M8 the 1.0.19 server's version check refuses it.
#     Session 1 also runs phase D (D7.1): M9 the F7 window stays shut for a non-admin on the server's answer; M9b the server puts
#     the client on its admin list and the same F7 opens it; M9c taken off again, the window closes.
# Then the server is stopped WITH A SAVE (stop-request.txt; a hidden Windows server cannot be sent Ctrl+C).
#   session 3 (D2.6, 1.0.19): the server is booted AGAIN on the published 1.0.18, without the driver (its server role names
#     1.0.19-only settings), and the client joins on the staged DLL: M10 the 1.0.18 server is refused by the client's own version
#     check, and the text the player sees is recorded. That boot is a throwaway: stopped by the rig, its log kept apart.
# The client's characters and worlds go to <run>\client-saves, the server's to <run>\saves; the registry (HKCU\Software\IronGate)
# is exported before and put back after, and the real game data (AppData\LocalLow\IronGate, Steam Cloud 892970) is hashed before
# and after. The client copy is shared with run-autotest.ps1 (autotest-awayfromhome\client-game); both refuse while any Valheim runs.
#
# ALWAYS through the gate, from the mod folder (a server AND a client: one heavy job):
#     powershell -NoProfile -ExecutionPolicy Bypass -File $env:USERPROFILE\valheim-testbed\heavy.ps1 12G afh-mp powershell -NoProfile -ExecutionPolicy Bypass -File tools\afh-autotest\run-mp.ps1
# Needs: Steam running, both Valheim installs, the staged DLL and the driver (AFHAutoTest.csproj -> bin\AFHAutoTest.dll).
# It takes over the screen for ~10 minutes: run it only on the owner's go.
# Results: %USERPROFILE%\valheim-testbed\autotest-awayfromhome-mp\runs\<stamp>\ . Exit 0 PASS, 1 FAIL, 2 setup error, 3 not safe to start, 4 NOT ASSESSED.
param([switch]$Keep, [switch]$Dry)
$ErrorActionPreference = "Stop"

$Here = $PSScriptRoot
$Mod = (Resolve-Path "$Here\..\..").Path
$LT = (Resolve-Path "$Mod\..\libs-Tools").Path
$BepZip = "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip"
$SteamRoot = "C:\Program Files (x86)\Steam"
$SteamClient = "$SteamRoot\steamapps\common\Valheim"
$SteamServer = "$SteamRoot\steamapps\common\Valheim dedicated server"
$TB = "$env:USERPROFILE\valheim-testbed"
$Base = "$TB\autotest-awayfromhome-mp"
$ClientGame = "$TB\autotest-awayfromhome\client-game"
$ServerGame = "$Base\server-game"
$Pack = "$Base\pack"
$ModDll = "$Mod\HexiumDist\plugins\AwayFromHome.dll"   # the staged DLL: the one that ships
$OldZip = "$Mod\HexiumDist\AwayFromHome-v1.0.18.zip"  # the published 1.0.18 package, for M8
$DriverDll = "$Here\bin\AFHAutoTest.dll"
$Port = 2650; $Password = "afhmp2650"   # throwaway local test server only, not public
$Version = (Select-String "$Mod\Plugin.cs" -Pattern 'PluginVersion = "([^"]+)"').Matches[0].Groups[1].Value
$Ts = Get-Date -Format yyyyMMdd-HHmmss
$W = "$Base\runs\$Ts"

function Log($text) { $line = "[mp $(Get-Date -Format HH:mm:ss)] $text"; Write-Output $line; Add-Content "$W\rig.log" $line -Encoding utf8 }

# ---- preflight (nothing changes before these pass) ------------------------------------------------------------------------------------------------
foreach ($f in @($ModDll, $OldZip, $DriverDll, $BepZip, "$SteamServer\valheim_server.exe", "$SteamClient\valheim.exe")) { if (-not (Test-Path $f)) { Write-Output "missing $f"; exit 2 } }
$newer = @(Get-ChildItem $Mod -Recurse -Include *.cs, *.json -File | Where-Object { $_.FullName -notmatch '\\(tools|bin|obj|HexiumDist|Unity|screenshots|review-[^\\]*)\\' -and $_.LastWriteTime -gt (Get-Item $ModDll).LastWriteTime })
if ($newer.Count -gt 0) { Write-Output "the mod source is newer than $ModDll ($($newer[0].Name)): rebuild and stage first"; exit 2 }
$newerDrv = @(Get-ChildItem "$Here\src" -Filter *.cs -File | Where-Object { $_.LastWriteTime -gt (Get-Item $DriverDll).LastWriteTime })
if ($newerDrv.Count -gt 0) { Write-Output "the driver source is newer than $DriverDll ($($newerDrv[0].Name)): rebuild first"; exit 2 }
if (-not (Get-Process steam -ErrorAction SilentlyContinue)) { Write-Output "REFUSING: Steam is not running"; exit 3 }
$foreign = @(Get-Process valheim, valheim_server -ErrorAction SilentlyContinue)
if ($foreign.Count -gt 0) { Write-Output "REFUSING: a Valheim client or server is already running (pid $($foreign.Id -join ', ')): the owner may be playing, or another job is running"; exit 3 }
$used = @(Get-NetUDPEndpoint -ErrorAction SilentlyContinue | ForEach-Object LocalPort)
if ($used -contains $Port -or $used -contains ($Port + 1)) { Write-Output "REFUSING: UDP $Port or $($Port + 1) is in use"; exit 3 }
$freeMb = [int]((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1024)
if ($freeMb -lt 9000) { Write-Output "REFUSING: only $freeMb MB of RAM free (a server and a client need about 6 GB, plus the desktop)"; exit 3 }
Write-Output "AwayFromHome $Version (staged sha256 $((Get-FileHash $ModDll).Hash.Substring(0,12))), driver $((Get-FileHash $DriverDll).Hash.Substring(0,12)), port $Port, $freeMb MB free"
if ($Dry) { exit 0 }

New-Item -ItemType Directory -Force $W, "$W\saves", "$W\client-saves", "$W\server-out", "$W\client-1", "$W\client-2", "$W\old" | Out-Null
Log "run $Ts"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$z = [IO.Compression.ZipFile]::OpenRead($OldZip)
try { $e = $z.GetEntry("plugins/AwayFromHome.dll"); [IO.Compression.ZipFileExtensions]::ExtractToFile($e, "$W\old\AwayFromHome.dll", $true) } finally { $z.Dispose() }
$OldDll = "$W\old\AwayFromHome.dll"
Log "1.0.18 DLL from the published package: sha256 $((Get-FileHash $OldDll).Hash.ToLower())"

# ---- private game copies, BepInEx, the mod --------------------------------------------------------------------------------------------------------
if (-not (Test-Path "$Pack\BepInExPack_Valheim")) { Expand-Archive $BepZip $Pack -Force }
$bp = "$Pack\BepInExPack_Valheim"
function Install-Profile($game, $afhDll) {
    Copy-Item "$bp\winhttp.dll", "$bp\doorstop_config.ini" $game -Force
    if (Test-Path "$game\BepInEx") { Remove-Item "$game\BepInEx" -Recurse -Force }
    New-Item -ItemType Directory -Force "$game\BepInEx\config", "$game\BepInEx\plugins\Wubarrk-AwayFromHome", "$game\BepInEx\plugins\AFHAutoTest" | Out-Null
    Copy-Item "$bp\BepInEx\core" "$game\BepInEx\" -Recurse -Force
    Copy-Item "$bp\BepInEx\config\BepInEx.cfg" "$game\BepInEx\config\" -Force
    Copy-Item $afhDll "$game\BepInEx\plugins\Wubarrk-AwayFromHome\AwayFromHome.dll" -Force
    Copy-Item $DriverDll "$game\BepInEx\plugins\AFHAutoTest\" -Force
}
foreach ($pair in @(@($SteamClient, $ClientGame), @($SteamServer, $ServerGame))) {
    Log "mirroring $($pair[0]) into $($pair[1]) (first time: a few GB; afterwards only what changed)"
    robocopy $pair[0] $pair[1] /MIR /XD BepInEx /XF winhttp.dll doorstop_config.ini /R:2 /W:5 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { Log "copying failed (robocopy $LASTEXITCODE)"; exit 2 }
    Install-Profile $pair[1] $ModDll
}
function Save-Hashes($tag) { Get-ChildItem "$ClientGame\BepInEx\plugins", "$ServerGame\BepInEx\plugins" -Recurse -Filter *.dll | Get-FileHash | ForEach-Object { "$($_.Hash)  $($_.Path)" } | Add-Content "$W\dll.sha256"; Add-Content "$W\dll.sha256" "# ^ $tag" }
Save-Hashes "session 1"

# ---- safety baseline: the real game data and the registry -----------------------------------------------------------------------------------------
$RealData = @("$env:USERPROFILE\AppData\LocalLow\IronGate") + @(Get-ChildItem "$SteamRoot\userdata" -Directory -ErrorAction SilentlyContinue | ForEach-Object { "$($_.FullName)\892970" } | Where-Object { Test-Path $_ })
function Hash-Real { $rows = foreach ($d in $RealData) { if (Test-Path $d) { Get-ChildItem $d -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object { "$((Get-FileHash $_.FullName -ErrorAction SilentlyContinue).Hash)  $($_.FullName)" } } }; @($rows | Sort-Object) }
$realBefore = Hash-Real
$realBefore | Set-Content "$W\real-data-before.txt"
$RegKey = "HKCU\Software\IronGate"
$hadReg = $false
cmd /c "reg query `"$RegKey`" >nul 2>&1"
if ($LASTEXITCODE -eq 0) { cmd /c "reg export `"$RegKey`" `"$W\registry-before.reg`" /y >nul 2>&1"; $hadReg = $true }
Log "safety baseline: $($realBefore.Count) real game-data file(s) hashed; registry $RegKey $(if ($hadReg) { 'exported' } else { 'absent' })"

# ---- server and client ----------------------------------------------------------------------------------------------------------------------------
$Console = "$W\server-console.log"
$script:server = $null
$script:client = $null
$MpVars = "SteamAppId", "AFH_AUTOTEST_OUT", "AFH_AUTOTEST_TIMEOUT", "AFH_AUTOTEST_SAVEDIR", "AFH_MP_ROLE", "AFH_MP_TARGET", "AFH_MP_PASSWORD", "AFH_MP_SESSION"
. (Join-Path $PSScriptRoot '..\stop-game.ps1')
$leftAlive = -1
function Clear-MpEnv { foreach ($v in $MpVars) { Remove-Item "Env:\$v" -ErrorAction SilentlyContinue } }

function Start-Server($label) {
    Clear-MpEnv
    $env:SteamAppId = "892970"; $env:AFH_AUTOTEST_OUT = "$W\server-out"; $env:AFH_MP_ROLE = "server"; $env:AFH_AUTOTEST_TIMEOUT = "3000"
    $logFile = "$W\server-console-$(Get-Date -Format HHmmss).log"
    $script:server = Start-Process "$ServerGame\valheim_server.exe" -WorkingDirectory $ServerGame -PassThru -WindowStyle Hidden -ArgumentList @(
        "--doorstop-enabled", "true", "--doorstop-target-assembly", "`"$ServerGame\BepInEx\core\BepInEx.Preloader.dll`"",
        "-nographics", "-batchmode", "-name", "AFHMP", "-port", "$Port", "-world", "AFHMP", "-password", $Password,
        "-public", "0", "-savedir", "`"$W\saves`"", "-saveinterval", "1800", "-logFile", "`"$logFile`"")
    Clear-MpEnv
    $t0 = Get-Date
    while (-not $script:server.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt 400) {
        Start-Sleep -Seconds 2
        if (Select-String -Path $logFile -Pattern "Opened Steam server" -Quiet -ErrorAction SilentlyContinue) {
            Get-Content $logFile | Add-Content $Console
            Start-Sleep -Seconds 5
            Log "server up ($label), pid $($script:server.Id), after $([int]((Get-Date) - $t0).TotalSeconds) s"
            return $true
        }
    }
    Log "server ($label) did not open for joins; see $logFile"
    return $false
}

function Stop-Server {
    if (-not $script:server -or $script:server.HasExited) { return }
    Remove-Item "$W\server-out\stop-saved.txt" -ErrorAction SilentlyContinue
    Set-Content "$W\server-out\stop-request.txt" "stop" -Encoding ascii
    Log "asked the server to save and quit (stop-request.txt)"
    $t0 = Get-Date
    while (-not $script:server.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt 90) { Start-Sleep -Seconds 1 }
    $saved = if (Test-Path "$W\server-out\stop-saved.txt") { (Get-Content "$W\server-out\stop-saved.txt" -Raw).Trim() } else { "no stop-saved.txt" }
    if (-not $script:server.HasExited) { Log "server did not quit in 90 s ($saved): killing it"; $null = Stop-RigGame $script:server $ServerGame }
    else { Log "server quit: $saved" }
    Copy-Item "$ServerGame\BepInEx\LogOutput.log" "$W\server-out\LogOutput-$(Get-Date -Format HHmmss).log" -ErrorAction SilentlyContinue
}

function Run-Client($session) {
    $O = "$W\client-$session"
    Remove-Item "$O\done.txt" -ErrorAction SilentlyContinue
    Clear-MpEnv
    $env:SteamAppId = "892970"; $env:AFH_AUTOTEST_OUT = $O; $env:AFH_AUTOTEST_TIMEOUT = "900"; $env:AFH_AUTOTEST_SAVEDIR = "$W\client-saves"
    $env:AFH_MP_TARGET = "127.0.0.1:$Port"; $env:AFH_MP_PASSWORD = $Password; $env:AFH_MP_SESSION = "$session"
    $script:client = Start-Process "$ClientGame\valheim.exe" -WorkingDirectory $ClientGame -PassThru -ArgumentList @(
        "--doorstop-enabled", "true", "--doorstop-target-assembly", "`"$ClientGame\BepInEx\core\BepInEx.Preloader.dll`"",
        "-screen-fullscreen", "0", "-screen-width", "1920", "-screen-height", "1080", "-logFile", "`"$O\Player.log`"")
    Clear-MpEnv
    Log "client session $session (pid $($script:client.Id); a Valheim window opens)"
    $t0 = Get-Date; $doneAt = $null
    while (-not $script:client.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt 1100) {
        if (-not $doneAt -and (Test-Path "$O\done.txt")) { $doneAt = Get-Date }
        if ($doneAt -and ((Get-Date) - $doneAt).TotalSeconds -gt 120) { break }
        Start-Sleep -Seconds 2
    }
    if (-not $script:client.HasExited) {
        Log "client $session still up: stopping it"
        $script:client.CloseMainWindow() | Out-Null
        if (-not $script:client.WaitForExit(20000)) { $null = Stop-RigGame $script:client $ClientGame }
    }
    $script:client = $null
    for ($i = 0; $i -lt 6 -and @(Get-Process valheim -ErrorAction SilentlyContinue).Count -gt 0; $i++) { Start-Sleep -Seconds 5 }
    Copy-Item "$ClientGame\BepInEx\LogOutput.log" "$O\" -ErrorAction SilentlyContinue
    $first = if (Test-Path "$O\results.txt") { (Get-Content "$O\results.txt" -TotalCount 1) } else { "no results" }
    Log "    $first"
}

$ranToEnd = $false
try {
    if (-not (Start-Server "first start")) { throw "server did not start" }
    Run-Client 1
    # Session 2: the same client copy with the published 1.0.18 DLL (the driver is unchanged).
    Copy-Item $OldDll "$ClientGame\BepInEx\plugins\Wubarrk-AwayFromHome\AwayFromHome.dll" -Force
    Save-Hashes "session 2 (client on 1.0.18)"
    Run-Client 2
    Stop-Server
    # Session 3 (D2.6): the server on the published 1.0.18 without the driver; the client back on the staged DLL.
    Copy-Item $OldDll "$ServerGame\BepInEx\plugins\Wubarrk-AwayFromHome\AwayFromHome.dll" -Force
    Remove-Item "$ServerGame\BepInEx\plugins\AFHAutoTest" -Recurse -Force -ErrorAction SilentlyContinue
    Copy-Item $ModDll "$ClientGame\BepInEx\plugins\Wubarrk-AwayFromHome\AwayFromHome.dll" -Force
    Save-Hashes "session 3 (server on 1.0.18 without the driver, client on the staged DLL)"
    if (-not (Start-Server "on 1.0.18")) { throw "the 1.0.18 server did not start" }
    Run-Client 3
    $null = Stop-RigGame $script:server $ServerGame
    Copy-Item "$ServerGame\BepInEx\LogOutput.log" "$W\server-old-LogOutput.log" -ErrorAction SilentlyContinue
    Log "the 1.0.18 server boot stopped (no driver on it to save; a throwaway)"
    $ranToEnd = $true
}
catch { Log "stopped early: $($_.Exception.Message)" }
finally {
    $ErrorActionPreference = "Continue"
    # a rig never returns while a game it started is alive (..\stop-game.ps1): the client first, then the server (asked to save,
    # killed if it will not go), then anything still alive from either of this rig's folders
    $leftClient = Stop-RigGame $script:client $ClientGame
    if ($script:server -and -not $script:server.HasExited) { Stop-Server }
    $leftAlive = $leftClient + (Stop-RigGame $script:server $ServerGame)
    Clear-MpEnv
    # The shared client copy goes back to the staged DLL, so run-autotest.ps1 never finds 1.0.18 left in it; the server's too,
    # with its driver (session 3 took both away).
    Copy-Item $ModDll "$ClientGame\BepInEx\plugins\Wubarrk-AwayFromHome\AwayFromHome.dll" -Force -ErrorAction SilentlyContinue
    Copy-Item $ModDll "$ServerGame\BepInEx\plugins\Wubarrk-AwayFromHome\AwayFromHome.dll" -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force "$ServerGame\BepInEx\plugins\AFHAutoTest" -ErrorAction SilentlyContinue | Out-Null
    Copy-Item $DriverDll "$ServerGame\BepInEx\plugins\AFHAutoTest\" -Force -ErrorAction SilentlyContinue
    if ($hadReg) {
        cmd /c "reg export `"$RegKey`" `"$W\registry-after-run.reg`" /y >nul 2>&1"
        cmd /c "reg delete `"$RegKey`" /f >nul 2>&1"
        cmd /c "reg import `"$W\registry-before.reg`" >nul 2>&1"
        cmd /c "reg export `"$RegKey`" `"$W\registry-restored.reg`" /y >nul 2>&1"
        $regOk = -not (Compare-Object (Get-Content "$W\registry-before.reg") (Get-Content "$W\registry-restored.reg"))
    } else {
        cmd /c "reg query `"$RegKey`" >nul 2>&1"; if ($LASTEXITCODE -eq 0) { cmd /c "reg delete `"$RegKey`" /f >nul 2>&1" }
        $regOk = $true
    }
    $realAfter = Hash-Real
    $realAfter | Set-Content "$W\real-data-after.txt"
    $realDiff = @(Compare-Object $realBefore $realAfter | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" })
}

# ---- the verdict: FAIL > NOT ASSESSED > PASS, with the denominator ---------------------------------------------------------------------------------
$Res = "$W\results.txt"
$rows = foreach ($s in "server-out", "client-1", "client-2", "client-3") {
    if (Test-Path "$W\$s\results.txt") { Get-Content "$W\$s\results.txt" -Encoding utf8 | Where-Object { $_ -match '^(PASS|FAIL|INFO|WARN)' } | ForEach-Object { "[$s] $_" } }
}
$rows += "[rig] $(if ($leftAlive -eq 0) { 'PASS' } else { 'FAIL' })  no Valheim process from this rig's own game folders is left running when the run ends ($leftAlive left)"
$rows += "[rig] $(if ($regOk) { 'PASS' } else { 'FAIL' })  the game's registry settings ($RegKey) are exactly as before"
$rows += "[rig] $(if ($realDiff.Count -eq 0) { 'PASS' } else { 'FAIL' })  the real game data ($($realBefore.Count) file(s)) is byte-identical before and after$(if ($realDiff.Count) { ': SAFETY VIOLATION ' + (($realDiff | Select-Object -First 3) -join ' | ') })"
$rows | Set-Content $Res -Encoding utf8
$nPass = @($rows | Where-Object { $_ -match '\] PASS' }).Count
$nFail = @($rows | Where-Object { $_ -match '\] FAIL' }).Count
$why = ""
function Has($file, $text) { (Test-Path $file) -and (Select-String -Path $file -SimpleMatch $text -Quiet) }
if (-not $ranToEnd) { $why = "the run stopped early (see rig.log)" }
elseif (-not (Has "$W\client-1\results.txt" "M9c")) { $why = "session 1 never reached its last check (M9c)" }
elseif (-not (Has "$W\client-2\results.txt" "M8")) { $why = "session 2 never reached its check (M8)" }
elseif (-not (Has "$W\client-3\results.txt" "M10")) { $why = "session 3 never reached its check (M10)" }
elseif (-not (Has "$W\server-out\stop-saved.txt" "saved")) { $why = "the server did not save on stop" }
$nErr = 0
foreach ($f in @(Get-ChildItem "$W\client-1\LogOutput.log", "$W\server-out\LogOutput-*.log" -ErrorAction SilentlyContinue)) {
    $hits = @(Select-String -Path $f.FullName -Pattern '\[(Error|Fatal)|Exception' | Where-Object { $_.Line -notmatch 'RESULT' -and $_.Line -match '(?i)AwayFromHome' -and $_.Line -notmatch 'AFH AutoTest' })
    $nErr += $hits.Count
    $hits | Select-Object -First 5 | ForEach-Object { "    $($f.Directory.Name)\$($f.Name): $($_.Line)" }
}
Get-Content $Res -Encoding utf8
$v = if ($nFail -gt 0 -or $nErr -gt 0) { "FAIL" } elseif ($why) { "NOT ASSESSED" } else { "PASS" }
Write-Output ""
Write-Output "==== VERDICT: $v  ($nPass pass, $nFail fail of $($nPass + $nFail) checks; $nErr AwayFromHome error lines across session 1 and the server)"
Write-Output "     note: sessions 2 and 3 (a refused join each) and the 1.0.18 server's boot are not counted for error lines: a refused join is what they are for"
if ($why) { Write-Output "     not assessed because: $why" }
Write-Output "all output: $W"
Add-Content $Res "VERDICT: $v" -Encoding utf8
if (-not $Keep) { Remove-Item "$W\client-saves" -Recurse -Force -ErrorAction SilentlyContinue }
exit $(switch ($v) { "PASS" { 0 } "FAIL" { 1 } default { 4 } })
