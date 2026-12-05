param(
    [string]$GameDir = 'D:\SteamLibrary\steamapps\common\Schedule I',
    [switch]$Test,
    [switch]$GameProbe,
    [switch]$Install,
    [switch]$Package
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dotnet = (Get-Command dotnet).Source
$dotnetRoot = Split-Path $dotnet
$sdk = (& $dotnet --version).Trim()
$compiler = Join-Path $dotnetRoot "sdk/$sdk/Roslyn/bincore/csc.dll"
$runtime = Get-ChildItem "$dotnetRoot/shared/Microsoft.NETCore.App/6.*" -Directory |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (!$runtime) { throw 'Install the .NET 6 x64 runtime used by MelonLoader.' }
$ml = Join-Path $GameDir 'MelonLoader/net6'
$interop = Join-Path $GameDir 'MelonLoader/Il2CppAssemblies'
$out = Join-Path $root 'bin'
New-Item -Type Directory -Force $out | Out-Null
# Compile offline against the same .NET 6 implementation assemblies MelonLoader executes.
$bcl = Get-ChildItem $runtime.FullName -Filter '*.dll' | Where-Object {
    $_.Name -match '^(System\.|Microsoft\.CSharp|netstandard|mscorlib)' -and $_.Name -notmatch 'Native'
}
function Compile($name, $target, $sources, $references) {
    $arguments = @('/nologo', '/nostdlib+', '/langversion:10', '/optimize+', '/deterministic+',
        "/target:$target", "/out:$out/$name.dll", "/pathmap:$root=/_/KKChat")
    $arguments += @($bcl | ForEach-Object { '/r:' + $_.FullName })
    $arguments += @($references | ForEach-Object { '/r:' + $_ })
    & $dotnet $compiler @arguments @sources
    if ($LASTEXITCODE -ne 0) { throw "$name compilation failed." }
}
$refs = @('MelonLoader','0Harmony','Il2CppInterop.Runtime') | ForEach-Object { "$ml/$_.dll" }
$refs += @('Assembly-CSharp','Il2CppScheduleOne.Core','Il2Cppmscorlib','Il2CppSystem','Il2CppFishNet.Runtime',
    'Il2Cppcom.rlabrecque.steamworks.net','Unity.TextMeshPro','Unity.InputSystem',
    'UnityEngine.CoreModule','UnityEngine.UI','UnityEngine.UIModule','UnityEngine.TextRenderingModule',
    'UnityEngine.InputLegacyModule','UnityEngine.TextCoreTextEngineModule','UnityEngine.TextCoreFontEngineModule','UnityEngine.PhysicsModule') |
    ForEach-Object { "$interop/$_.dll" }
Compile 'KKChat' 'library' (Get-ChildItem "$root/src/*.cs").FullName $refs
if ($GameProbe) { Compile 'KKChat.Probe' 'library' @("$root/tests/GameProbe.cs", "$root/tests/RuntimeSuite.cs") ($refs + "$out/KKChat.dll") }
if ($Test) {
    Compile 'KKChat.Tests' 'exe' @("$root/src/Session.cs", "$root/src/Wire.cs", "$root/tests/Program.cs") @()
    '{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"6.0.0"}}}' |
        Set-Content "$out/KKChat.Tests.runtimeconfig.json"
    & $dotnet "$out/KKChat.Tests.dll"
    if ($LASTEXITCODE -ne 0) { throw 'KKChat tests failed.' }
}
if ($Install) {
    Copy-Item "$out/KKChat.dll" "$GameDir/Mods/KKChat.dll"
    foreach ($cfg in Get-ChildItem "$root/config/*.cfg") {
        $dest = Join-Path "$GameDir/UserData" $cfg.Name
        if (!(Test-Path $dest)) { Copy-Item $cfg.FullName $dest }
    }
}
if ($Package) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $release = Join-Path $root 'release'
    New-Item -Type Directory -Force $release | Out-Null
    function Write-Archive($name, $entries) {
        $temp = Join-Path $out ([guid]::NewGuid().ToString() + '.zip')
        try {
            $zip = [System.IO.Compression.ZipFile]::Open($temp, 'Create')
            try {
                foreach ($entry in ($entries.Keys | Sort-Object)) {
                    $file = Join-Path $root $entries[$entry]
                    $zipped = $zip.CreateEntry($entry)
                    $zipped.LastWriteTime = [datetimeoffset]'2000-01-01T00:00:00+00:00'
                    $inputFile = [IO.File]::OpenRead($file)
                    try {
                        $outputFile = $zipped.Open()
                        try { $inputFile.CopyTo($outputFile) } finally { $outputFile.Dispose() }
                    } finally { $inputFile.Dispose() }
                }
            } finally { $zip.Dispose() }
            Move-Item -Force -LiteralPath $temp -Destination (Join-Path $release $name)
        } finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp } }
    }
    $player = @{ 'Mods/KKChat.dll' = 'bin/KKChat.dll' }
    $source = @{ 'build.ps1' = 'build.ps1' }
    foreach ($path in @('README.md', 'docs/ARCHITECTURE.md', 'docs/HOOKS.md', 'docs/TEST-REPORT.md', 'docs/runtime-checks.txt')) {
        $player[$path] = $path
        $source[$path] = $path
    }
    foreach ($cfg in Get-ChildItem "$root/config/*.cfg") {
        $player['UserData/' + $cfg.Name] = 'config/' + $cfg.Name
        $source['config/' + $cfg.Name] = 'config/' + $cfg.Name
    }
    foreach ($directory in @('src', 'tests', 'tools')) {
        foreach ($file in Get-ChildItem (Join-Path $root $directory) -File) {
            $path = "$directory/" + $file.Name
            $source[$path] = $path
        }
    }
    Write-Archive 'KKChat-1.1.0-ScheduleI-0.4.7f12.zip' $player
    Write-Archive 'KKChat-1.1.0-source.zip' $source
}
