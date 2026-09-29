# ⑥ 更新確認タブを実際に動かして（MS Learn へ取得）撮影する。
param(
    [string]$OutDir = "$PSScriptRoot\..\build\screenshots",
    [int]$WaitSeconds = 150
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @"
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class ShotU {
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint f);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  public static Bitmap Cap(IntPtr h){ RECT r; GetWindowRect(h, out r);
    var b = new Bitmap(r.Right-r.Left, r.Bottom-r.Top);
    using(var g = Graphics.FromImage(b)){ IntPtr hdc=g.GetHdc(); PrintWindow(h,hdc,2); g.ReleaseHdc(hdc);} return b; }
}
"@ -ReferencedAssemblies System.Drawing, System.Drawing.Primitives

$UIA = [System.Windows.Automation.AutomationElement]
$Scope = [System.Windows.Automation.TreeScope]::Descendants
$exe = Join-Path $PSScriptRoot "..\src\SpecViewer.App\bin\Debug\net10.0-windows\SpecViewer.App.exe"
$proc = Start-Process $exe -PassThru
try {
    $t = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $t -and $proc.MainWindowHandle -eq 0) { Start-Sleep -Milliseconds 400; $proc.Refresh() }
    Start-Sleep -Milliseconds 3000
    [void][ShotU]::SetForegroundWindow($proc.MainWindowHandle); Start-Sleep -Milliseconds 700
    $main = $UIA::FromHandle($proc.MainWindowHandle)

    function Find($type, $name) {
        $c = New-Object System.Windows.Automation.PropertyCondition($UIA::ControlTypeProperty, $type)
        foreach ($e in $main.FindAll($Scope, $c)) { if ($e.Current.Name -like "*$name*") { return $e } }
        return $null
    }
    function Save($name) {
        $b = [ShotU]::Cap($proc.MainWindowHandle)
        $p = Join-Path $OutDir "$name.png"
        $b.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
        Write-Host "撮影: $p"
    }

    (Find ([System.Windows.Automation.ControlType]::TabItem) "更新確認").GetCurrentPattern(
        [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 1500
    Save "15_更新確認_取得前"

    $btn = Find ([System.Windows.Automation.ControlType]::Button) "最新情報を取得"
    if (-not $btn) { throw '取得ボタンが見つかりません' }
    $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Write-Host "取得を開始しました。最大 $WaitSeconds 秒待ちます..."

    $cancel = Find ([System.Windows.Automation.ControlType]::Button) "中止"
    $deadline = (Get-Date).AddSeconds($WaitSeconds)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 3
        if ($cancel -and -not $cancel.Current.IsEnabled) { break }
    }
    Start-Sleep -Milliseconds 1500
    Save "16_更新確認_取得後"

    # 「更新あり」または「本文変更」の行を選んで詳細を撮る
    $rows = @()
    $cond = New-Object System.Windows.Automation.PropertyCondition($UIA::ControlTypeProperty, [System.Windows.Automation.ControlType]::DataItem)
    foreach ($r in $main.FindAll($Scope, $cond)) { $rows += $r }
    Write-Host ("グリッド行: {0}" -f $rows.Count)
    foreach ($r in $rows) {
        $name = $r.Current.Name
        if ($name -match '更新あり|本文変更') {
            try {
                $r.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
                Start-Sleep -Milliseconds 1200
                Save "17_更新確認_詳細"
                break
            } catch { }
        }
    }
}
finally {
    if (-not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 900; if (-not $proc.HasExited) { $proc.Kill() } }
}
Write-Host "完了"
