# Builds the plugin and FM PhysioLab.exe, then packs the release zip into .\out
# Usage: .\build.ps1 [-FM27Dir "<Football Manager 27 folder>"]
param(
    [string]$FM27Dir = "C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27"
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'out'

if (-not (Test-Path (Join-Path $FM27Dir 'BepInEx\core\BepInEx.Core.dll'))) {
    throw "BepInEx not found in '$FM27Dir'. Install BepInEx 6 IL2CPP there, or pass -FM27Dir."
}
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $out | Out-Null

dotnet build "$root\src\FM27InjuryTuner\FM27InjuryTuner.csproj" -c Release -o "$out\plugin" "-p:FM27Dir=$FM27Dir"
if ($LASTEXITCODE -ne 0) { throw 'plugin build failed' }

dotnet publish "$root\src\FM27InjuryEditor\FM27InjuryEditor.csproj" -c Release -o "$out\editor"
if ($LASTEXITCODE -ne 0) { throw 'editor build failed' }

[xml]$proj = Get-Content "$root\src\FM27InjuryEditor\FM27InjuryEditor.csproj"
$version = @($proj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
$zipPath = Join-Path $out "FM-PhysioLab-v$version.zip"

# Zip entries use forward slashes and UTF-8 names (Korean file name inside) so every unzip tool reads them.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$files = @(
    @("$root\dist\FM PhysioLab 설치 방법.txt", 'FM PhysioLab 설치 방법.txt'),
    @("$out\editor\FM PhysioLab.exe", 'FM PhysioLab.exe'),
    @("$out\plugin\FM27.InjuryTuner.dll", 'BepInEx/plugins/FM27InjuryTuner/FM27.InjuryTuner.dll')
)
$fs = [IO.File]::Open($zipPath, 'CreateNew')
$zip = New-Object IO.Compression.ZipArchive($fs, 'Create', $false, [Text.Encoding]::UTF8)
foreach ($f in $files) { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f[0], $f[1], 'Optimal') }
$zip.Dispose(); $fs.Dispose()

$hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash
Write-Host ""
Write-Host "Release zip: $zipPath"
Write-Host "SHA256:      $hash"
