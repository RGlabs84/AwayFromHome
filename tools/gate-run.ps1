# gate-run.ps1 [-WonderlandDll PATH] [-WithScreen] [-Fold] [-Dry] : Away From Home's test chain, in the order of Order of Ops v1
# (libs-Tools\ORDER-OF-OPS-v1.md). New in 1.0.19 (until then AFH had no chain script: a gap under hard rule 1). Copied from
# Fatty's tools\fatty-autotest\gate-run.ps1 (its Step function, its hash line and its NOT ASSESSED bookkeeping).
#
# ONE GATE JOB PER STEP: the chain is started plainly, each step is its own heavy.ps1 call with its own cap, the chain stops at the
# first step that does not pass, and the verdict is the worst step: FAIL over NOT ASSESSED over PASS. A step the chain did not
# run is NOT ASSESSED, by name, never a pass.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\gate-run.ps1 -WonderlandDll <Wonderland 1.13.1 dll>   steps 1 to 7
#   ... -WithScreen    adds step 8, the client autotest (takes the screen: only on the owner's go)
#   ... -Fold          adds step 12 (fold the zip, then the zip's DLL must be the staged one)
#   ... -Dry           prints the plan and runs nothing
#
# Steps:
#   1 build, Release, warnings as errors (4G)          2 reference check, client then server (4G each)
#   3 offline: the translation checker, the store checks (tools\afh-offline) (4G each)
#   4 stage the DLL and PDB (a copy, hashes compared)   5 build the drivers: store, DvergrAllies joint, client (4G each)
#   6 server smoke with the store driver (6G)
#   7 joint tests (6G each): DvergrAllies 1.1.0 (tools\afh-jointtest), Wonderland (tools\afh-storetest\run-wonderland-joint.ps1;
#     NOT ASSESSED without -WonderlandDll)
#   8 client autotest + README shots (6G, screen)   9 two-player test, tools\afh-autotest\run-mp.ps1 (12G, screen; new in 1.0.19)
#   10 pictures on a review page (a person)
#   11 design check (DESIGN.md + DESIGN-CHECK.tsv, new in 1.0.19; run by hand after the screen steps)   12 fold + the zip's DLL hash check (4G)
# After step 4 any rebuild starts the chain again from step 1.
#
# A retest turn (1.0.19, the owner's rule "only what the fix touches", 2026-12-13):
#   -WaitEnd 're1','re2'  before any step, wait until heavy.log has an END line for a label matching each regex, written after the chain
#                         started (another mod's turn in the lane; or a job of ours already queued)
#   -PhaseU <label>       step 8 is that already queued gate job's exit code (run-autotest.ps1 -Only U), read from its END line
#   -CarryClient "<why>"  with -WithScreen: step 8's other phases are CARRIED (named, with the run and DLL), not run again
#   -ExpectDll <sha256>   step 4 FAILS unless the rebuilt DLL is that build (the shots and the carried runs are pinned to it)
#   -NaContinues          a step's NOT ASSESSED is recorded and the chain goes on; only a FAIL stops it
#   -Upgrade              with -Fold: step 13, the server-side upgrade case on the folded zip (tools\afh-upgrade\run-upgrade.ps1)
param([string]$WonderlandDll = "", [switch]$WithScreen, [switch]$Fold, [switch]$Dry,
      [string[]]$WaitEnd = @(), [string]$PhaseU = "", [string]$CarryClient = "", [string]$ExpectDll = "", [switch]$NaContinues, [switch]$Upgrade)
$ErrorActionPreference = "Stop"
$Mod = (Resolve-Path "$PSScriptRoot\..").Path
$LT = (Resolve-Path "$Mod\..\libs-Tools").Path
$Gate = "$env:USERPROFILE\valheim-testbed\heavy.ps1"
$Dll = "$Mod\bin\Release\net48\AwayFromHome.dll"
$Pdb = "$Mod\bin\Release\net48\AwayFromHome.pdb"
$Staged = "$Mod\HexiumDist\plugins\AwayFromHome.dll"
$DaZip = "$Mod\..\DvergrAllies\HexiumDistrib\DvergrAllies-v1.1.0.zip"
$Version = (Select-String "$Mod\Plugin.cs" -Pattern 'PluginVersion = "([^"]+)"').Matches[0].Groups[1].Value
$Ev = "$env:USERPROFILE\valheim-testbed\autotest-awayfromhome\chains\chain-" + (Get-Date -Format yyyyMMdd-HHmmss)
$SteamCl = "C:\Program Files (x86)\Steam\steamapps\common\Valheim\valheim_Data\Managed"
$SteamSv = "C:\Program Files (x86)\Steam\steamapps\common\Valheim dedicated server\valheim_server_Data\Managed"
$PS = "powershell"; $PSArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File")

