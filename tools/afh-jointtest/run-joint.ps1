# run-joint.ps1 [-DaZip PATH] [-Timeout SEC] : AwayFromHome 1.0.16 x DvergrAllies 1.1.0 joint test on a headless dedicated server.
#
# ALWAYS through the machine's gate (one heavy job):
#   powershell -NoProfile -ExecutionPolicy Bypass -File $env:USERPROFILE\valheim-testbed\heavy.ps1 6G afh-joint <this file>
#
# Boots a PRIVATE copy of the dedicated server (%USERPROFILE%\valheim-testbed\autotest-awayfromhome\server-game, never the Steam
# install) with BepInEx 5.4.2360 + Jotunn 2.30.0 + DvergrAllies from the PACKED zip (as shipped; read-only use of the DvergrAllies
# folder) + Newtonsoft + AwayFromHome (bin/) + the AFHJointTest driver, on a fresh world in the run folder. The driver stages the
# base, plays the tamer logging off, and watches the keeper (src/JointTest.cs has the checks). No client joins; Wonderland is not
# loaded (no routed RPC from a client happens in this test).
# The registry (HKCU\Software\IronGate) is exported before and put back after.
# Exit 0 PASS, 1 FAIL, 4 NOT ASSESSED, 2/3 could not run.
# -AfhDll (1.0.19): test another AwayFromHome build than bin/ (a baseline on a published DLL); its .pdb is copied when beside it.
# -Seed (2026-12-13): the world seed, PINNED by default to 'Lw0bL8sMiF' (the widest K5 margin of three 1.0.19 runs: 35 wood, 3 of 3
#   trees). Until 2026-12-13 every run made a random world, and a run whose outcome depends on an unlogged random world cannot fail
#   usefully. -Seed random makes a random world for hunting scene-dependent faults: the seed is still logged, and the driver's W0
#   row is NOT ASSESSED, so a random-world run is never a gate verdict.
param([string]$DaZip = "", [int]$Timeout = 1500, [string]$AfhDll = "", [string]$Seed = "Lw0bL8sMiF")
$ErrorActionPreference = 'Stop'
$Afh = (Resolve-Path "$PSScriptRoot\..\..").Path
$Root = (Resolve-Path "$Afh\..").Path
$LT = "$Root\libs-Tools"
$DA = "$Root\DvergrAllies"
if (-not $DaZip) { $DaZip = "$DA\HexiumDistrib\DvergrAllies-v1.1.0-alpha.1.zip" }
$Steam = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim dedicated server'
$Base = "$env:USERPROFILE\valheim-testbed\autotest-awayfromhome"
$Game = "$Base\server-game"
$PackZip = "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip"
$Pack = "$Base\pack\BepInExPack_Valheim"
$Baseline = [bool]$AfhDll
if (-not $AfhDll) { $AfhDll = "$Afh\bin\Release\net48\AwayFromHome.dll" }
$Drv = "$PSScriptRoot\bin\AFHJointTest.dll"
$Jotunn = "$DA\bin\Release\net48\Jotunn.dll"
$Newton = "$DA\bin\Release\net48\Newtonsoft.Json.dll"
$Out = "$Base\runs\" + (Get-Date -Format 'yyyyMMdd-HHmmss')

$need = @($DaZip, $AfhDll, $Drv, $Jotunn, $Newton, $PackZip, "$Steam\valheim_server.exe")
foreach ($f in $need) { if (-not (Test-Path $f)) { Write-Output "joint: missing $f"; exit 2 } }
$newer = @(Get-ChildItem $Afh -Filter *.cs -File | Where-Object { $_.LastWriteTime -gt (Get-Item $AfhDll).LastWriteTime })
if ($newer.Count -and -not $Baseline) { Write-Output "joint: $($newer[0].Name) is newer than $AfhDll - rebuild first"; exit 2 }
$newerD = @(Get-ChildItem "$PSScriptRoot\src" -Filter *.cs -File | Where-Object { $_.LastWriteTime -gt (Get-Item $Drv).LastWriteTime })
if ($newerD.Count) { Write-Output "joint: $($newerD[0].Name) is newer than $Drv - rebuild first"; exit 2 }
if (@(Get-Process valheim_server, valheim -ErrorAction SilentlyContinue).Count -gt 0) { Write-Output 'joint: a Valheim client or server is already running: not starting'; exit 3 }

New-Item -ItemType Directory -Force $Out, "$Out\saves", "$Out\pkg" | Out-Null
robocopy $Steam $Game /MIR /XD BepInEx /XF winhttp.dll doorstop_config.ini /R:2 /W:5 /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { Write-Output "joint: copying the server failed (robocopy $LASTEXITCODE)"; exit 2 }
if (-not (Test-Path $Pack)) { Expand-Archive $PackZip (Split-Path $Pack) -Force }
Copy-Item "$Pack\winhttp.dll", "$Pack\doorstop_config.ini" $Game -Force

