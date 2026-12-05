[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GameDir,
    [version]$CollectionVersion = '1.0.0'
)

$ErrorActionPreference = 'Stop'
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
$release = Join-Path $PSScriptRoot 'release'
New-Item -ItemType Directory -Force -Path $release | Out-Null

function Write-PlayerZip([string]$name, [System.Collections.IDictionary]$files) {
    $destination = Join-Path $release $name
    $temp = Join-Path $release ([guid]::NewGuid().ToString() + '.tmp')
    try {
        $zip = [System.IO.Compression.ZipFile]::Open($temp, 'Create')
        try {
            foreach ($entryName in $files.Keys) {
                $entry = $zip.CreateEntry($entryName)
                $entry.LastWriteTime = [datetimeoffset]'2000-01-01T00:00:00Z'
                $source = [System.IO.File]::OpenRead($files[$entryName])
                try {
                    $stream = $entry.Open()
                    try { $source.CopyTo($stream) } finally { $stream.Dispose() }
                } finally { $source.Dispose() }
            }
        } finally { $zip.Dispose() }
        [System.IO.File]::Move($temp, $destination, $true)
        Write-Output $destination
    } finally {
        if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
    }
}

$bundle = [ordered]@{}
foreach ($name in @('KKChat', 'CarStorage', 'S1DealerTracker', 'S1BlockadeOverride')) {
    $project = Join-Path $PSScriptRoot "mods/$name"
    $options = @{ GameDir = $GameDir }
    if ($name -ne 'CarStorage') { $options.Test = $true }
    & "$project/build.ps1" @options

    # MelonLoader reads the version from MelonInfo, including for mods without AssemblyVersion.
    $versionPattern = '^\[assembly: MelonInfo\(typeof\([^)]+\), "' + $name + '", "([\d.]+)"'
    $metadata = @(Select-String -Path "$project/src/*.cs" -Pattern $versionPattern)
    if ($metadata.Count -ne 1) { throw "Expected one MelonInfo version for $name." }
    $modVersion = [version]$metadata[0].Matches[0].Groups[1].Value
    $files = [ordered]@{ "Mods/$name.dll" = "$project/bin/$name.dll" }
    if ($name -eq 'KKChat') {
        foreach ($cfg in @('KKChat.Host.cfg', 'KKChat.Local.cfg')) {
            $files.Add("UserData/$cfg", "$project/config/$cfg")
        }
    }
    Write-PlayerZip "$name-$modVersion-IL2CPP.zip" $files
    foreach ($path in $files.Keys) { $bundle.Add($path, $files[$path]) }
}
Write-PlayerZip "Schedule-I-All-Mods-$CollectionVersion-IL2CPP.zip" $bundle
