<#
.SYNOPSIS
  dist\MagicTrackpadWin.exe に説明とライセンスの文書を添えて、配布用の ZIP を artifacts\ に作る。

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\build.ps1
  powershell -ExecutionPolicy Bypass -File scripts\package.ps1

.NOTES
  終了コード: 0 = 成功 / 1 = exe がない / 2 = .NET のライセンスの文書が見つからない
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'dist\MagicTrackpadWin.exe'
if (-not (Test-Path $exe)) { Write-Host 'dist\MagicTrackpadWin.exe がありません。先に scripts\build.ps1 を実行してください。' -ForegroundColor Red; exit 1 }

$version = (Get-Item $exe).VersionInfo.FileVersion -replace '\.0$'
$name = "MagicTrackpadWin-$version-win-x64"
$stage = Join-Path $root "artifacts\package\$name"
$zip = Join-Path $root "artifacts\$name.zip"
foreach ($old in $stage, $zip) { if (Test-Path $old) { Remove-Item $old -Recurse -Force } }
New-Item -ItemType Directory -Force -Path (Join-Path $stage 'licenses') | Out-Null

# exe に含まれる .NET の実行部品のライセンス。.NET Library License と、.NET が使っている作品の一覧は SDK のフォルダに、
# MIT の条文は、ビルドのときに取得した実行部品のフォルダにある。
$dotnet = Join-Path $env:ProgramFiles 'dotnet'
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$mit = Get-ChildItem (Join-Path $packages 'microsoft.netcore.app.runtime.win-x64\10.*\LICENSE.TXT') -ErrorAction SilentlyContinue |
    Sort-Object { [version]$_.Directory.Name } | Select-Object -Last 1
$documents = @(
    @((Join-Path $PSScriptRoot 'package\はじめにお読みください.txt'), 'はじめにお読みください.txt'),
    @((Join-Path $root 'LICENSE'), 'licenses\MagicTrackpadWin-LICENSE.txt'),
    @((Join-Path $root 'THIRD-PARTY-NOTICES.md'), 'licenses\THIRD-PARTY-NOTICES.txt'),
    @((Join-Path $dotnet 'LICENSE.txt'), 'licenses\dotnet-LIBRARY-LICENSE.txt'),
    @((Join-Path $dotnet 'ThirdPartyNotices.txt'), 'licenses\dotnet-ThirdPartyNotices.txt'),
    @("$mit", 'licenses\dotnet-MIT-LICENSE.txt')
)
foreach ($d in $documents) {
    if (-not $d[0] -or -not (Test-Path -LiteralPath $d[0])) { Write-Host "添える文書が見つかりません: $($d[1])" -ForegroundColor Red; exit 2 }
    # メモ帳で文字化けや行のつながりが起きないように、UTF-8（BOM 付き）と Windows の改行にそろえる。
    $text = [IO.File]::ReadAllText($d[0]) -replace "`r?`n", "`r`n"
    [IO.File]::WriteAllText((Join-Path $stage $d[1]), $text, (New-Object Text.UTF8Encoding $true))
}

Copy-Item -LiteralPath $exe -Destination $stage
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
Write-Host "完成: $zip（$([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB）" -ForegroundColor Green
Write-Host "SHA-256: $hash"
exit 0
