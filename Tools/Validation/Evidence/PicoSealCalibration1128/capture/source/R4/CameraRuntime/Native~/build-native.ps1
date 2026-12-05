param(
    [string]$Ndk = "D:/unity_hub/6000.3.10f1/Editor/Data/PlaybackEngines/AndroidPlayer/NDK",
    [string]$OutFile = "Plugins/Android/arm64-v8a/libpico_rgb_capture.so"
)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $compiler = "$Ndk/toolchains/llvm/prebuilt/windows-x86_64/bin/aarch64-linux-android29-clang++.cmd"
    $env:TEMP = Join-Path (Get-Location) 'Tests~'
    $env:TMP = $env:TEMP
    & $compiler '-shared' '-fPIC' '-std=c++17' '-O2' '-Wall' '-Wextra' '-Wno-missing-field-initializers' '-fvisibility=hidden' '-static-libstdc++' '-Wl,-z,max-page-size=16384' '-Wl,--no-undefined' '-INative~/include' 'Native~/pico_rgb_capture.cpp' -o $OutFile
    if ($LASTEXITCODE) { throw "Android native build failed" }
    Get-FileHash $OutFile
} finally { Pop-Location }

