# run-wonderland-joint.ps1 -WonderlandDll PATH [-Timeout SEC] : AwayFromHome 1.0.19 x Wonderland 1.13.1 joint test, two boots
# of one world on a headless dedicated server (src/JointPhase.cs has the checks, J0 to J7).
#
# ALWAYS through the machine's gate (one heavy job for both boots):
#   powershell -NoProfile -ExecutionPolicy Bypass -File $env:USERPROFILE\valheim-testbed\heavy.ps1 6G afh-wl-joint <this file> -WonderlandDll <path>
#
# Boots a PRIVATE copy of the dedicated server (%USERPROFILE%\valheim-testbed\autotest-awayfromhome\server-game, never the Steam
# install) with BepInEx 5.4.2360 + Wonderland (the DLL given, read-only use of its folder) + Newtonsoft (libs-Tools) + AwayFromHome
# (bin/) + the AFHStoreTest driver, on a fresh world in the run folder.
#   Boot 1: AwayFromHome StoreWidth = 6. The driver stocks a stone, drops a matching item, a serving and a control, lets the vacuum
#           run, stocks column 6, saves the world and writes state.txt. The server is then stopped.
#   Boot 2: the same world, StoreWidth = 4 (a lowered setting). The driver finds the stone, checks nothing was lost, lets the vacuum
#           write into it again, and checks again.
# No client joins: a 1.0.18 client being refused (J7) is NOT ASSESSED here.
# The registry (HKCU\Software\IronGate) is exported before and put back after.
# Exit 0 PASS, 1 FAIL, 4 NOT ASSESSED, 2/3 could not run.
param([string]$WonderlandDll = "", [string]$WonderlandSha = "", [int]$Timeout = 600)
$ErrorActionPreference = 'Stop'
$Afh = (Resolve-Path "$PSScriptRoot\..\..").Path
$Root = (Resolve-Path "$Afh\..").Path
$LT = "$Root\libs-Tools"
$Steam = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim dedicated server'
$Base = "$env:USERPROFILE\valheim-testbed\autotest-awayfromhome"
$Game = "$Base\server-game"
$PackZip = "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip"
$Pack = "$Base\pack\BepInExPack_Valheim"
$AfhDll = "$Afh\bin\Release\net48\AwayFromHome.dll"
$Drv = "$PSScriptRoot\bin\AFHStoreTest.dll"
$Newton = "$LT\Newtonsoft.Json.dll"
$Out = "$Base\wl-joint-" + (Get-Date -Format 'yyyyMMdd-HHmmss')

if (-not $WonderlandDll) { Write-Output 'wl-joint: -WonderlandDll is required (the Wonderland 1.13.1 build under test)'; exit 2 }
$need = @($WonderlandDll, $AfhDll, $Drv, $Newton, $PackZip, "$Steam\valheim_server.exe")
foreach ($f in $need) { if (-not (Test-Path $f)) { Write-Output "wl-joint: missing $f"; exit 2 } }
$newer = @(Get-ChildItem $Afh -Filter *.cs -File | Where-Object { $_.LastWriteTime -gt (Get-Item $AfhDll).LastWriteTime })
if ($newer.Count) { Write-Output "wl-joint: $($newer[0].Name) is newer than $AfhDll - rebuild first"; exit 2 }
$newerD = @(Get-ChildItem "$PSScriptRoot\src" -Filter *.cs -File | Where-Object { $_.LastWriteTime -gt (Get-Item $Drv).LastWriteTime })
if ($newerD.Count -or (Get-Item $AfhDll).LastWriteTime -gt (Get-Item $Drv).LastWriteTime) { Write-Output "wl-joint: the driver is older than its source or the mod - rebuild it"; exit 2 }
if (@(Get-Process valheim_server, valheim -ErrorAction SilentlyContinue).Count -gt 0) { Write-Output 'wl-joint: a Valheim client or server is already running: not starting'; exit 3 }

New-Item -ItemType Directory -Force $Out, "$Out\saves" | Out-Null
robocopy $Steam $Game /MIR /XD BepInEx /XF winhttp.dll doorstop_config.ini /R:2 /W:5 /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { Write-Output "wl-joint: copying the server failed (robocopy $LASTEXITCODE)"; exit 2 }
if (-not (Test-Path $Pack)) { Expand-Archive $PackZip (Split-Path $Pack) -Force }
Copy-Item "$Pack\winhttp.dll", "$Pack\doorstop_config.ini" $Game -Force

