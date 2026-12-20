# Films the Start menu of a test copy on the real screen and says how evenly it opens and closes. Never takes the keyboard.
param([int]$Times = 3)
$ErrorActionPreference = "Stop"; $repo = Split-Path $PSScriptRoot -Parent
if (& "$PSScriptRoot\busy.ps1") { "Something is full screen: not now."; exit 1 }
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Threading; using System.Diagnostics;
public static class Film {
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
  [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr d); [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr d, ref BI b, uint u, out IntPtr bits, IntPtr s, uint o); [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr d, IntPtr o);
  [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr a, int x, int y, int w, int h, IntPtr b, int sx, int sy, uint r); [DllImport("winmm.dll")] static extern int timeBeginPeriod(int n);
  [StructLayout(LayoutKind.Sequential)] struct BI { public int Size, W, H; public short P, B; public int C, I, X, Y, U, M, Z; }
  public static string Go(int ms, ManualResetEvent ready) {
    SetProcessDPIAware(); timeBeginPeriod(1); int sw = GetSystemMetrics(0), sh = GetSystemMetrics(1), w = 48, h = 700, x = sw / 2 - 250; IntPtr s = GetDC(IntPtr.Zero), d = CreateCompatibleDC(s), bits; var b = new BI { Size = 40, W = w, H = -h, P = 1, B = 32 };
    SelectObject(d, CreateDIBSection(d, ref b, 0, out bits, IntPtr.Zero, 0)); var now = new int[w * h]; var old = new int[w * h]; var at = new List<double>(); int shots = 0; var line = ""; var t = Stopwatch.StartNew(); ready.Set();
    while (t.ElapsedMilliseconds < ms) { BitBlt(d, 0, 0, w, h, s, x, sh - 770, 0x00CC0020); Marshal.Copy(bits, now, 0, now.Length); int diff = 0; for (int i = 0; i < now.Length; i += 7) { int p = now[i], q = old[i]; if (Math.Abs((p & 255) - (q & 255)) + Math.Abs((p >> 8 & 255) - (q >> 8 & 255)) > 3) diff++; } if (shots++ > 0 && diff > 40) { at.Add(t.Elapsed.TotalMilliseconds); long sum = 0; for (int i = 0; i < now.Length; i += 7) sum += Math.Abs((now[i] >> 8 & 255) - (old[i] >> 8 & 255)); if (at.Count < 40) line += string.Format(" {0:0}:{1:0.0}", t.Elapsed.TotalMilliseconds, sum * 7.0 / now.Length); } var z = old; old = now; now = z; }
    if (at.Count < 2) return "nothing moved (" + shots + " looks)"; double most = 0; for (int i = 1; i < at.Count; i++) most = Math.Max(most, at[i] - at[i - 1]);
    return string.Format("moved from {0:0} to {1:0} ms, {2} different pictures, longest wait between two {3:0} ms ({4} looks)", at[0], at[at.Count - 1], at.Count, most, shots) + "\r\n   time:change" + line; }
}
'@
$data = Join-Path ([IO.Path]::GetTempPath()) ("driftdock-look-" + [guid]::NewGuid().ToString("N")); New-Item -ItemType Directory $data | Out-Null
$env:DRIFTDOCK_DATA = $data; $env:DRIFTDOCK_QUIET = "1"; $env:DRIFTDOCK_ONLYSTART = "1"; $exe = "$repo\publish\Driftdock\Driftdock.exe"; $p = Start-Process $exe -PassThru
try { Start-Sleep 9; $e = New-Object Threading.ManualResetEvent $false
  foreach ($i in 1..$Times) { foreach ($what in "open", "close") { $q = Start-Process $exe -PassThru; "{0} {1}: {2}" -f $what, $i, [Film]::Go(1500, $e); Start-Sleep 1 } }
} finally { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue; if (Test-Path "$data\errors.log") { Get-Content "$data\errors.log" }; Start-Sleep 1; Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue }
