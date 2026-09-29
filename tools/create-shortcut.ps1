# デスクトップに「調査結果ビューアー」のショートカットを作る。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'publish\SpecViewer.App.exe'
if (-not (Test-Path $exe)) {
    Write-Host '先に 起動.cmd を実行して publish フォルダーを作ってください。'
    exit 1
}
$desktop = [Environment]::GetFolderPath('Desktop')
$lnk = Join-Path $desktop '調査結果ビューアー.lnk'
$shell = New-Object -ComObject WScript.Shell
$sc = $shell.CreateShortcut($lnk)
$sc.TargetPath = $exe
$sc.WorkingDirectory = Split-Path -Parent $exe
$sc.Description = '調査結果（技術仕様書・パラメータシート・出典一覧表）ビューアー'
$sc.IconLocation = "$exe,0"
$sc.Save()
Write-Host "作成しました: $lnk"