$Prof = "$Out\profile"
foreach ($d in 'BepInEx\plugins\Wubarrk-DvergrAllies', 'BepInEx\plugins\ValheimModding-Jotunn', 'BepInEx\plugins\Wubarrk-AwayFromHome', 'BepInEx\plugins\AFHJointTest', 'BepInEx\patchers', 'BepInEx\config') { New-Item -ItemType Directory -Force "$Prof\$d" | Out-Null }
Copy-Item "$Pack\BepInEx\core" "$Prof\BepInEx\" -Recurse
Copy-Item "$Pack\BepInEx\config\BepInEx.cfg" "$Prof\BepInEx\config\"
Expand-Archive $DaZip "$Out\pkg" -Force
Copy-Item "$Out\pkg\plugins\*" "$Prof\BepInEx\plugins\Wubarrk-DvergrAllies\"
Copy-Item $Newton "$Prof\BepInEx\plugins\Wubarrk-DvergrAllies\"
Copy-Item $Jotunn "$Prof\BepInEx\plugins\ValheimModding-Jotunn\"
Copy-Item $AfhDll "$Prof\BepInEx\plugins\Wubarrk-AwayFromHome\AwayFromHome.dll"
$pdb = [IO.Path]::ChangeExtension($AfhDll, ".pdb"); if (Test-Path $pdb) { Copy-Item $pdb "$Prof\BepInEx\plugins\Wubarrk-AwayFromHome\AwayFromHome.pdb" }
Copy-Item $Drv "$Prof\BepInEx\plugins\AFHJointTest\"
# DvergrAllies' job log on (its 4 Dec advice): [Jobs] lines show swings, skips, pickups and deposits
[IO.File]::WriteAllText("$Prof\BepInEx\config\wubarrk.dvergrallies.cfg", "[5 - Debug]`r`n`r`nEnable Debug Logs = true`r`nDebug Jobs = true`r`n", (New-Object Text.UTF8Encoding($false)))
$hashes = Get-ChildItem "$Prof\BepInEx\plugins" -Recurse -Filter *.dll | ForEach-Object { "$((Get-FileHash $_.FullName).Hash.ToLower())  $($_.FullName.Substring($Prof.Length + 1))" }
$hashes | Set-Content "$Out\dll.sha256"
$manifest = Get-Content "$Out\pkg\manifest.json" -Raw | ConvertFrom-Json
"date $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss'); DvergrAllies package $($manifest.version_number) zip sha256 $((Get-FileHash $DaZip).Hash.ToLower())" | Tee-Object "$Out\run-info.txt"
$hashes | Tee-Object -Append "$Out\run-info.txt"

$RegKey = 'HKCU\Software\IronGate'
cmd /c "reg export `"$RegKey`" `"$Out\registry-before.reg`" /y >nul 2>&1"
$used = @(Get-NetUDPEndpoint -ErrorAction SilentlyContinue | ForEach-Object LocalPort)
$Port = @(2564, 2566, 2568, 2570) | Where-Object { $used -notcontains $_ -and $used -notcontains ($_ + 1) } | Select-Object -First 1
if (-not $Port) { Write-Output 'joint: ports 2564-2571 are all in use'; exit 3 }

