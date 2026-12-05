param([string]$GameDir = 'D:\SteamLibrary\steamapps\common\Schedule I')
$ErrorActionPreference = 'Stop'

# Use the installed SDK and the same .NET 6 assemblies as MelonLoader.
$dotnet = (Get-Command dotnet).Source
$dotnetRoot = Split-Path $dotnet
$sdk = (& $dotnet --version).Trim()
$compiler = Join-Path $dotnetRoot "sdk/$sdk/Roslyn/bincore/csc.dll"
$runtime = Get-ChildItem "$dotnetRoot/shared/Microsoft.NETCore.App/6.*" -Directory |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (!$runtime) { throw 'The .NET 6 x64 runtime is required.' }

$references = @('System.Private.CoreLib', 'System.Runtime', 'netstandard') |
    ForEach-Object { "/r:$($runtime.FullName)/$_.dll" }
$references += @('MelonLoader', '0Harmony', 'Il2CppInterop.Runtime') |
    ForEach-Object { "/r:$GameDir/MelonLoader/net6/$_.dll" }
$references += @('Assembly-CSharp', 'Il2CppFishNet.Runtime', 'Il2Cppmscorlib', 'UnityEngine.CoreModule') |
    ForEach-Object { "/r:$GameDir/MelonLoader/Il2CppAssemblies/$_.dll" }

$out = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $out | Out-Null
& $dotnet $compiler /nologo /nostdlib+ /langversion:10 /target:library /optimize+ /deterministic+ `
    "/pathmap:$PSScriptRoot=/_/CarStorage" "/out:$out/CarStorage.dll" @references "$PSScriptRoot/src/CarStorage.cs"
if ($LASTEXITCODE -ne 0) { throw 'CarStorage compilation failed.' }
