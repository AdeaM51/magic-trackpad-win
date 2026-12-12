<#
.SYNOPSIS
  MagicTrackpadWin を復元・ビルド・テストし、配布用の単一 exe を dist\ に出力する。

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\build.ps1
  powershell -ExecutionPolicy Bypass -File scripts\build.ps1 -SkipTests
  powershell -ExecutionPolicy Bypass -File scripts\build.ps1 -NoPublish

.NOTES
  終了コード: 0 = 成功 / 1 = SDK なし / 2 = ビルド失敗 / 3 = テスト失敗 / 4 = 発行失敗
  .NET 10 SDK が必要（winget install Microsoft.DotNet.SDK.10）。
#>
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',
    [switch]$SkipTests,
    [switch]$NoPublish
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $root 'MagicTrackpadWin.slnx'
$appProject = Join-Path $root 'src\MagicTrackpadWin.App\MagicTrackpadWin.App.csproj'
$dist = Join-Path $root 'dist'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

function Find-Dotnet {
    # PATH 上の dotnet が 32bit 版（SDK なし）の場合があるため、64bit 版を優先して探す。
    $candidates = @(
        (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'),
        (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe')
    )
    $onPath = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($onPath) { $candidates += $onPath.Source }
    foreach ($c in $candidates) {
        if ($c -and (Test-Path $c)) {
            $sdks = & $c --list-sdks 2>$null
            if ($sdks -match '^10\.') { return $c }
        }
    }
    return $null
}

function Step($text) { Write-Host "`n=== $text ===" -ForegroundColor Cyan }

$dotnet = Find-Dotnet
if (-not $dotnet) {
    Write-Host '.NET 10 SDK が見つかりません。次のコマンドでインストールしてください: winget install Microsoft.DotNet.SDK.10' -ForegroundColor Red
    exit 1
}
Write-Host "dotnet: $dotnet"

Step '復元（NuGet パッケージの取得）'
& $dotnet restore $solution
if ($LASTEXITCODE -ne 0) { Write-Host '復元に失敗しました。ネットワーク接続を確認してください。' -ForegroundColor Red; exit 2 }

Step "ビルド（$Configuration）"
& $dotnet build $solution -c $Configuration --no-restore
if ($LASTEXITCODE -ne 0) { Write-Host 'ビルドに失敗しました。上のエラーを確認してください。' -ForegroundColor Red; exit 2 }

if (-not $SkipTests) {
    Step 'テスト'
    $results = Join-Path $root 'artifacts\test-results'
    & $dotnet test $solution -c $Configuration --no-build --logger "trx;LogFilePrefix=tests" --results-directory $results
    if ($LASTEXITCODE -ne 0) { Write-Host "テストが失敗しました。結果: $results" -ForegroundColor Red; exit 3 }
}

if (-not $NoPublish) {
    Step '発行（単一 exe）'
    # 実行中の exe があると上書きできないため、確認して案内する。
    $running = Get-Process -Name 'MagicTrackpadWin' -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$dist*" }
    if ($running) {
        Write-Host 'dist\MagicTrackpadWin.exe が実行中です。トレイアイコンから終了してから再実行してください。' -ForegroundColor Red
        exit 4
    }
    & $dotnet publish $appProject -c $Configuration -o $dist
    if ($LASTEXITCODE -ne 0) { Write-Host '発行に失敗しました。' -ForegroundColor Red; exit 4 }
    Get-ChildItem $dist -Filter *.pdb | Remove-Item -Force
    $exe = Join-Path $dist 'MagicTrackpadWin.exe'
    if (-not (Test-Path $exe)) { Write-Host 'exe が出力されませんでした。' -ForegroundColor Red; exit 4 }
    $sizeMb = [math]::Round((Get-Item $exe).Length / 1MB, 1)
    Write-Host "`n完成: $exe（$sizeMb MB）" -ForegroundColor Green
}

exit 0
