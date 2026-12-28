# Pulse(Koyori の Markdown を解釈する Rust のライブラリ)を Android 向けにビルドし、
# Koyori/libs/<ABI>/ に置く。アプリのビルドは、そこにある .so を APK に同梱する。
#
# 要るもの: Rust の Android 向けターゲット(x86_64-linux-android、aarch64-linux-android)、
#           Android NDK、cargo-ndk。Pulse のチェックアウトは既定で ..\pulse を見る。
param(
    [string]$PulseDir = (Join-Path $PSScriptRoot '..\..\pulse'),
    [string]$NdkDir = $env:ANDROID_NDK_HOME
)
$ErrorActionPreference = 'Stop'

if (-not $NdkDir) {
    $ndkRoot = Join-Path $env:LOCALAPPDATA 'Android\Sdk\ndk'
    $NdkDir = (Get-ChildItem $ndkRoot -Directory | Sort-Object Name | Select-Object -Last 1).FullName
}
$env:ANDROID_NDK_HOME = $NdkDir
$out = Join-Path $PSScriptRoot '..\Koyori\libs'

Push-Location $PulseDir
try {
    cargo ndk -t x86_64 -t arm64-v8a -o $out build --release -p koyori-pulse-core --lib
    if ($LASTEXITCODE -ne 0) { throw "cargo ndk failed ($LASTEXITCODE)" }
}
finally {
    Pop-Location
}
Get-ChildItem $out -Recurse -Filter *.so | ForEach-Object { '{0,9:N0}  {1}' -f $_.Length, $_.FullName }
