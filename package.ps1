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
# Read and write as UTF-8 explicitly: Get-Content/Set-Content default to the ANSI code page on
# Windows PowerShell and would turn the em dashes and middle dots into mojibake.
$utf8 = New-Object System.Text.UTF8Encoding($false)
$readme = [System.IO.File]::ReadAllText((Join-Path $root 'README.md'), [System.Text.Encoding]::UTF8)
$readme = [regex]::Replace($readme, '(?m)^!\[[^\]]*\]\([^)]*\)\s*$\r?\n?', '')
[System.IO.File]::WriteAllText((Join-Path $stage 'README.md'), $readme, $utf8)
Copy-Item (Join-Path $root 'CHANGELOG.md') $stage -Force
Copy-Item (Join-Path $root 'LICENSE') $stage -Force

$zip = Join-Path $dist ("InfoDisplay-" + $version + ".zip")
if (Test-Path $zip) { Remove-Item $zip -Force }

# Write the archive by hand instead of Compress-Archive: on Windows that one stores the entry names
# with backslashes, and RevaMP's mod browser rejects any entry that contains one ("Unsafe archive
# path"). Every entry name here is built with '/' and checked against the same rules afterwards.
function New-ModZip([string]$folder, [string]$path) {
  Add-Type -AssemblyName System.IO.Compression | Out-Null
  Add-Type -AssemblyName System.IO.Compression.FileSystem | Out-Null
  $files = Get-ChildItem -Path $folder -Recurse -File | Sort-Object FullName
  $stream = [System.IO.File]::Open($path, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write)
  try {
    $archive = New-Object System.IO.Compression.ZipArchive($stream, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
      foreach ($file in $files) {
        $relative = $file.FullName.Substring($folder.Length + 1).Replace('\', '/')
        $entry = $archive.CreateEntry($relative, [System.IO.Compression.CompressionLevel]::Optimal)
        $entry.LastWriteTime = [System.DateTimeOffset]$file.LastWriteTime
        $out = $entry.Open()
        try {
          $in = [System.IO.File]::OpenRead($file.FullName)
          try { $in.CopyTo($out) } finally { $in.Dispose() }
        } finally { $out.Dispose() }
      }
    } finally { $archive.Dispose() }
  } finally { $stream.Dispose() }
}

New-ModZip $stage $zip

# The same rules TLDRevamp.Net.ModCatalog.SafeEntry applies to a downloaded archive.
$archive = [System.IO.Compression.ZipFile]::OpenRead($zip)
try {
  $names = @()
  foreach ($entry in $archive.Entries) {
    $n = $entry.FullName
    $names += $n
    $segments = $n.TrimEnd('/').Split('/')
    $badSegment = $false
    foreach ($s in $segments) { if ($s.Length -eq 0 -or $s.EndsWith('.')) { $badSegment = $true } }
    if ($n.Contains('\') -or $n.StartsWith('/') -or $n.Contains(':') -or $badSegment) {
      throw "unsafe zip entry: $n"
    }
  }
} finally { $archive.Dispose() }

$expected = 'BepInEx/plugins/InfoDisplay/InfoDisplay.dll'
if ($names -notcontains $expected) { throw "the archive has no $expected" }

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
"entries:"
$names | ForEach-Object { "  $_" }
