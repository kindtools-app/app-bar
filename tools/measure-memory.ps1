<#
  Pomiar pamięci paska (etap 1). Buduje Release, uruchamia pasek z 10 pozycjami (tools\test-settings.json),
  mierzy "\Process(AppBar)\Working Set - Private" w trzech stanach:
    A) po starcie i minucie spoczynku (pasek schowany),
    B) po 20 wysunięciach z falą i kolejnej minucie spoczynku,
    C) po sztucznym wyciśnięciu pamięci (EmptyWorkingSet z zewnątrz), potem jedno wysunięcie -> D.
  Uwaga: skrypt sam rusza kursorem myszy (wysuwanie paska) – w tym czasie nie używaj myszy.
  -Warp: grafika programowa (WARP) zamiast karty – różnica z pomiarem bez -Warp ~ udział sterownika GPU.
#>
param([switch]$Warp, [int]$Reveals = 20, [int]$RestSeconds = 60)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class AbMeasure {
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e);
  [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
  [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
  [DllImport("psapi.dll")] public static extern bool EmptyWorkingSet(IntPtr h);
  // ruch przez mouse_event, żeby przeszedł przez hak WH_MOUSE_LL jak prawdziwa mysz
  public static void MoveTo(int x, int y, int w, int h) { mouse_event(0x0001 | 0x8000, x * 65535 / (w - 1), y * 65535 / (h - 1), 0, UIntPtr.Zero); }
  public static bool Squeeze(int pid) { IntPtr h = OpenProcess(0x0100 | 0x0400, false, pid); if (h == IntPtr.Zero) return false; bool ok = EmptyWorkingSet(h); CloseHandle(h); return ok; }
}
'@

$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$w = $screen.Width; $h = $screen.Height; $cx = [int]($w / 2)
function Set-Cursor($x, $y) { [AbMeasure]::MoveTo($x, $y, $w, $h) }
function PrivateWs { [math]::Round((Get-Counter '\Process(AppBar)\Working Set - Private').CounterSamples[0].CookedValue / 1MB, 1) }
function Reveal {
  Set-Cursor $cx 0; Start-Sleep -Milliseconds 600
  for ($x = $cx - 280; $x -le $cx + 280; $x += 40) { Set-Cursor $x 30; Start-Sleep -Milliseconds 40 }
  Set-Cursor $cx 500; Start-Sleep -Milliseconds 900
}

Get-Process AppBar -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
dotnet build "$root\src\AppBar.App" -c Release -nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'budowanie Release nie powiodło się' }
$exe = "$root\src\AppBar.App\bin\Release\net10.0-windows10.0.19041.0\AppBar.exe"

# kopia ustawień poza %APPDATA% – pasek może je zapisać, a nie chcemy ruszać prawdziwych
$work = Join-Path $env:TEMP 'appbar-measure'
New-Item -ItemType Directory -Force $work | Out-Null
$settings = "$work\settings.json"
(Get-Content "$PSScriptRoot\test-settings.json" -Raw -Encoding UTF8).Replace('{USERPROFILE}', $env:USERPROFILE.Replace('\', '\\')) |
  Set-Content $settings -Encoding UTF8

$log = "$env:LOCALAPPDATA\AppBar\appbar.log"
$logStart = if (Test-Path $log) { (Get-Content $log -Encoding UTF8).Count } else { 0 }
$orig = New-Object AbMeasure+POINT; [void][AbMeasure]::GetCursorPos([ref]$orig)

$argList = @('--settings', "`"$settings`"", '--memory-report', '--debug-fps')
if ($Warp) { $argList += '--warp' }
$p = Start-Process $exe -ArgumentList $argList -PassThru
try {
  Set-Cursor $cx 500
  Start-Sleep -Seconds $RestSeconds
  $a = PrivateWs
  for ($i = 0; $i -lt $Reveals; $i++) { Reveal }
  Start-Sleep -Seconds $RestSeconds
  $b = PrivateWs
  if (-not [AbMeasure]::Squeeze($p.Id)) { throw 'EmptyWorkingSet nie powiódł się' }
  Start-Sleep -Milliseconds 500
  $c = PrivateWs
  $squeezeLine = (Get-Content $log -Encoding UTF8).Count
  Reveal
  Start-Sleep -Seconds 2
  $d = PrivateWs
} finally {
  [void][AbMeasure]::SetCursorPos($orig.X, $orig.Y)
  Stop-Process $p -Force -ErrorAction SilentlyContinue
}

$lines = Get-Content $log -Encoding UTF8
$run = $lines[$logStart..($lines.Count - 1)]
$afterSqueeze = $lines[$squeezeLine..($lines.Count - 1)] | Where-Object { $_ -match 'animacja:' } | Select-Object -First 1
$anims = $run | Where-Object { $_ -match 'animacja: .* najdłuższa przerwa ([\d.]+) ms' } | ForEach-Object { [double]$Matches[1] }

$mode = if ($Warp) { 'WARP (bez karty)' } else { 'karta graficzna' }
"=== AppBar – pomiar pamięci, $mode ==="
"A  po starcie + ${RestSeconds} s:              $a MB"
"B  po $Reveals wysunięciach + ${RestSeconds} s:       $b MB"
"C  zaraz po EmptyWorkingSet:          $c MB"
"D  po jednym wysunięciu:              $d MB"
$run | Where-Object { $_ -match 'gotowy po|pamięć:' } | ForEach-Object { $_.Substring(24) }
"pierwsze wysunięcie po wyciśnięciu: $($afterSqueeze.Substring(24))"
if ($anims) { "najdłuższa przerwa między klatkami we wszystkich animacjach: $(($anims | Measure-Object -Maximum).Maximum) ms (mediana animacji $(($anims | Sort-Object)[[int]($anims.Count/2)]) ms)" }
