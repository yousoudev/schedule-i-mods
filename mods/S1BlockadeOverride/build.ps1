param(
    [string]$GameDir = 'D:\SteamLibrary\steamapps\common\Schedule I',
    [switch]$Test, [switch]$Probe, [switch]$Package
)
$ErrorActionPreference = 'Stop'
$dotnet = (Get-Command dotnet).Source
$root = Split-Path $dotnet
$sdk = (& $dotnet --version).Trim()
$compiler = Join-Path $root "sdk/$sdk/Roslyn/bincore/csc.dll"
$runtime = Get-ChildItem "$root/shared/Microsoft.NETCore.App/6.*" -Directory |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (!$runtime) { throw 'Install the x64 .NET 6 runtime used by MelonLoader.' }
$out = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $out | Out-Null
$framework = Get-ChildItem $runtime.FullName -Filter '*.dll' |
    Where-Object { $_.Name -match '^(System\.|netstandard|mscorlib)' -and $_.Name -notmatch 'Native' } |
    ForEach-Object { '/r:' + $_.FullName }
$references = @('MelonLoader', '0Harmony', 'Il2CppInterop.Runtime') |
    ForEach-Object { "/r:$GameDir/MelonLoader/net6/$_.dll" }
$references += @('Assembly-CSharp', 'Il2CppFishNet.Runtime', 'Il2CppScheduleOne.Core', 'Il2Cppmscorlib',
    'Il2CppSystem', 'UnityEngine.CoreModule', 'UnityEngine.PhysicsModule', 'UnityEngine.AIModule') |
    ForEach-Object { "/r:$GameDir/MelonLoader/Il2CppAssemblies/$_.dll" }
function Compile($name, $target, $files, $refs) {
    & $dotnet $compiler /nologo /nostdlib+ /langversion:10 /deterministic+ /optimize+ "/target:$target" "/out:$out/$name.dll" "/pathmap:$PSScriptRoot=/_/S1BlockadeOverride" @framework @refs @files
    if ($LASTEXITCODE -ne 0) { throw "$name compilation failed." }
}
Compile 'S1BlockadeOverride' 'library' (Get-ChildItem "$PSScriptRoot/src/*.cs").FullName $references
if ($Test) {
    Compile 'SaveTests' 'exe' @("$PSScriptRoot/src/OverrideSave.cs", "$PSScriptRoot/tests/SaveTests.cs") @()
    '{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"6.0.0"}}}' |
        Set-Content "$out/SaveTests.runtimeconfig.json"
    & $dotnet "$out/SaveTests.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Save tests failed.' }
}
if ($Probe) {
    Compile 'S1BlockadeOverride.Probe' 'library' @("$PSScriptRoot/tests/GameProbe.cs", "$PSScriptRoot/tests/Loopback.cs", "$PSScriptRoot/tests/Passage.cs") $references
}
if ($Package) {
    $release = Join-Path $PSScriptRoot 'release'
    New-Item -ItemType Directory -Force $release | Out-Null
    $version = [Reflection.AssemblyName]::GetAssemblyName("$out/S1BlockadeOverride.dll").Version.ToString(3)
    $temp = Join-Path $out ([guid]::NewGuid().ToString() + '.zip')
    $zip = [IO.Compression.ZipFile]::Open($temp, 'Create')
    try {
        foreach ($pair in @(@("$out/S1BlockadeOverride.dll", 'Mods/S1BlockadeOverride.dll'), @("$PSScriptRoot/README.md", 'README.md'))) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $pair[0], $pair[1]) | Out-Null
        }
    } finally { $zip.Dispose() }
    Move-Item -LiteralPath $temp -Destination "$release/S1BlockadeOverride-$version-IL2CPP.zip" -Force
}