$Prof = "$Out\profile"
foreach ($d in 'BepInEx\plugins\Wubarrk-Wonderland', 'BepInEx\plugins\Wubarrk-AwayFromHome', 'BepInEx\plugins\AFHStoreTest', 'BepInEx\patchers', 'BepInEx\config') { New-Item -ItemType Directory -Force "$Prof\$d" | Out-Null }
Copy-Item "$Pack\BepInEx\core" "$Prof\BepInEx\" -Recurse
Copy-Item "$Pack\BepInEx\config\BepInEx.cfg" "$Prof\BepInEx\config\"
Copy-Item $WonderlandDll, $Newton "$Prof\BepInEx\plugins\Wubarrk-Wonderland\"
Copy-Item $AfhDll, "$Afh\bin\Release\net48\AwayFromHome.pdb" "$Prof\BepInEx\plugins\Wubarrk-AwayFromHome\"
Copy-Item $Drv "$Prof\BepInEx\plugins\AFHStoreTest\"
$utf8 = New-Object Text.UTF8Encoding($false)
$hashes = Get-ChildItem "$Prof\BepInEx\plugins" -Recurse -Filter *.dll | ForEach-Object { "$((Get-FileHash $_.FullName).Hash.ToLower())  $($_.FullName.Substring($Prof.Length + 1))" }
"date $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss'); Wonderland from $WonderlandDll" | Tee-Object "$Out\run-info.txt"
$hashes | Tee-Object -Append "$Out\run-info.txt"

$RegKey = 'HKCU\Software\IronGate'
cmd /c "reg export `"$RegKey`" `"$Out\registry-before.reg`" /y >nul 2>&1"
$used = @(Get-NetUDPEndpoint -ErrorAction SilentlyContinue | ForEach-Object LocalPort)
$Port = @(2584, 2586, 2588, 2590) | Where-Object { $used -notcontains $_ -and $used -notcontains ($_ + 1) } | Select-Object -First 1
if (-not $Port) { Write-Output 'wl-joint: ports 2584-2591 are all in use'; exit 3 }

. (Join-Path $PSScriptRoot '..\stop-game.ps1')
function Start-Boot([string]$mode, [int]$width) {
  # Only the setting under test is written; BepInEx fills in the rest of the file on boot.
  $cfg = "$Prof\BepInEx\config\wubarrk.AwayFromHome.cfg"
  if (Test-Path $cfg) { $t = Get-Content $cfg -Raw -Encoding utf8; $t = $t -replace '(?m)^StoreWidth = \d+', "StoreWidth = $width" }
  else { $t = "[1 - General]`r`n`r`nStoreWidth = $width`r`n" }
  [IO.File]::WriteAllText($cfg, $t, $utf8)
  $bo = "$Out\$mode"
  New-Item -ItemType Directory -Force $bo | Out-Null
  $env:SteamAppId = '892970'; $env:AFHST_OUT = $bo; $env:AFHST_MODE = $mode; $env:AFHST_TIMEOUT = "$Timeout"
  $p = $null; $left = -1; $fin = $false; $early = $false
  try {
  $p = Start-Process -FilePath "$Game\valheim_server.exe" -WorkingDirectory $Game -PassThru -WindowStyle Hidden -ArgumentList @(
    '--doorstop-enabled', 'true', '--doorstop-target-assembly', "`"$Prof\BepInEx\core\BepInEx.Preloader.dll`"",
    '-nographics', '-batchmode', '-name', 'AFHWonderlandJoint', '-port', "$Port", '-world', 'AFHWLJoint', '-password', 'afhwljoint12',
    '-public', '0', '-savedir', "`"$Out\saves`"", '-logFile', "`"$bo\console.log`"")
  Write-Output "wl-joint: $mode (StoreWidth $width) server pid $($p.Id), port $Port, waiting up to $($Timeout + 240) s for $bo\done.txt"
  $t0 = Get-Date; $fin = $false
  while (-not $p.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt ($Timeout + 240)) {
    Start-Sleep -Seconds 5
    if (Test-Path "$bo\done.txt") { $fin = $true; break }
  }
  $early = $p.HasExited
  }
  finally { $left = Stop-RigGame $p $Game }   # a rig never returns while a game it started is alive (..\stop-game.ps1)
  foreach ($v in 'SteamAppId', 'AFHST_OUT', 'AFHST_MODE', 'AFHST_TIMEOUT') { Remove-Item "Env:\$v" -ErrorAction SilentlyContinue }
  Copy-Item "$Prof\BepInEx\LogOutput.log" "$bo\LogOutput.log" -ErrorAction SilentlyContinue
  return @{ Finished = $fin; Early = $early; Dir = $bo; Left = $left }
}

$b1 = Start-Boot 'joint1' 6
$b2 = if ($b1.Finished -and (Test-Path "$Out\state.txt")) { Start-Boot 'joint2' 4 } else { $null }

