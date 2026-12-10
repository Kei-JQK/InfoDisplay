param(
  [string]$GameDir = '',
  [string]$Name = 'InfoDisplay',
  [string]$DeployDir = 'InfoDisplay',
  [switch]$Deploy
)
$ErrorActionPreference = 'Stop'

function Stop-TldIfRunning {
  $running = Get-Process -Name 'TheLongDrive' -ErrorAction SilentlyContinue
  if (-not $running) { return }
  "The Long Drive is running; stopping it before installing (it keeps the old DLL locked)."
  $running | Stop-Process -Force
  Start-Sleep -Seconds 2
}

function Find-GameDir {
  if ($GameDir -and (Test-Path (Join-Path $GameDir 'TheLongDrive.exe'))) { return $GameDir }
  $candidates = @()
  if ($env:TLD_GAME_DIR) { $candidates += $env:TLD_GAME_DIR }
  try {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction Stop).SteamPath
    if ($steam) {
      $steam = $steam -replace '/', '\'
      $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
      if (Test-Path $vdf) {
        foreach ($m in [regex]::Matches((Get-Content -Raw $vdf), '"path"\s+"([^"]+)"')) {
          $candidates += (Join-Path ($m.Groups[1].Value -replace '\\\\', '\') 'steamapps\common\The Long Drive')
        }
      }
    }
  } catch { }
  foreach ($c in $candidates) { if ($c -and (Test-Path (Join-Path $c 'TheLongDrive.exe'))) { return $c } }
  throw 'The Long Drive not found. Pass -GameDir "path\to\The Long Drive".'
}

$game = Find-GameDir
"game: $game"
$managed = Join-Path $game 'TheLongDrive_Data\Managed'
$core = Join-Path $game 'BepInEx\core'
if (-not (Test-Path (Join-Path $core 'BepInEx.dll'))) { throw "BepInEx not found in $core" }

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe (the .NET Framework compiler) was not found.' }

$out = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$dll = Join-Path $out ($Name + '.dll')

$refs = @(
  (Join-Path $managed 'mscorlib.dll'),
  (Join-Path $managed 'netstandard.dll'),
  (Join-Path $managed 'System.Core.dll'),
  (Join-Path $managed 'Assembly-CSharp.dll'),
  (Join-Path $managed 'UnityEngine.dll'),
  (Join-Path $managed 'UnityEngine.CoreModule.dll'),
  (Join-Path $managed 'UnityEngine.PhysicsModule.dll'),
  (Join-Path $managed 'UnityEngine.UI.dll'),
  (Join-Path $managed 'UnityEngine.UIModule.dll'),
  (Join-Path $managed 'UnityEngine.TextCoreFontEngineModule.dll'),
  (Join-Path $managed 'Unity.TextMeshPro.dll'),
  (Join-Path $core 'BepInEx.dll'),
  (Join-Path $core '0Harmony.dll')
)
foreach ($r in $refs) { if (-not (Test-Path $r)) { throw "missing reference: $r" } }

$sources = @(Get-ChildItem -Path $PSScriptRoot -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) { throw 'no sources found' }

$cscArgs = @('/target:library', '/platform:anycpu', '/optimize+', '/nologo', '/warn:4', '/nostdlib+', '/noconfig', "/out:$dll")
foreach ($r in $refs) { $cscArgs += "/r:$r" }
$cscArgs += $sources

& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw "compile failed ($LASTEXITCODE)" }
"built: $dll  ({0:N0} bytes)" -f (Get-Item $dll).Length

if ($Deploy) {
  Stop-TldIfRunning
  $dst = Join-Path $game ('BepInEx\plugins\' + $DeployDir)
  New-Item -ItemType Directory -Force -Path $dst | Out-Null
  Copy-Item $dll $dst -Force
  "deployed: $dst\$Name.dll"
}
