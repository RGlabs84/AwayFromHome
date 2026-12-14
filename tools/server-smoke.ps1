# server-smoke.ps1 [-Wait SEC] : headless dedicated-server smoke for AwayFromHome on WINDOWS (9L checks included).
# Adapted from DvergrAllies' tools/server-smoke.ps1 (itself BlightedHeart's).
#
# ALWAYS through the machine's gate:
#   powershell -NoProfile -ExecutionPolicy Bypass -File $env:USERPROFILE\valheim-testbed\heavy.ps1 6G afh-server <this file>
#
# Boots a private copy of the dedicated server (%USERPROFILE%\valheim-testbed\autotest-awayfromhome\server-game) with BepInEx
# 5.4.2360 + AwayFromHome (bin/), a fresh world, waits for it, lets zones settle 30 s, and stops it (a hidden Windows server cannot
# be sent Ctrl+C: it is killed; the shutdown save is not checked).
# 9L: a Swedish translation override (one real key, one unknown) and a broken French file: the override must load, the broken
# file only warn. The registry (HKCU\Software\IronGate) is exported before and put back after.
# 1.0.19: the AFHStoreTest driver (tools\afh-storetest, build it first) rides along in mode "store": the store template, the
# StoreWidth/StoreHeight settings, grow-only width, StoredItemCount, the admin guard, reload-before-write and the serving mark.
# Its rows are merged into this smoke's checks; the server is stopped when the driver writes done.txt (or after -Wait).
# Exit 0 PASS, 1 FAIL, 4 NOT ASSESSED, 2/3 could not run.
param([int]$Wait = 900)   # 1.0.19: 900 s, room for the keeper-lap and design-claim checks (KeeperChecks.cs, about 4-6 min)
$ErrorActionPreference = 'Stop'
$Mod = (Resolve-Path "$PSScriptRoot\..").Path
$LT = (Resolve-Path "$Mod\..\libs-Tools").Path
$Steam = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim dedicated server'
$Base = "$env:USERPROFILE\valheim-testbed\autotest-awayfromhome"
$Game = "$Base\server-game"
$Pack = "$Base\pack\BepInExPack_Valheim"
$Dll = "$Mod\bin\Release\net48\AwayFromHome.dll"
$Drv = "$Mod\tools\afh-storetest\bin\AFHStoreTest.dll"
$Out = "$Base\server-" + (Get-Date -Format 'yyyyMMdd-HHmmss')
$Version = (Select-String "$Mod\Plugin.cs" -Pattern 'PluginVersion = "([^"]+)"').Matches[0].Groups[1].Value
# only the English dictionary's own lines ({ "afh_key", "text" }, one per line), not the reply-token list FromWire builds
$Tokens = ([regex]::Matches((Get-Content "$Mod\AFHLocalization.cs" -Raw -Encoding utf8), '(?m)^\s*\{\s*"afh_\w+",\s*"')).Count

foreach ($f in @($Dll, $Drv, "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip", "$Steam\valheim_server.exe")) { if (-not (Test-Path $f)) { Write-Output "smoke: missing $f"; exit 2 } }
# 1.0.19: HexiumDist (the store files), screenshots/shots.json and the review pages are not mod source (as run-autotest.ps1, 679d6ef).
$newer = @(Get-ChildItem $Mod -Include *.cs, *.json -Recurse -File | Where-Object { $_.FullName -notmatch '\\(bin|obj|tools|Unity|HexiumDist|screenshots|review-[^\\]*)\\' -and $_.LastWriteTime -gt (Get-Item $Dll).LastWriteTime })
if ($newer.Count) { Write-Output "smoke: $($newer[0].Name) is newer than the DLL - rebuild first"; exit 2 }
if ((Get-Item $Dll).LastWriteTime -gt (Get-Item $Drv).LastWriteTime -or @(Get-ChildItem "$Mod\tools\afh-storetest\src" -Filter *.cs | Where-Object { $_.LastWriteTime -gt (Get-Item $Drv).LastWriteTime }).Count) { Write-Output 'smoke: the AFHStoreTest driver is older than the mod or its source - rebuild the driver'; exit 2 }
if (@(Get-Process valheim_server -ErrorAction SilentlyContinue).Count -gt 0) { Write-Output 'smoke: a valheim_server is already running: not starting'; exit 3 }

