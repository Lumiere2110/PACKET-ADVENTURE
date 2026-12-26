# 動作確認用のゲームや Unity 本体を、見えない別のデスクトップで起動する。人が使っている画面・キー・マウスを奪わない。
# Unity 本体は -batchmode でも前面を奪うので、ビルドとテストもこれを通す。
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools/run-hidden.ps1 制限秒数 起動する.exe 引数…
# 終了コードは起動したもの。時間切れは 124、起動できないときは 125。このスクリプトが止まれば、起動したものも終わる。
$ErrorActionPreference = "Stop"
Add-Type -TypeDefinition @'
using System; using System.ComponentModel; using System.Runtime.InteropServices; using System.Text;
public static class HiddenRun {
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SI { public int cb; public string r, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, cb2; public IntPtr r2, i, o, e; }
  [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr process, thread; public int pid, tid; }
  [StructLayout(LayoutKind.Sequential)] struct Limits { public long a, b; public uint flags; public UIntPtr c, d; public uint e; public UIntPtr f; public uint g, h; public ulong i1, i2, i3, i4, i5, i6; public UIntPtr j, k, l, m; }
  [DllImport("user32", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr CreateDesktopW(string name, IntPtr dev, IntPtr mode, int flags, uint access, IntPtr sa);
  [DllImport("user32")] static extern bool CloseDesktop(IntPtr h);
  [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr a, IntPtr b, bool inherit, uint flags, IntPtr env, string dir, ref SI si, out PI pi);
  [DllImport("kernel32", SetLastError = true)] static extern IntPtr CreateJobObjectW(IntPtr sa, IntPtr name);
  [DllImport("kernel32", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int kind, ref Limits info, int size);
  [DllImport("kernel32", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
  [DllImport("kernel32")] static extern bool TerminateJobObject(IntPtr job, uint code);
  [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr process, uint code);
  [DllImport("kernel32")] static extern uint ResumeThread(IntPtr thread);
  [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
  [DllImport("kernel32")] static extern bool GetExitCodeProcess(IntPtr h, out int code);
  [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
  static void Ok(bool ok, string what) { if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error(), what + " " + new Win32Exception(Marshal.GetLastWin32Error()).Message); }
  public static int Run(int seconds, string exe, string args, string dir) {
    var name = "GameCheck" + System.Diagnostics.Process.GetCurrentProcess().Id;
    var desk = CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero); Ok(desk != IntPtr.Zero, "CreateDesktop");
    var job = CreateJobObjectW(IntPtr.Zero, IntPtr.Zero); Ok(job != IntPtr.Zero, "CreateJobObject");
    var lim = new Limits { flags = 0x3000 }; Ok(SetInformationJobObject(job, 9, ref lim, Marshal.SizeOf(lim)), "SetInformationJobObject"); // 閉じたら終わる。子は入れない（Unity のライセンス係は、ほかの Unity と共用なので終わらせない）
    var si = new SI { desktop = "winsta0\\" + name }; si.cb = Marshal.SizeOf(si); PI pi;
    Ok(CreateProcessW(exe, new StringBuilder("\"" + exe + "\" " + args), IntPtr.Zero, IntPtr.Zero, false, 4, IntPtr.Zero, dir, ref si, out pi), "CreateProcess"); // 4 = 止めたまま作る
    try {
      if (!AssignProcessToJobObject(job, pi.process)) { var e = Marshal.GetLastWin32Error(); TerminateProcess(pi.process, 125); throw new Win32Exception(e, "AssignProcessToJobObject"); }
      ResumeThread(pi.thread);
      if (WaitForSingleObject(pi.process, (uint)seconds * 1000) != 0) { TerminateJobObject(job, 124); WaitForSingleObject(pi.process, 5000); return 124; }
      int code; GetExitCodeProcess(pi.process, out code); return code;
    } finally { CloseHandle(pi.thread); CloseHandle(pi.process); CloseHandle(job); CloseDesktop(desk); }
  }
}
'@
try {
    $exe = (Resolve-Path -LiteralPath $args[1]).ProviderPath
    $rest = @($args | Select-Object -Skip 2 | ForEach-Object { if ("$_" -match '[\s"]' -or "$_" -eq "") { '"' + ("$_" -replace '"', '\"') + '"' } else { "$_" } }) -join " "
    exit [HiddenRun]::Run([int]$args[0], $exe, $rest, (Get-Location).ProviderPath)
} catch { [Console]::Error.WriteLine("run-hidden: " + $_.Exception.Message); exit 125 }