$script:ran = @(); $script:worst = "PASS"; $script:notRun = @()
function Rank($v) { switch ($v) { "FAIL" { 3 } "NOT ASSESSED" { 2 } default { 1 } } }
function Note($n, $what, $verdict, $detail) {
    $script:ran += "step $n $what : $verdict $detail"
    Write-Output ("[chain] step {0,-2} {1,-46} {2}  {3}" -f $n, $what, $verdict, $detail)
    if ((Rank $verdict) -gt (Rank $script:worst)) { $script:worst = $verdict }
}
function Finish($why) {
    if ($script:worst -eq "PASS" -and $script:notRun.Count -gt 0) { $script:worst = "NOT ASSESSED" }
    $sha = if (Test-Path $Staged) { (Get-FileHash $Staged).Hash.ToLower() } else { "none staged" }
    $line = "==== CHAIN: $($script:worst) at $why ($($script:ran.Count) step result(s) reported; $($script:notRun.Count) NOT ASSESSED: $($script:notRun -join '; ')); staged DLL sha256 $sha"
    Write-Output $line
    New-Item -ItemType Directory -Force $Ev | Out-Null
    [IO.File]::WriteAllText("$Ev\chain.txt", (($script:ran + $line) -join "`n") + "`n", (New-Object System.Text.UTF8Encoding($false)))
    Write-Output "evidence: $Ev\chain.txt"
    exit $(switch ($script:worst) { "PASS" { 0 } "FAIL" { 1 } default { 4 } })
}
# One step through the memory gate. $ok = the exit codes that are a PASS; 4 (the rigs' NOT ASSESSED) stops the chain too.
function Step($n, $what, $cap, $label, [string[]]$cmd, [int[]]$ok = @(0)) {
    if ($Dry) { Write-Output "[plan] step $n $what : heavy.ps1 $cap $label $($cmd -join ' ')"; return }
    # Native tools write notes to stderr (the README forge does); under ErrorActionPreference Stop, Windows PowerShell 5.1 turns such a
    # line into a terminating error through 2>&1 and kills the chain - and, through the gate's job object, the step with it. Found by W4
    # in ALICE's chain (2026-12-13); the same fix: Continue around the native call, restored after; the exit code still decides.
    $eap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    $out = & $PS @PSArgs $Gate $cap $label @cmd 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ -notmatch 'heavy\.ps1: waiting' }
    $code = $LASTEXITCODE
    $ErrorActionPreference = $eap
    New-Item -ItemType Directory -Force $Ev | Out-Null
    $out | ForEach-Object { "$_" } | Add-Content "$Ev\step-$n-$label.log" -Encoding utf8
    $tail = ($out | Where-Object { "$_" -match 'VERDICT|failed of|Error\(s\)|Warning\(s\)|OK|MISSING' } | Select-Object -Last 2 | ForEach-Object { "$_".Trim() }) -join " | "
    if (-not $tail) { $tail = ($out | Select-Object -Last 2 | ForEach-Object { "$_".Trim() }) -join " | " }
    $verdict = if ($ok -contains $code) { "PASS" } elseif ($code -eq 4) { "NOT ASSESSED" } else { "FAIL" }
    Note $n $what $verdict "(exit $code) $tail"
    if ($verdict -eq "FAIL" -or ($verdict -eq "NOT ASSESSED" -and -not $NaContinues)) { Finish "step $n $what" }
}
# The END line of a gate job, written after $since: @(exit code, the line), or $null while it has not ended.
function EndOf($re, $since) {
    $hit = Get-Content "$env:USERPROFILE\valheim-testbed\heavy.log" | Where-Object { $_ -match "^(\S+ \S+) END   \[($re)\] exit (-?\d+)" -and [datetime]$Matches[1] -ge $since } | Select-Object -Last 1
    if (-not $hit) { return $null }
    [void]($hit -match "exit (-?\d+)"); return @([int]$Matches[1], $hit)
}

