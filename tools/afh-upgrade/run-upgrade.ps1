# run-upgrade.ps1 [-Side both|server|client] [-OldZip PATH] [-NewZip PATH] : the upgrade case (2026-12-13, AwayFromHome 1.0.19).
#
# ALWAYS through the machine's gate (one heavy job; the client side opens a game window):
#   powershell -NoProfile -ExecutionPolicy Bypass -File $env:USERPROFILE\valheim-testbed\heavy.ps1 6G afh-upgrade <this file>
#
# WHY: BepInEx's plugin cache keys on a DLL's full path AND its write time. TypeLoader.FindPluginTypes reuses a cached entry when
# File.GetLastWriteTimeUtc(path).Ticks == the cached Timestamp (BepInEx.dll of BepInExPack_Valheim 5.4.2360, sha256 18caffd2...,
# ilspycmd BepInEx.Bootstrap.TypeLoader line 66; SaveAssemblyCache writes the ticks to BepInEx\cache\chainloader_typeloader.dat,
# lines 154-159; the Chainloader calls it with cache name "chainloader", Chainloader line 299). The same BepInEx.dll is the core of
# the pack on the client and on the dedicated server, so both sides behave the same. A fold that stamped every zip entry
# 1980-01-01 let an update extract its new DLL with the old one's write time: the new code then loaded under the old cached
# metadata (version, dependencies, process filters). Since 1.0.19 the fold stamps the build time (fold-package.py).
#
# WHAT IT DOES, per side, in fresh profiles under the run folder (never the Steam install, never a real profile):
#   upgrade: install the published 1.0.18 zip as a mod manager would (extract, copy the plugin files), start once, stop; put the new
#            zip's files over it, KEEP BepInEx\cache, start again: BepInEx must report AwayFromHome 1.0.19.
#   control: the same, but the new DLL is given the old DLL's write time (what the 1980 stamp did): BepInEx must report the stale
#            1.0.18 while the code says 1.0.19. This proves the case can fail; if it does not, the case shows nothing.
# Each start waits for "Chainloader startup complete" and AwayFromHome's own loaded line, then stops the game (stop-game.ps1).
# Exit 0 PASS, 1 FAIL, 4 NOT ASSESSED, 2/3 could not run.
param([ValidateSet('both', 'server', 'client')][string]$Side = 'both', [string]$OldZip = "", [string]$NewZip = "")
$ErrorActionPreference = 'Stop'
$Afh = (Resolve-Path "$PSScriptRoot\..\..").Path
$LT = (Resolve-Path "$Afh\..\libs-Tools").Path
. (Join-Path $PSScriptRoot '..\stop-game.ps1')
$Version = (Select-String "$Afh\Plugin.cs" -Pattern 'PluginVersion = "([^"]+)"').Matches[0].Groups[1].Value
if (-not $OldZip) { $OldZip = "$Afh\HexiumDist\AwayFromHome-v1.0.18.zip" }
if (-not $NewZip) { $NewZip = "$Afh\HexiumDist\AwayFromHome-v$Version.zip" }
$Base = "$env:USERPROFILE\valheim-testbed\autotest-awayfromhome"
$Games = @{ server = "$Base\server-game"; client = "$Base\client-game" }
$Exe = @{ server = 'valheim_server.exe'; client = 'valheim.exe' }
$PackZip = "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip"
$Pack = "$Base\pack\BepInExPack_Valheim"
$Out = "$Base\upgrade-runs\" + (Get-Date -Format 'yyyyMMdd-HHmmss')
$sides = if ($Side -eq 'both') { @('server', 'client') } else { @($Side) }

$need = @($OldZip, $NewZip, $PackZip) + @($sides | ForEach-Object { "$($Games[$_])\$($Exe[$_])"; "$($Games[$_])\winhttp.dll" })
foreach ($f in $need) { if (-not (Test-Path $f)) { Write-Output "upgrade: missing $f (the client and server rigs make the game copies)"; exit 2 } }
if (@(Get-Process valheim_server, valheim -ErrorAction SilentlyContinue).Count -gt 0) { Write-Output 'upgrade: a Valheim client or server is already running: not starting'; exit 3 }
if ($sides -contains 'client' -and -not (Get-Process steam -ErrorAction SilentlyContinue)) { Write-Output 'upgrade: REFUSING: Steam is not running (the client cannot start without it)'; exit 3 }
if (-not (Test-Path $Pack)) { Expand-Archive $PackZip (Split-Path $Pack) -Force }
New-Item -ItemType Directory -Force $Out | Out-Null
"results`tid`tcheck`tdetail" | Set-Content "$Out\results.tsv" -Encoding utf8
$script:rows = @()
function Row($ok, $id, $what, $detail) {
  $r = if ($null -eq $ok) { 'NA' } elseif ($ok) { 'PASS' } else { 'FAIL' }
  $line = "$r`t$id`t$what`t$detail"; $script:rows += $line; Add-Content "$Out\results.tsv" $line -Encoding utf8
  Write-Output ("{0}  {1}  {2}  {3}" -f $(if ($r -eq 'NA') { 'NOT ASSESSED' } else { $r }), $id, $what, $detail)
}
function Unzip-Plugins($zip, $dest) {
  $tmp = "$Out\unz-$([IO.Path]::GetFileNameWithoutExtension($zip))-$(Get-Random)"
  Expand-Archive $zip $tmp -Force                                  # keeps each entry's stamp as the file's write time, as mod managers do
  New-Item -ItemType Directory -Force $dest | Out-Null
  Copy-Item "$tmp\plugins\*" $dest -Force                           # CopyFile keeps the write time
  Remove-Item $tmp -Recurse -Force
}

