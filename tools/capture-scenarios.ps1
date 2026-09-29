# 代表的な操作（章の表示・絞り込み・横断検索）を UI Automation で再現して撮影する。
param(
    [string]$OutDir = "$PSScriptRoot\..\build\screenshots",
    [int]$WaitMs = 1100
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing

Add-Type @"
using System;
using System.Drawing;
using System.Runtime.InteropServices;
public static class Shot2 {
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public static Bitmap Capture(IntPtr hwnd) {
        RECT r; GetWindowRect(hwnd, out r);
        var bmp = new Bitmap(r.Right - r.Left, r.Bottom - r.Top);
        using (var g = Graphics.FromImage(bmp)) {
            IntPtr hdc = g.GetHdc();
            PrintWindow(hwnd, hdc, 2);
            g.ReleaseHdc(hdc);
        }
        return bmp;
    }
}
"@ -ReferencedAssemblies System.Drawing, System.Drawing.Primitives

$UIA = [System.Windows.Automation.AutomationElement]
$Scope = [System.Windows.Automation.TreeScope]::Descendants

function Find-ByType($root, $type, $namePart) {
    $cond = New-Object System.Windows.Automation.PropertyCondition($UIA::ControlTypeProperty, $type)
    foreach ($e in $root.FindAll($Scope, $cond)) {
        if (-not $namePart -or $e.Current.Name -like "*$namePart*") { return $e }
    }
    return $null
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$exe = Join-Path $PSScriptRoot "..\src\SpecViewer.App\bin\Debug\net10.0-windows\SpecViewer.App.exe"
$proc = Start-Process -FilePath $exe -PassThru

try {
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline -and $proc.MainWindowHandle -eq 0) {
        Start-Sleep -Milliseconds 400; $proc.Refresh()
    }
    if ($proc.MainWindowHandle -eq 0) { throw "ウィンドウを取得できません" }
    $main = $UIA::FromHandle($proc.MainWindowHandle)
    Start-Sleep -Milliseconds 2500
    [void][Shot2]::SetForegroundWindow($proc.MainWindowHandle)
    Start-Sleep -Milliseconds 600

    function Select-Tab($namePart) {
        $tab = Find-ByType $main ([System.Windows.Automation.ControlType]::TabItem) $namePart
        if (-not $tab) { throw "タブが見つかりません: $namePart" }
        $tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Milliseconds $WaitMs
    }
    function Save-Shot($name) {
        $bmp = [Shot2]::Capture($proc.MainWindowHandle)
        $path = Join-Path $OutDir "$name.png"
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        Write-Host "撮影: $path"
    }

    # 章の中の表と注意ボックス
    Select-Tab "技術仕様書"
    $node = Find-ByType $main ([System.Windows.Automation.ControlType]::TreeItem) "第5章"
    if ($node) {
        $node.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Milliseconds ($WaitMs + 600)
        Save-Shot "06_技術仕様書_第5章（表と注意ボックス）"
    }
    $node19 = Find-ByType $main ([System.Windows.Automation.ControlType]::TreeItem) "第19章"
    if ($node19) {
        $node19.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Milliseconds ($WaitMs + 600)
        Save-Shot "07_技術仕様書_第19章（期日の表）"
    }

    # 未確認のみで絞り込み
    Select-Tab "パラメータ"
    $chk = Find-ByType $main ([System.Windows.Automation.ControlType]::CheckBox) "未確認のみ"
    if ($chk) {
        $chk.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
        Start-Sleep -Milliseconds $WaitMs
        Save-Shot "08_パラメータ_未確認のみ"
        $chk.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
        Start-Sleep -Milliseconds 400
    }

    # 横断検索
    Select-Tab "横断検索"
    $edits = (Find-ByType $main ([System.Windows.Automation.ControlType]::Edit) $null)
    if ($edits) {
        $edits.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue("Connect Sync 2.5.79.0")
        Start-Sleep -Milliseconds 300
        $btn = Find-ByType $main ([System.Windows.Automation.ControlType]::Button) "検索"
        if ($btn) {
            $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            Start-Sleep -Milliseconds ($WaitMs + 500)
            Save-Shot "09_横断検索_結果"
        }
    }

    # 概要（期日の既定表示）
    Select-Tab "概要"
    Start-Sleep -Milliseconds 600
    Save-Shot "10_概要_これからの期日"
}
finally {
    if ($proc -and -not $proc.HasExited) {
        $proc.CloseMainWindow() | Out-Null
        Start-Sleep -Milliseconds 800
        if (-not $proc.HasExited) { $proc.Kill() }
    }
}
Write-Host "完了"
