param(
  [string]$GameDir = ''
)
$ErrorActionPreference = 'Stop'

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
  throw 'The Long Drive not found.'
}

$game = Find-GameDir
$managed = Join-Path $game 'TheLongDrive_Data\Managed'
$core = Join-Path $game 'BepInEx\core'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe' }

$out = Join-Path $PSScriptRoot '..\dist-test'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$dll = Join-Path $out 'InfoDisplayTest.dll'

$refs = @(
  (Join-Path $managed 'mscorlib.dll'),
  (Join-Path $managed 'netstandard.dll'),
  (Join-Path $managed 'System.Core.dll'),
  (Join-Path $managed 'Assembly-CSharp.dll'),
  (Join-Path $managed 'UnityEngine.dll'),
  (Join-Path $managed 'UnityEngine.CoreModule.dll'),
  (Join-Path $managed 'UnityEngine.UI.dll'),
  (Join-Path $managed 'UnityEngine.UIModule.dll'),
  (Join-Path $managed 'UnityEngine.TextCoreFontEngineModule.dll'),
  (Join-Path $managed 'UnityEngine.ScreenCaptureModule.dll'),
  (Join-Path $managed 'Unity.TextMeshPro.dll'),
  (Join-Path $core 'BepInEx.dll'),
  (Join-Path $core '0Harmony.dll')
)
foreach ($r in $refs) { if (-not (Test-Path $r)) { throw "missing reference: $r" } }

$cscArgs = @('/target:library', '/platform:anycpu', '/optimize+', '/nologo', '/warn:4', '/nostdlib+', '/noconfig', "/out:$dll")
foreach ($r in $refs) { $cscArgs += "/r:$r" }
$cscArgs += (Join-Path $PSScriptRoot 'TestHarness.cs')
& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw "compile failed ($LASTEXITCODE)" }
"built test: $dll"

$dst = Join-Path $game 'BepInEx\plugins\InfoDisplayTest'
New-Item -ItemType Directory -Force -Path $dst | Out-Null
Copy-Item $dll $dst -Force
"deployed test: $dst"