cmd /c "reg export `"$RegKey`" `"$Out\registry-after.reg`" /y >nul 2>&1"
$regDiff = @(Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-after.reg"))
if ($regDiff.Count -gt 0) { cmd /c "reg delete `"$RegKey`" /f >nul 2>&1"; cmd /c "reg import `"$Out\registry-before.reg`" >nul 2>&1" }
cmd /c "reg export `"$RegKey`" `"$Out\registry-restored.reg`" /y >nul 2>&1"
$regRestored = -not (Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-restored.reg"))

$rows = @()
$allErrs = @(); $ours = @()
foreach ($b in @($b1, $b2)) {
  if (-not $b) { continue }
  Write-Output "==== $(Split-Path $b.Dir -Leaf): driver log"
  if (Test-Path "$($b.Dir)\driver.log") { Get-Content "$($b.Dir)\driver.log" -Encoding utf8 }
  $L = if (Test-Path "$($b.Dir)\LogOutput.log") { Get-Content "$($b.Dir)\LogOutput.log" -Encoding utf8 } else { @() }
  Write-Output "==== $(Split-Path $b.Dir -Leaf): AwayFromHome / Wonderland vacuum lines"
  $L | Where-Object { $_ -match 'AwayFromHome v|Wonderland v|ContainerRegistry|\[Vacuum\]|kept \d+ wide|put out one' } | Select-Object -First 40
  $e = @($L | Where-Object { $_ -match '\[(Error|Fatal)|Exception' })
  $allErrs += $e
  $ours += @($e | Where-Object { $_ -match 'AwayFromHome|Wonderland|AFHST' })
  if (Test-Path "$($b.Dir)\results.tsv") { $rows += @(Get-Content "$($b.Dir)\results.tsv" -Encoding utf8 | Select-Object -Skip 1) }
}
# Wonderland 1.13.1's registry rebuild after late ZNetScene.Awake registrations (the contract's 4th point), from boot 1's log.
$L1 = if (Test-Path "$($b1.Dir)\LogOutput.log") { Get-Content "$($b1.Dir)\LogOutput.log" -Encoding utf8 } else { @() }
$reg = @($L1 | Where-Object { $_ -match "\[ContainerRegistry\] rebuilt after other mods' registrations" }) | Select-Object -First 1
$rows += ("{0}`trig`tJR Wonderland rebuilt its container registry after the late registrations, with AFH_KeeperStone among the new`t{1}" -f $(if ($reg -and $reg -match 'new:.*AFH_KeeperStone') { 'PASS' } else { 'FAIL' }), $(if ($reg) { $reg.Trim() } else { 'no rebuild line in boot 1 LogOutput.log' }))
$wh = (Get-FileHash $WonderlandDll).Hash.ToLower()
if ($WonderlandSha) { $rows += ("{0}`trig`tJW the Wonderland DLL under test is the build handed over`tsha256 {1} (expected {2})" -f $(if ($wh -eq $WonderlandSha.ToLower()) { 'PASS' } else { 'FAIL' }), $wh, $WonderlandSha.ToLower()) }
$rows += ("{0}`trig`tregistry $RegKey exactly as before after the run`t{1}" -f $(if ($regRestored) { 'PASS' } else { 'FAIL' }), $(if ($regDiff.Count) { 'written by the run; put back' } else { 'untouched' }))
$rows += ("{0}`trig`t0 error / exception lines naming AwayFromHome, Wonderland or the driver`t{1} of {2} error lines" -f $(if ($ours.Count -eq 0) { 'PASS' } else { 'FAIL' }), $ours.Count, $allErrs.Count)
Write-Output "==== $($allErrs.Count) error / exception line(s), $($ours.Count) naming AwayFromHome / Wonderland / the driver"
$allErrs | Group-Object | ForEach-Object { "  $($_.Count)x $($_.Name)" } | Select-Object -First 25
$leftAlive = (@($b1, $b2) | Where-Object { $_ } | ForEach-Object { $_.Left } | Measure-Object -Sum).Sum
if ($null -eq $leftAlive) { $leftAlive = -1 }
$rows += ("{0}`trig`tno Valheim process from this rig's own game folder is left running when the run ends`t{1} left (after each boot)" -f $(if ($leftAlive -eq 0) { 'PASS' } else { 'FAIL' }), $leftAlive)
[IO.File]::WriteAllLines("$Out\results-all.tsv", [string[]]$rows, (New-Object System.Text.UTF8Encoding($false)))   # no byte-order mark: with one, the first row never reads as a PASS line (design check)
$p_ = @($rows | Where-Object { $_ -match "^PASS`t" }).Count
$f_ = @($rows | Where-Object { $_ -match "^FAIL`t" }).Count
$n_ = @($rows | Where-Object { $_ -match "^NA`t" }).Count
Write-Output '==== results'
$rows | ForEach-Object { $_ -replace "`t", '  ' }
$why = ''
if (-not $b1.Finished) { $why = $(if ($b1.Early) { 'boot 1: the server exited before the driver finished' } else { 'boot 1: no done.txt in time' }) }
elseif (-not $b2) { $why = 'boot 1 left no state.txt, so boot 2 did not run' }
elseif (-not $b2.Finished) { $why = $(if ($b2.Early) { 'boot 2: the server exited before the driver finished' } else { 'boot 2: no done.txt in time' }) }
elseif ($n_ -gt 0) { $why = "$n_ check(s) not assessed" }
$v = if ($f_ -gt 0) { 'FAIL' } elseif ($why) { 'NOT ASSESSED' } else { 'PASS' }
Write-Output "==== VERDICT: $v  ($p_ pass, $f_ fail, $n_ not assessed of $($rows.Count) checks)"
if ($why) { Write-Output "     not assessed because: $why" }
Write-Output "all output: $Out"
Add-Content "$Out\results-all.tsv" "VERDICT`t$v" -Encoding utf8
exit $(switch ($v) { 'PASS' { 0 } 'FAIL' { 1 } default { 4 } })
