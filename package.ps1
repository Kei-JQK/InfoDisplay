param(
  [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
if (-not $NoBuild) { & (Join-Path $root 'build.ps1') }

$plugin = Get-Content (Join-Path $root 'Plugin.cs') -Raw
$m = [regex]::Match($plugin, 'Version\s*=\s*"([0-9]+\.[0-9]+\.[0-9]+)"')
if (-not $m.Success) { throw 'version not found in Plugin.cs' }
$version = $m.Groups[1].Value

$dist = Join-Path $root 'dist'
$dll = Join-Path $dist 'InfoDisplay.dll'
if (-not (Test-Path $dll)) { throw "missing $dll" }

$stage = Join-Path $dist 'stage'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
$plugDir = Join-Path $stage 'BepInEx\plugins\InfoDisplay'
New-Item -ItemType Directory -Force -Path $plugDir | Out-Null
Copy-Item $dll $plugDir -Force
# The zip has no screenshots folder: drop the image lines so the README reads cleanly when unzipped.
$readme = Get-Content (Join-Path $root 'README.md') -Raw
$readme = [regex]::Replace($readme, '(?m)^!\[[^\]]*\]\([^)]*\)\s*$\r?\n?', '')
Set-Content -Path (Join-Path $stage 'README.md') -Value $readme -Encoding UTF8
Copy-Item (Join-Path $root 'CHANGELOG.md') $stage -Force
Copy-Item (Join-Path $root 'LICENSE') $stage -Force

$zip = Join-Path $dist ("InfoDisplay-" + $version + ".zip")
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal

$hash = (Get-FileHash $zip -Algorithm SHA256).Hash
$dllHash = (Get-FileHash $dll -Algorithm SHA256).Hash
$lines = @(
  ("{0}  {1}" -f $hash, [System.IO.Path]::GetFileName($zip)),
  ("{0}  dist/{1}" -f $dllHash, 'InfoDisplay.dll')
)
Set-Content -Path (Join-Path $dist 'SHA256SUMS.txt') -Value $lines -Encoding ASCII

"packaged: $zip"
"size: {0:N0} bytes" -f (Get-Item $zip).Length
"sha256: $hash"