# The game's registry settings are exported before and put back after; the client's real game data is hashed before and after.
$RegKey = 'HKCU\Software\IronGate'
cmd /c "reg export `"$RegKey`" `"$Out\registry-before.reg`" /y >nul 2>&1"; $hadReg = ($LASTEXITCODE -eq 0)
$RealData = @("$env:USERPROFILE\AppData\LocalLow\IronGate") + @(Get-ChildItem "C:\Program Files (x86)\Steam\userdata" -Directory -ErrorAction SilentlyContinue | ForEach-Object { "$($_.FullName)\892970" } | Where-Object { Test-Path $_ })
function Hash-Real { $r = foreach ($d in $RealData) { if (Test-Path $d) { Get-ChildItem $d -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object { "$((Get-FileHash $_.FullName -ErrorAction SilentlyContinue).Hash)  $($_.FullName)" } } }; @($r | Sort-Object) }
$realBefore = Hash-Real

# One start of one side on one profile: wait for the Chainloader and AFH's line, stop the game, keep the log. Returns what it saw.
function Start-Once($sd, $prof, $tag) {
  $game = $Games[$sd]; $log = "$prof\BepInEx\LogOutput.log"
  Remove-Item $log -ErrorAction SilentlyContinue
  $args_ = @('--doorstop-enabled', 'true', '--doorstop-target-assembly', "`"$prof\BepInEx\core\BepInEx.Preloader.dll`"")
  if ($sd -eq 'server') {
    $args_ += @('-nographics', '-batchmode', '-name', 'AFHUpgrade', '-port', '2574', '-world', 'AFHUpgrade', '-password', 'afhupgrade12',
                '-public', '0', '-savedir', "`"$prof\saves`"", '-logFile', "`"$Out\$tag-console.log`"")
  } else {
    $args_ += @('-screen-fullscreen', '0', '-screen-width', '1920', '-screen-height', '1080', '-logFile', "`"$Out\$tag-Player.log`"")
  }
  $env:SteamAppId = '892970'
  $p = $null; $left = -1; $chain = $false; $afh = $false
  try {
    $p = Start-Process -FilePath "$game\$($Exe[$sd])" -WorkingDirectory $game -PassThru -WindowStyle $(if ($sd -eq 'server') { 'Hidden' } else { 'Normal' }) -ArgumentList $args_
    $t0 = Get-Date
    while (-not $p.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt 300) {
      Start-Sleep -Seconds 2
      $L = if (Test-Path $log) { Get-Content $log -Encoding utf8 -ErrorAction SilentlyContinue } else { @() }
      if (-not $chain -and ($L -match 'Chainloader startup complete')) { $chain = $true; $tc = Get-Date }
      if ($L -match 'AwayFromHome v\S+ loaded successfully') { $afh = $true }
      if ($chain -and ($afh -or ((Get-Date) - $tc).TotalSeconds -gt 20)) { break }
    }
  }
  finally {
    $left = Stop-RigGame $p $game                                    # a rig never returns while a game it started is alive
    Remove-Item Env:\SteamAppId -ErrorAction SilentlyContinue
  }
  Copy-Item $log "$Out\$tag-LogOutput.log" -ErrorAction SilentlyContinue
  $L = if (Test-Path "$Out\$tag-LogOutput.log") { Get-Content "$Out\$tag-LogOutput.log" -Encoding utf8 } else { @() }
  $bep = ($L | Where-Object { $_ -match 'Loading \[AwayFromHome (\S+)\]' } | Select-Object -First 1)
  $bepV = if ($bep -match 'Loading \[AwayFromHome (\S+)\]') { $Matches[1] } else { '' }
  $codeL = ($L | Where-Object { $_ -match 'AwayFromHome v(\S+) loaded successfully' } | Select-Object -First 1)
  $codeV = if ($codeL -match 'AwayFromHome v(\S+) loaded successfully') { $Matches[1] } else { '' }
  Write-Output "upgrade: $tag BepInEx says '$bepV', the code says '$codeV', chainloader $chain, $left left"
  return [pscustomobject]@{ Chain = $chain; Bep = $bepV; Code = $codeV; Left = $left }
}

$totalLeft = 0
foreach ($sd in $sides) {
  $P = $sd.Substring(0, 1).ToUpper()
  foreach ($case in 'upgrade', 'control') {
    $prof = "$Out\$sd-$case"
    foreach ($d in 'BepInEx\plugins', 'BepInEx\patchers', 'BepInEx\config', 'saves') { New-Item -ItemType Directory -Force "$prof\$d" | Out-Null }
    Copy-Item "$Pack\BepInEx\core" "$prof\BepInEx\" -Recurse
    Copy-Item "$Pack\BepInEx\config\BepInEx.cfg" "$prof\BepInEx\config\"
    $plug = "$prof\BepInEx\plugins\Wubarrk-AwayFromHome"
    Unzip-Plugins $OldZip $plug
    $oldTime = (Get-Item "$plug\AwayFromHome.dll").LastWriteTimeUtc
    $first = @(Start-Once $sd $prof "$sd-$case-1")[-1]
    $cache = "$prof\BepInEx\cache\chainloader_typeloader.dat"
    $cacheKept = Test-Path $cache
    Unzip-Plugins $NewZip $plug                                     # BepInEx\cache is left exactly as the first start wrote it
    if ($case -eq 'control') { (Get-Item "$plug\AwayFromHome.dll").LastWriteTimeUtc = $oldTime }
    $newTime = (Get-Item "$plug\AwayFromHome.dll").LastWriteTimeUtc
    $second = @(Start-Once $sd $prof "$sd-$case-2")[-1]
    $totalLeft += [math]::Max(0, $first.Left) + [math]::Max(0, $second.Left)
    if ($first.Left -lt 0 -or $second.Left -lt 0) { $totalLeft += 1 }
    if ($case -eq 'upgrade') {
      Row ($first.Chain -and $first.Bep -eq '1.0.18') "${P}1" "$sd, first start: BepInEx loads the published AwayFromHome 1.0.18" "BepInEx '$($first.Bep)', code '$($first.Code)', DLL write time $($oldTime.ToString('u'))"
      Row $cacheKept "${P}2" "$sd, the first start wrote BepInEx\cache\chainloader_typeloader.dat, kept for the second start" "$(if ($cacheKept) { (Get-Item $cache).Length.ToString() + ' bytes' } else { 'no cache file' })"
      Row ($newTime -ne $oldTime) "${P}3" "$sd, the new zip's DLL lands with its own build-time stamp, not the old DLL's write time" "old $($oldTime.ToString('u')), new $($newTime.ToString('u'))"
      Row ($second.Chain -and $second.Bep -eq $Version) "${P}4" "$sd, second start over the kept cache: BepInEx reports AwayFromHome $Version" "BepInEx '$($second.Bep)'"
      Row ($second.Code -eq $Version) "${P}5" "$sd, second start: the mod's own line says v$Version loaded" "code '$($second.Code)'"
    } else {
      Row ($second.Chain -and $second.Bep -eq '1.0.18' -and $second.Code -eq $Version) "${P}6" "$sd, control: with the old write time the kept cache wins and BepInEx reports the stale 1.0.18 while the code is $Version (the case can fail)" "BepInEx '$($second.Bep)', code '$($second.Code)'"
    }
  }
}

if ($hadReg) {
  cmd /c "reg export `"$RegKey`" `"$Out\registry-after.reg`" /y >nul 2>&1"
  $changed = [bool](Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-after.reg" -ErrorAction SilentlyContinue))
  if ($changed) { cmd /c "reg delete `"$RegKey`" /f >nul 2>&1"; cmd /c "reg import `"$Out\registry-before.reg`" >nul 2>&1" }
  cmd /c "reg export `"$RegKey`" `"$Out\registry-restored.reg`" /y >nul 2>&1"
  Row (-not (Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-restored.reg"))) 'rig' "registry $RegKey exactly as before after the run" $(if ($changed) { 'written by the run; put back' } else { 'untouched' })
}
$realDiff = @(Compare-Object $realBefore (Hash-Real))
Row ($realDiff.Count -eq 0) 'rig' "the real game data ($($realBefore.Count) file(s) under AppData\LocalLow\IronGate and Steam Cloud's 892970) is byte-identical before and after" "$($realDiff.Count) difference(s)"
Row ($totalLeft -eq 0) 'rig' "no Valheim process from this rig's own game folder is left running when the run ends" "$totalLeft left"

$p_ = @($script:rows | Where-Object { $_ -match "^PASS`t" }).Count
$f_ = @($script:rows | Where-Object { $_ -match "^FAIL`t" }).Count
$n_ = @($script:rows | Where-Object { $_ -match "^NA`t" }).Count
$v = if ($f_ -gt 0) { 'FAIL' } elseif ($n_ -gt 0) { 'NOT ASSESSED' } else { 'PASS' }
"old zip $OldZip sha256 $((Get-FileHash $OldZip).Hash.ToLower())`r`nnew zip $NewZip sha256 $((Get-FileHash $NewZip).Hash.ToLower())`r`nsides $($sides -join ', ')" | Set-Content "$Out\run-info.txt" -Encoding utf8
Get-Content "$Out\run-info.txt"
Write-Output "==== VERDICT: $v  ($p_ pass, $f_ fail, $n_ not assessed of $($script:rows.Count) checks)"
Write-Output "all output: $Out"
Add-Content "$Out\results.tsv" "VERDICT`t$v" -Encoding utf8
exit $(switch ($v) { 'PASS' { 0 } 'FAIL' { 1 } default { 4 } })
