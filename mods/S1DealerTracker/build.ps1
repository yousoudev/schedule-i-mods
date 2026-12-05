param(
    [string]$GameDir = 'D:\SteamLibrary\steamapps\common\Schedule I',
    [switch]$Test,
    [switch]$Probe,
    [switch]$Package
)
$ErrorActionPreference = 'Stop'
$dotnet = (Get-Command dotnet).Source
$dotnetRoot = Split-Path $dotnet
$sdk = (& $dotnet --version).Trim()
$compiler = Join-Path $dotnetRoot "sdk/$sdk/Roslyn/bincore/csc.dll"
$runtime = Get-ChildItem "$dotnetRoot/shared/Microsoft.NETCore.App/6.*" -Directory |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (!$runtime) { throw 'Install the .NET 6 x64 runtime.' }
$out = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $out | Out-Null
$framework = Get-ChildItem $runtime.FullName -Filter '*.dll' | Where-Object {
    $_.Name -match '^(System\.|netstandard|mscorlib)' -and $_.Name -notmatch 'Native'
} | ForEach-Object { '/r:' + $_.FullName }
function Compile($name, $target, [string[]]$sources, [string[]]$references) {
    & $dotnet $compiler /nologo /nostdlib+ /langversion:10 /deterministic+ /optimize+ "/target:$target" `
        "/out:$out/$name.dll" "/pathmap:$PSScriptRoot=/_/S1DealerTracker" @framework @references @sources
    if ($LASTEXITCODE -ne 0) { throw "$name compilation failed." }
}
if ($Test) {
    Compile 'StockTests' 'exe' @("$PSScriptRoot/src/Stock.cs", "$PSScriptRoot/tests/StockTests.cs") @()
    '{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"6.0.0"}}}' |
        Set-Content "$out/StockTests.runtimeconfig.json"
    & $dotnet "$out/StockTests.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Stock tests failed.' }
}
$refs = @('MelonLoader','0Harmony','Il2CppInterop.Runtime') |
    ForEach-Object { "/r:$GameDir/MelonLoader/net6/$_.dll" }
$refs += @('Assembly-CSharp','Il2CppFishNet.Runtime','Il2CppScheduleOne.Core','Il2Cppmscorlib',
    'Il2CppSystem','Il2CppSystem.Core','UnityEngine.CoreModule','UnityEngine.UI','UnityEngine.UIModule',
    'Unity.TextMeshPro','UnityEngine.TextRenderingModule','UnityEngine.TextCoreTextEngineModule',
    'UnityEngine.TextCoreFontEngineModule') | ForEach-Object { "/r:$GameDir/MelonLoader/Il2CppAssemblies/$_.dll" }
Compile 'S1DealerTracker' 'library' (Get-ChildItem "$PSScriptRoot/src/*.cs").FullName $refs
if ($Probe) {
    Compile 'S1DealerTracker.QA' 'library' @("$PSScriptRoot/tests/GameProbe.cs") ($refs + @("/r:$GameDir/MelonLoader/Il2CppAssemblies/UnityEngine.ScreenCaptureModule.dll", "/r:$out/S1DealerTracker.dll"))
}
if ($Package) {
    $release = Join-Path $PSScriptRoot 'release'
    New-Item -ItemType Directory -Force $release | Out-Null
    $version = [Reflection.AssemblyName]::GetAssemblyName("$out/S1DealerTracker.dll").Version.ToString(3)
    $zipPath = Join-Path $release "S1DealerTracker-$version-IL2CPP.zip"
    $temp = Join-Path $out ([guid]::NewGuid().ToString() + '.zip')
    $archive = [IO.Compression.ZipFile]::Open($temp, 'Create')
    try {
        foreach ($pair in @(@("$out/S1DealerTracker.dll", 'Mods/S1DealerTracker.dll'), @("$PSScriptRoot/README.md", 'README.md'))) {
            $entry = $archive.CreateEntry($pair[1])
            $entry.LastWriteTime = [datetimeoffset]'2000-01-01T00:00:00Z'
            $inputStream = [IO.File]::OpenRead($pair[0])
            try {
                $outputStream = $entry.Open()
                try { $inputStream.CopyTo($outputStream) } finally { $outputStream.Dispose() }
            } finally { $inputStream.Dispose() }
        }
    } finally { $archive.Dispose() }
    Move-Item -LiteralPath $temp -Destination $zipPath -Force
    Get-FileHash $zipPath
}