Set-Location $Mod
$started = (Get-Date).AddSeconds(-1)
$WaitEnd = @($WaitEnd | ForEach-Object { "$_" -split ',' } | Where-Object { $_ })   # -File passes 'a','b' as one string "a,b"
foreach ($re in $WaitEnd) {
    if ($Dry) { Write-Output "[plan] wait for heavy.log: END [$re]"; continue }
    Write-Output "[chain] waiting for heavy.log: END [$re] after $($started.ToString('HH:mm:ss'))"
    while (-not (EndOf $re $started)) { Start-Sleep -Seconds 20 }
    Write-Output "[chain] $((EndOf $re $started)[1])"
}
# Phase U first, as the coordinator ordered the turn: the queued job's verdict decides before any step of ours runs.
if ($PhaseU -and -not $Dry) {
    $e = EndOf $PhaseU ([datetime]::MinValue)
    $v = if (-not $e) { "NOT ASSESSED" } elseif ($e[0] -eq 0) { "PASS" } elseif ($e[0] -eq 4) { "NOT ASSESSED" } else { "FAIL" }
    Note 8 "client phase U alone (run-autotest -Only U)" $v $(if ($e) { $e[1].Trim() } else { "[$PhaseU] has no END line in heavy.log" })
    if ($v -eq "FAIL" -or ($v -eq "NOT ASSESSED" -and -not $NaContinues)) { Finish "step 8 phase U" }
} elseif ($PhaseU) { Write-Output "[plan] step 8 phase U: the exit code of the queued gate job [$PhaseU]" }
Write-Output "[chain] AwayFromHome $($Version): Wonderland $(if ($WonderlandDll) { $WonderlandDll } else { 'not given' }), screen $(if ($WithScreen) { 'ON' } else { 'off' }), fold $(if ($Fold) { 'ON' } else { 'off' }); evidence $Ev"

# Step 1a (1.0.19, as VikingOS 62ca71ed and ALICE dac49a4): no tracked text file may be LF or mixed on disk. With .gitattributes
# "* text=auto eol=crlf" every checkout writes CRLF, and the DLL's PDB id hashes the sources as they are on disk, so a file a script
# rewrote with LF builds a DLL no clean checkout gives (libs-Tools HEXIUM-AND-THUNDERSTORE-PUBLISHING-FACTS.md).
# A file whose .gitattributes says eol=lf (*.sh, the store files in HexiumDist) must read w/lf instead.
# (Read from ls-files' own attr column: piping paths from PowerShell into git check-attr --stdin matched nothing.)
$eolBad = @(git ls-files --eol | ForEach-Object { $f = ($_ -split "\s+", 4); $path = ($_ -split "\t", 2)[1]; $attr = ($_ -split "\t", 2)[0]
    if ($f[0] -ne "i/-text") { if ($attr -match 'eol=lf') { if ($f[1] -ne "w/lf") { "$path ($($f[1]), wants w/lf)" } } elseif ($f[1] -in @("w/lf", "w/mixed")) { "$path ($($f[1]))" } } })
if ($Dry) { Write-Output "[plan] step 1a line endings: $($eolBad.Count) tracked text file(s) LF or mixed on disk now" }
else {
    Note "1a" "line endings: no tracked text file LF or mixed" $(if ($eolBad.Count -eq 0) { "PASS" } else { "FAIL" }) "$((git ls-files).Count) tracked files; $($eolBad.Count) wrong$(if ($eolBad.Count) { ': ' + (($eolBad | Select-Object -First 8) -join '; ') })"
    if ($eolBad.Count) { Finish "step 1a line endings" }
}
Step 1 "build, Release" "4G" "afh-build" @("dotnet", "build", "AwayFromHome.csproj", "-c", "Release", "-nologo", "-v", "q", "-warnaserror")
Step 2 "reference check, client" "4G" "afh-refcheck" @("dotnet", "run", "--project", "$LT\refcheck", "-c", "Release", "--", $Dll, "--refs", $SteamCl, "--refs", $LT)
Step 2 "reference check, dedicated server" "4G" "afh-refcheck" @("dotnet", "run", "--project", "$LT\refcheck", "-c", "Release", "--", $Dll, "--refs", $SteamSv, "--refs", $LT)
Step 3 "offline: the translation checker" "4G" "afh-translations" @("python", "-I", "tools\check_translations.py")
Step 3 "offline: the store checks (afh-offline)" "4G" "afh-offline" @("dotnet", "run", "--project", "tools\afh-offline\AFHOffline.csproj", "-c", "Release")

