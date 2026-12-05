param(
    [Parameter(Mandatory)][string]$SourceSave,
    [Parameter(Mandatory)][string]$GameDir,
    [string]$ClientGameDir
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot
$run = Join-Path $project ('.work/run-' + [guid]::NewGuid().ToString('N'))
$hostGame = (Resolve-Path -LiteralPath $GameDir).Path
$source = (Resolve-Path -LiteralPath $SourceSave).Path
function RequireFile($path) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing $path" }
}
RequireFile (Join-Path $source 'Game.json')
RequireFile "$hostGame/Mods/S1BlockadeOverride.dll"
RequireFile "$hostGame/Mods/S1BlockadeOverride.Probe.dll"
if ($ClientGameDir) {
    $peerGame = (Resolve-Path -LiteralPath $ClientGameDir).Path
    RequireFile "$peerGame/Mods/S1BlockadeOverride.Probe.dll"
    if (Test-Path -LiteralPath "$peerGame/Mods/S1BlockadeOverride.dll") {
        throw 'The client test requires a separate installation with just the QA probe.'
    }
}
New-Item -ItemType Directory -Path $run | Out-Null
function Copy-World($name) {
    $world = Join-Path $run $name
    Copy-Item -LiteralPath $source -Destination $world -Recurse
    New-Item -Path "$world.disposable" -ItemType File | Out-Null
    return $world
}
function Start-Game($game, $world, $name, $mode) {
    # Multiple Direct3D game processes can crash in UnityPlayer.dll during teardown.
    # The host renders normally. Peers still run the native scene, physics and networking.
    $graphics = if ($game -eq $hostGame) { '-force-d3d11' } else { '-nographics' }
    $arguments = '-batchmode {3} --melonloader.hideconsole "--blockade-qa={0}" -logFile "{1}" {2}' -f $world,"$run/$name-unity.log",$mode,$graphics
    Start-Process -FilePath "$game/Schedule I.exe" -WorkingDirectory $game -ArgumentList $arguments -WindowStyle Hidden -PassThru
}
function Check-Result($process, $game, $name) {
    if (!$process.WaitForExit(300000)) { throw "$name did not finish before its timeout." }
    $log = "$run/$name-melon.log"
    Copy-Item -LiteralPath "$game/MelonLoader/Latest.log" -Destination $log
    $checks = Select-String -LiteralPath $log -Pattern '\[Blockade_QA\].*(PASS |FAIL |QA FINISHED)'
    $checks.Line | Out-Host
    if ($process.ExitCode -ne 0 -or !($checks.Line -match 'QA FINISHED 0 failure\(s\)')) {
        throw "$name failed (process exit $($process.ExitCode)). See $log"
    }
}
function Wait-Marker($process, $name) {
    $deadline = [datetime]::UtcNow.AddMinutes(3)
    while (!(Test-Path -LiteralPath "$run/net-$name")) {
        if ($process.HasExited -or [datetime]::UtcNow -gt $deadline) { throw "Missing network marker $name." }
        Start-Sleep -Milliseconds 300
    }
}
$world = Copy-World 'singleplayer'
Check-Result (Start-Game $hostGame $world 'host' '') $hostGame 'host'
Check-Result (Start-Game $hostGame $world 'reload' '--blockade-reload') $hostGame 'reload'
if ($ClientGameDir) {
    $world = Copy-World 'multiplayer'
    $server = Start-Game $hostGame $world 'network-host' '--blockade-role=host'
    Wait-Marker $server 'host'
    Check-Result (Start-Game $peerGame $world 'client' '--blockade-role=client') $peerGame 'client'
    Check-Result (Start-Game $peerGame $world 'late' '--blockade-role=late') $peerGame 'late'
    Check-Result $server $hostGame 'network-host'
}
"Logs and disposable save copies: $run"
