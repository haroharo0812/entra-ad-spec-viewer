@echo off
setlocal
cd /d "%~dp0"
set "EXE=publish\SpecViewer.App.exe"

if /i "%~1"=="/rebuild" (
    if exist "publish" rd /s /q "publish"
)

if not exist "%EXE%" (
    echo 初回起動のためビルドします。1 分ほどかかります...
    dotnet publish src\SpecViewer.App\SpecViewer.App.csproj -c Release -o publish --nologo
    if errorlevel 1 (
        echo.
        echo ビルドに失敗しました。.NET 10 SDK が入っているか確認してください。
        pause
        exit /b 1
    )
)

start "" "%EXE%"
endlocal