$env:SteamAppId = '892970'
$env:AFHJT_OUT = $Out
$env:AFHJT_TIMEOUT = "$Timeout"
$env:AFHJT_SEED = $Seed
# a rig never returns while a game it started is alive (..\stop-game.ps1): start, wait and stop sit in one try/finally
. (Join-Path $PSScriptRoot '..\stop-game.ps1')
$p = $null; $leftAlive = -1; $finished = $false; $exitedEarly = $false
try {
$p = Start-Process -FilePath "$Game\valheim_server.exe" -WorkingDirectory $Game -PassThru -WindowStyle Hidden -ArgumentList @(
  '--doorstop-enabled', 'true', '--doorstop-target-assembly', "`"$Prof\BepInEx\core\BepInEx.Preloader.dll`"",
  '-nographics', '-batchmode', '-name', 'AFHJointTest', '-port', "$Port", '-world', 'AFHJoint', '-password', 'afhjoint1234',
  '-public', '0', '-savedir', "`"$Out\saves`"", '-logFile', "`"$Out\console.log`"")
Write-Output "joint: server pid $($p.Id), port $Port, world seed $Seed, waiting up to $($Timeout + 240) s for $Out\done.txt"
$t0 = Get-Date; $finished = $false
while (-not $p.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt ($Timeout + 240)) {
  Start-Sleep -Seconds 5
  if (Test-Path "$Out\done.txt") { $finished = $true; break }
}
$exitedEarly = $p.HasExited
}
finally { $leftAlive = Stop-RigGame $p $Game }
foreach ($v in 'SteamAppId', 'AFHJT_OUT', 'AFHJT_TIMEOUT', 'AFHJT_SEED') { Remove-Item "Env:\$v" -ErrorAction SilentlyContinue }
cmd /c "reg export `"$RegKey`" `"$Out\registry-after.reg`" /y >nul 2>&1"
$regDiff = @(Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-after.reg"))
if ($regDiff.Count -gt 0) { cmd /c "reg delete `"$RegKey`" /f >nul 2>&1"; cmd /c "reg import `"$Out\registry-before.reg`" >nul 2>&1" }
cmd /c "reg export `"$RegKey`" `"$Out\registry-restored.reg`" /y >nul 2>&1"
$regRestored = -not (Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-restored.reg"))

$log = "$Prof\BepInEx\LogOutput.log"
$L = if (Test-Path $log) { Get-Content $log -Encoding utf8 } else { @() }
Write-Output '==== driver log'
if (Test-Path "$Out\driver.log") { Get-Content "$Out\driver.log" -Encoding utf8 }
Write-Output '==== AwayFromHome leash / feeder lines'
$L | Where-Object { $_ -match 'walked back to the stone|put out one|watching \d+ animal|released \d+ animal|AwayFromHome v|DvergrAllies v' } | Select-Object -First 40
$jobs = @($L | Where-Object { $_ -match '\[Jobs\]' })
$jobs | Set-Content "$Out\jobs.log" -Encoding utf8
Write-Output "==== DvergrAllies [Jobs] lines: $($jobs.Count) (all in jobs.log); the first 40"
$jobs | Select-Object -First 40
$allErrs = @($L | Where-Object { $_ -match '\[(Error|Fatal)|Exception' })
$ours = @($allErrs | Where-Object { $_ -match 'AwayFromHome|DvergrAllies|Dvergr|\[Jobs\]|AFHJT' })
Write-Output "==== $($allErrs.Count) error / exception line(s), $($ours.Count) naming AwayFromHome / DvergrAllies / the driver"
$allErrs | Group-Object | ForEach-Object { "  $($_.Count)x $($_.Name)" } | Select-Object -First 25

$rows = if (Test-Path "$Out\results.tsv") { @(Get-Content "$Out\results.tsv" -Encoding utf8 | Select-Object -Skip 1) } else { @() }
$rows += ("{0}`trig`tregistry $RegKey exactly as before after the run`t{1}" -f $(if ($regRestored) { 'PASS' } else { 'FAIL' }), $(if ($regDiff.Count) { 'written by the run; put back' } else { 'untouched' }))
$rows += ("{0}`trig`t0 error / exception lines naming AwayFromHome, DvergrAllies or the driver`t{1} of {2} error lines" -f $(if ($ours.Count -eq 0) { 'PASS' } else { 'FAIL' }), $ours.Count, $allErrs.Count)
$rows += ("{0}`trig`tno Valheim process from this rig's own game folder is left running when the run ends`t{1} left" -f $(if ($leftAlive -eq 0) { 'PASS' } else { 'FAIL' }), $leftAlive)
[IO.File]::WriteAllLines("$Out\results-all.tsv", [string[]]$rows, (New-Object System.Text.UTF8Encoding($false)))   # no byte-order mark: with one, the first row never reads as a PASS line (design check)
$p_ = @($rows | Where-Object { $_ -match "^PASS`t" }).Count
$f_ = @($rows | Where-Object { $_ -match "^FAIL`t" }).Count
$n_ = @($rows | Where-Object { $_ -match "^NA`t" }).Count
Write-Output '==== results'
$rows | ForEach-Object { $_ -replace "`t", '  ' }
$why = ''
if (-not (Test-Path $log)) { $why = 'no BepInEx log: BepInEx never started' }
elseif (-not $finished) { $why = $(if ($exitedEarly) { 'the server exited before the driver finished' } else { "no done.txt within $($Timeout + 240) s" }) }
elseif ($n_ -gt 0) { $why = "$n_ check(s) not assessed" }
elseif ($p_ + $f_ -le 2) { $why = 'the driver reported no checks' }
$v = if ($f_ -gt 0) { 'FAIL' } elseif ($why) { 'NOT ASSESSED' } else { 'PASS' }
Write-Output "==== VERDICT: $v  ($p_ pass, $f_ fail, $n_ not assessed of $($rows.Count) checks)"
if ($why) { Write-Output "     not assessed because: $why" }
Write-Output "all output: $Out"
Add-Content "$Out\results-all.tsv" "VERDICT`t$v" -Encoding utf8
exit $(switch ($v) { 'PASS' { 0 } 'FAIL' { 1 } default { 4 } })