New-Item -ItemType Directory -Force $Out, "$Out\saves" | Out-Null
robocopy $Steam $Game /MIR /XD BepInEx /XF winhttp.dll doorstop_config.ini /R:2 /W:5 /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { Write-Output "smoke: copying the server failed (robocopy $LASTEXITCODE)"; exit 2 }
if (-not (Test-Path $Pack)) { Expand-Archive "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip" (Split-Path $Pack) -Force }
Copy-Item "$Pack\winhttp.dll", "$Pack\doorstop_config.ini" $Game -Force

$Prof = "$Out\profile"
$tr = "$Prof\BepInEx\config\AwayFromHome\Translations"
foreach ($d in 'BepInEx\plugins\Wubarrk-AwayFromHome', 'BepInEx\plugins\AFHStoreTest', 'BepInEx\patchers', 'BepInEx\config') { New-Item -ItemType Directory -Force "$Prof\$d" | Out-Null }
New-Item -ItemType Directory -Force "$tr\Swedish", "$tr\French" | Out-Null
Copy-Item "$Pack\BepInEx\core" "$Prof\BepInEx\" -Recurse
Copy-Item "$Pack\BepInEx\config\BepInEx.cfg" "$Prof\BepInEx\config\"
Copy-Item $Dll, "$Mod\bin\Release\net48\AwayFromHome.pdb" "$Prof\BepInEx\plugins\Wubarrk-AwayFromHome\"
Copy-Item $Drv "$Prof\BepInEx\plugins\AFHStoreTest\"
$utf8 = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText("$tr\Swedish\test.json", "{ `"afh_stone_name`": `"Vaktsten`", `"afh_not_a_key`": `"x`" }`n", $utf8)
[IO.File]::WriteAllText("$tr\French\broken.json", "{ `"afh_stone_name`": `"oops", $utf8)

$RegKey = 'HKCU\Software\IronGate'
cmd /c "reg export `"$RegKey`" `"$Out\registry-before.reg`" /y >nul 2>&1"
$used = @(Get-NetUDPEndpoint -ErrorAction SilentlyContinue | ForEach-Object LocalPort)
$Port = @(2574, 2576, 2578, 2580) | Where-Object { $used -notcontains $_ -and $used -notcontains ($_ + 1) } | Select-Object -First 1
if (-not $Port) { Write-Output 'smoke: ports 2574-2581 are all in use'; exit 3 }
"date $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss'); AwayFromHome $Version sha256 $((Get-FileHash $Dll).Hash.ToLower()); driver sha256 $((Get-FileHash $Drv).Hash.ToLower()); port $Port" | Tee-Object "$Out\run-info.txt"

$env:SteamAppId = '892970'
$env:AFHST_OUT = "$Out\driver"
$env:AFHST_MODE = 'store'
$env:AFHST_TIMEOUT = "$Wait"
# a rig never returns while a game it started is alive (stop-game.ps1): start, wait and stop sit in one try/finally
. (Join-Path $PSScriptRoot 'stop-game.ps1')
$p = $null; $leftAlive = -1; $ready = $false; $exitedEarly = $false
try {
$p = Start-Process -FilePath "$Game\valheim_server.exe" -WorkingDirectory $Game -PassThru -WindowStyle Hidden -ArgumentList @(
  '--doorstop-enabled', 'true', '--doorstop-target-assembly', "`"$Prof\BepInEx\core\BepInEx.Preloader.dll`"",
  '-nographics', '-batchmode', '-name', 'AFHSmoke', '-port', "$Port", '-world', 'AFHDedi', '-password', 'afhsmoke1234',
  '-public', '0', '-savedir', "`"$Out\saves`"", '-logFile', "`"$Out\console.log`"")
Write-Output "smoke: server pid $($p.Id), port $Port, waiting up to ${Wait}s"
$ready = $false; $t0 = Get-Date
while (-not $p.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt $Wait) {
  Start-Sleep -Seconds 5
  if (Select-String -Path "$Out\console.log" -Pattern 'Game server connected|Done generating locations|Opened Steam server' -Quiet -ErrorAction SilentlyContinue) {
    $ready = $true; Write-Output "smoke: server up after ~$([int]((Get-Date) - $t0).TotalSeconds) s; waiting for the store driver (and at least 30 s of settling)"
    Start-Sleep -Seconds 30
    while (-not $p.HasExited -and -not (Test-Path "$Out\driver\done.txt") -and ((Get-Date) - $t0).TotalSeconds -lt ($Wait + 120)) { Start-Sleep -Seconds 5 }
    break
  }
}
$exitedEarly = $p.HasExited
}
finally { $leftAlive = Stop-RigGame $p $Game }
foreach ($v in 'SteamAppId', 'AFHST_OUT', 'AFHST_MODE', 'AFHST_TIMEOUT') { Remove-Item "Env:\$v" -ErrorAction SilentlyContinue }
cmd /c "reg export `"$RegKey`" `"$Out\registry-after.reg`" /y >nul 2>&1"
$regDiff = @(Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-after.reg") | ForEach-Object { $_.InputObject })
$regKeys = @($regDiff | Where-Object { $_ -match '^"' } | ForEach-Object { ($_ -split '=')[0].Trim('"') } | Sort-Object -Unique)
$regForeign = @($regKeys | Where-Object { $_ -notmatch '^(unity\.player_session|unity_connect\.)' })
if ($regDiff.Count -gt 0) { cmd /c "reg delete `"$RegKey`" /f >nul 2>&1"; cmd /c "reg import `"$Out\registry-before.reg`" >nul 2>&1" }
cmd /c "reg export `"$RegKey`" `"$Out\registry-restored.reg`" /y >nul 2>&1"
$regRestored = -not (Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-restored.reg"))

$log = "$Prof\BepInEx\LogOutput.log"
$L = if (Test-Path $log) { Get-Content $log -Encoding utf8 } else { @() }
Write-Output '==== AwayFromHome lines (BepInEx log)'
$L | Where-Object { $_ -match 'AwayFromHome' } | Select-Object -First 30
$allErrs = @($L | Where-Object { $_ -match '\[(Error|Fatal)|Exception|NullReference' })
$errs = @($allErrs | Where-Object { $_ -match 'AwayFromHome|AFHST' })
Write-Output "==== $($allErrs.Count) error / exception line(s), $($errs.Count) naming AwayFromHome"
$allErrs | Group-Object | ForEach-Object { "  $($_.Count)x $($_.Name)" } | Select-Object -First 30

$nMod = @($L | Where-Object { $_ -match "AwayFromHome v$([regex]::Escape($Version)) loaded successfully" }).Count
$patchFails = @($L | Where-Object { $_ -match 'AwayFromHome: failed to patch' }).Count
$patched = @($L | Where-Object { $_ -match 'AwayFromHome: patched \w+ successfully' }).Count
$locLine = @($L | Where-Object { $_ -match 'AwayFromHome: Localization: ' }) | Select-Object -First 1
$svOk = @($L | Where-Object { $_ -match 'translation override loaded: Swedish/test\.json' }).Count -eq 1
$unkOk = @($L | Where-Object { $_ -match 'Swedish.test\.json: 1 unknown key\(s\) ignored' -and $_ -match '\[Warning' }).Count -eq 1
$brokenWarn = @($L | Where-Object { $_ -match 'French/broken\.json skipped' -and $_ -match '\[Warning' }).Count -eq 1
$locOk = $locLine -match 'Localization: 11 languages' -and $locLine -match 'Swedish 1' -and $locLine -match "of $Tokens tokens"
$tmpl = Test-Path "$Prof\BepInEx\config\AwayFromHome\Translations\TEMPLATE-English.json"

$why = ''
if (-not (Test-Path $log)) { $why = 'no BepInEx log: BepInEx never started' }
elseif ($exitedEarly) { $why = 'the server exited by itself before it was stopped' }
elseif (-not $ready) { $why = "the world never came up within ${Wait}s" }
elseif ($nMod -eq 0) { $why = "no 'AwayFromHome v$Version loaded successfully' line" }
$checks = @(
  @("AwayFromHome $Version loaded on a dedicated server", ($nMod -eq 1)),
  @("every Harmony patch class applied ($patched patched, $patchFails failed)", ($patchFails -eq 0 -and $patched -ge 10)),
  @("9L: 11 languages (10 built in + the Swedish override) of $Tokens tokens: $locLine", [bool]$locOk),
  @('9L: Swedish override loaded', $svOk),
  @('9L: its unknown key ignored with a warning', $unkOk),
  @('9L: broken French file skipped with a warning', $brokenWarn),
  @('9L: TEMPLATE-English.json written beside the overrides', $tmpl),
  @("store driver finished ($(if (Test-Path "$Out\driver\done.txt") { (Get-Content "$Out\driver\done.txt" -Encoding utf8) -join '; ' } else { 'no done.txt' }))", (Test-Path "$Out\driver\done.txt")),
  @("0 error / exception lines naming AwayFromHome ($($errs.Count); $($allErrs.Count - $errs.Count) other)", ($errs.Count -eq 0)),
  @("registry $RegKey exactly as before ($(if ($regKeys.Count) { "the run wrote $($regKeys -join ', '); put back" } else { 'untouched' }))", $regRestored),
  @("no Valheim process from this rig's own game folder is left running when the run ends ($leftAlive left)", ($leftAlive -eq 0)),
  @("registry: no player setting written ($(if ($regForeign.Count) { $regForeign -join ', ' } else { 'only Unity session bookkeeping' }))", ($regForeign.Count -eq 0))
)
Write-Output '==== store driver (driver.log)'
if (Test-Path "$Out\driver\driver.log") { Get-Content "$Out\driver\driver.log" -Encoding utf8 }
$rows = if (Test-Path "$Out\driver\results.tsv") { @(Get-Content "$Out\driver\results.tsv" -Encoding utf8 | Select-Object -Skip 1) } else { @() }
$nf = 0; $nna = 0
foreach ($c in $checks) { if (-not $c[1]) { $nf++ }; Write-Output ("{0}  {1}" -f $(if ($c[1]) { 'PASS' } else { 'FAIL' }), $c[0]) }
foreach ($r in $rows) { $f = $r -split "`t"; if ($f[0] -eq 'FAIL') { $nf++ } elseif ($f[0] -ne 'PASS') { $nna++ }; Write-Output ("{0}  {1} {2} :: {3}" -f $(if ($f[0] -eq 'NA') { 'NOT ASSESSED' } else { $f[0] }), $f[1], $f[2], $f[3]) }
if (-not $why -and $nna -gt 0) { $why = "$nna store check(s) not assessed" }
if (-not $why -and $rows.Count -eq 0) { $why = 'the store driver reported no checks' }
$n = $checks.Count + $rows.Count
$v = if ($nf -gt 0) { 'FAIL' } elseif ($why) { 'NOT ASSESSED' } else { 'PASS' }
Write-Output "==== VERDICT: $v  ($nf failed, $nna not assessed of $n checks; ready=$ready)"
if ($why) { Write-Output "     not assessed because: $why" }
Write-Output '     note: the shutdown save is not checked on Windows (the hidden server is killed); no client joined (so a 1.0.18 client being refused is not shown here)'
Write-Output "all output: $Out"
exit $(switch ($v) { 'PASS' { 0 } 'FAIL' { 1 } default { 4 } })