if ($Dry) { Write-Output "[plan] step 4 stage the DLL and PDB into HexiumDist\plugins and compare hashes (no gate job: a copy)" }
else {
    New-Item -ItemType Directory -Force "$Mod\HexiumDist\plugins" | Out-Null
    Copy-Item $Dll, $Pdb "$Mod\HexiumDist\plugins\" -Force
    $a = (Get-FileHash $Dll).Hash; $b = (Get-FileHash $Staged).Hash
    $c = (Get-FileHash "$Mod\tools\afh-offline\bin\AwayFromHome.dll").Hash
    $pin = (-not $ExpectDll) -or ($a -eq $ExpectDll.ToUpper())
    Note 4 "stage the DLL and PDB" $(if ($a -eq $b -and $a -eq $c -and $pin) { "PASS" } else { "FAIL" }) "DLL sha256 $($a.ToLower()) (staged $($b.Substring(0,12).ToLower()), offline checks ran on $($c.Substring(0,12).ToLower())$(if ($ExpectDll) { ", pinned to $($ExpectDll.Substring(0,12).ToLower()): $(if ($pin) { 'the same build' } else { 'NOT the pinned build' })" }))"
    if ($a -ne $b -or $a -ne $c -or -not $pin) { Finish "step 4 stage" }
}

Step 5 "build the store driver" "4G" "afhst-build" @("dotnet", "build", "tools\afh-storetest\AFHStoreTest.csproj", "-c", "Release", "-nologo", "-v", "q")
Step 5 "build the DvergrAllies joint driver" "4G" "afhjt-build" @("dotnet", "build", "tools\afh-jointtest\AFHJointTest.csproj", "-c", "Release", "-nologo", "-v", "q")
Step 5 "build the client driver" "4G" "afhat-build" @("dotnet", "build", "tools\afh-autotest\AFHAutoTest.csproj", "-c", "Release", "-nologo", "-v", "q")
Step 6 "server smoke + store driver" "6G" "afh-server" (@($PS) + $PSArgs + @("tools\server-smoke.ps1"))
if ($WonderlandDll) { Step 7 "joint test: Wonderland" "6G" "afh-wl-joint" (@($PS) + $PSArgs + @("tools\afh-storetest\run-wonderland-joint.ps1", "-WonderlandDll", $WonderlandDll)) }
else { $script:notRun += "step 7 joint test with Wonderland (needs -WonderlandDll: the Wonderland 1.13.1 build)" }
Step 7 "joint test: DvergrAllies 1.1.0" "6G" "afh-joint" (@($PS) + $PSArgs + @("tools\afh-jointtest\run-joint.ps1", "-DaZip", $DaZip))

if ($WithScreen) {
    if ($CarryClient) { Note 8 "client autotest, the other phases" "CARRIED" $CarryClient }
    else { Step 8 "client autotest + README shots (takes the screen)" "6G" "afh-client" (@($PS) + $PSArgs + @("tools\afh-autotest\run-autotest.ps1")) }
    Step 9 "two-player test (takes the screen)" "12G" "afh-mp" (@($PS) + $PSArgs + @("tools\afh-autotest\run-mp.ps1"))
} else {
    $script:notRun += "step 8 client autotest and README shots (needs -WithScreen and the owner's go)"
    $script:notRun += "step 9 two-player test (needs -WithScreen and the owner's go)"
}
$script:notRun += "step 10 pictures approved on a review page (a person)"
$script:notRun += "step 11 design check (DESIGN-CHECK.tsv against the screen steps' results: run after them)"

if ($Fold) {
    Step 12 "fold: README, CHANGELOG, zip" "4G" "afh-fold" @("python", "-X", "utf8", "fold-package.py")
    if (-not $Dry) {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = "$Mod\HexiumDist\AwayFromHome-v$Version.zip"
        $z = [IO.Compression.ZipFile]::OpenRead($zip); $s = $z.GetEntry("plugins/AwayFromHome.dll").Open(); $ms = New-Object IO.MemoryStream; $s.CopyTo($ms); $s.Dispose(); $z.Dispose()
        $zh = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($ms.ToArray())).Replace("-", "")
        $same = $zh -eq (Get-FileHash $Staged).Hash
        Note 12 "the zip's DLL is the staged and tested DLL" $(if ($same) { "PASS" } else { "FAIL" }) "zip $($zh.Substring(0,12).ToLower()), staged $((Get-FileHash $Staged).Hash.Substring(0,12).ToLower())"
        if (-not $same) { Finish "step 12 hash check" }
    }
    if ($Upgrade) { Step 13 "upgrade case, server side, on the folded zip" "6G" "afh-upgrade" (@($PS) + $PSArgs + @("tools\afh-upgrade\run-upgrade.ps1", "-Side", "server", "-NewZip", "$Mod\HexiumDist\AwayFromHome-v$Version.zip")) }
} else { $script:notRun += "step 12 fold and the hash check (needs -Fold)" }

if ($Dry) { exit 0 }
Finish "the end"
