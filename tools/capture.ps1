# 調査結果ビューアーを起動し、各タブを UI Automation で切り替えて PrintWindow で撮影する。
param(
    [string]$OutDir = "$PSScriptRoot\..\build\screenshots",
    [int]$WaitMs = 1200
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms

Add-Type @"
using System;
using System.Drawing;
using System.Runtime.InteropServices;
public static class Shot {
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public static Bitmap Capture(IntPtr hwnd) {
        RECT r; GetWindowRect(hwnd, out r);
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        var bmp = new Bitmap(w, h);
        using (var g = Graphics.FromImage(bmp)) {
            IntPtr hdc = g.GetHdc();
            PrintWindow(hwnd, hdc, 2); // PW_RENDERFULLCONTENT
            g.ReleaseHdc(hdc);
        }
        return bmp;
    }
}
"@ -ReferencedAssemblies System.Drawing, System.Drawing.Primitives

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
Get-ChildItem $OutDir -Filter *.png -ErrorAction SilentlyContinue | Remove-Item -Force

$exe = Join-Path $PSScriptRoot "..\src\SpecViewer.App\bin\Debug\net10.0-windows\SpecViewer.App.exe"
if (-not (Test-Path $exe)) { throw "ビルド済み exe が見つかりません: $exe" }

$proc = Start-Process -FilePath $exe -PassThru
try {
    $deadline = (Get-Date).AddSeconds(30)
    $main = $null
    while ((Get-Date) -lt $deadline -and -not $main) {
        Start-Sleep -Milliseconds 400
        $proc.Refresh()
        if ($proc.MainWindowHandle -ne 0) {
            $main = [System.Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
        }
    }
    if (-not $main) { throw "メインウィンドウを取得できませんでした。" }
    Start-Sleep -Milliseconds ($WaitMs * 2)

    [void][Shot]::SetForegroundWindow($proc.MainWindowHandle)
    Start-Sleep -Milliseconds 500

    $tabCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::TabItem)
    $tabs = $main.FindAll([System.Windows.Automation.TreeScope]::Descendants, $tabCond)
    Write-Host ("タブ数: {0}" -f $tabs.Count)

    for ($i = 0; $i -lt $tabs.Count; $i++) {
        $tab = $tabs.Item($i)
        $name = $tab.Current.Name -replace '[\\/:*?"<>|]', '_'
        $pattern = $tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
        $pattern.Select()
        Start-Sleep -Milliseconds $WaitMs

        $bmp = [Shot]::Capture($proc.MainWindowHandle)
        $path = Join-Path $OutDir ("{0:d2}_{1}.png" -f ($i + 1), $name)
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        Write-Host ("撮影: {0}" -f $path)
    }
}
finally {
    if ($proc -and -not $proc.HasExited) {
        $proc.CloseMainWindow() | Out-Null
        Start-Sleep -Milliseconds 800
        if (-not $proc.HasExited) { $proc.Kill() }
    }
}
Write-Host "完了"
