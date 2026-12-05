[CmdletBinding()]
param(
    [string]$UnityData = 'D:/unity_hub/6000.3.10f1/Editor/Data'
)
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$repo = 'D:\UnityProjects\NarutoVR-PICO'
$out = Join-Path $repo 'Library\SealCalibration1128\LearnedV3\UnityCpu'
New-Item -ItemType Directory -Force -Path $out | Out-Null

$unity = Join-Path $UnityData 'Managed\UnityEngine'
$core = Join-Path $unity 'UnityEngine.CoreModule.dll'
$mono = Join-Path $UnityData 'MonoBleedingEdge\bin\mono.exe'
$profile = Join-Path $UnityData 'MonoBleedingEdge\lib\mono\4.5'
$compiler = Join-Path $profile 'csc.exe'
$facade = Join-Path $profile 'Facades\netstandard.dll'

$weights = Join-Path $src 'FrozenGruV3Weights.bin'
$dll = Join-Path $out 'NarutoVR.SealGruV3.dll'
$dllCopy = Join-Path $src 'NarutoVR.SealGruV3.dll'
$exe = Join-Path $out 'VerifyGruV3.exe'
$vectors = Join-Path $out 'gru-v3-vectors.bin'
$log = Join-Path $out 'verify-gru-v3.log'

$env:PYTHONUTF8 = '1'
python -B (Join-Path $src 'pack_gru_v3.py')
if ($LASTEXITCODE) { throw 'pack_gru_v3.py failed' }

$priorMonoPath = $env:MONO_PATH
try {
    & $mono $compiler /nologo /optimize+ /deterministic+ /target:library "/out:$dll" "/reference:$facade" "/reference:$core" "/resource:$weights,FrozenGruV3Weights" (Join-Path $src 'SealGruV3.cs') (Join-Path $src 'HoldRescueV3Adapter.cs')
    if ($LASTEXITCODE) { throw 'NarutoVR.SealGruV3.dll compilation failed' }
    Copy-Item -Force $dll $dllCopy

    & $mono $compiler /nologo /optimize+ /deterministic+ /target:exe "/out:$exe" "/reference:$facade" "/reference:$core" "/reference:$dll" (Join-Path $src 'VerifyGruV3.cs')
    if ($LASTEXITCODE) { throw 'VerifyGruV3.exe compilation failed' }

    python -B (Join-Path $src 'gen_vectors_gru_v3.py')
    if ($LASTEXITCODE) { throw 'gen_vectors_gru_v3.py failed' }

    $env:MONO_PATH = "$out;$unity;$profile\Facades"
    & $mono $exe $vectors | Tee-Object -FilePath $log
    if ($LASTEXITCODE) { throw 'VerifyGruV3.exe parity check failed' }
} finally {
    $env:MONO_PATH = $priorMonoPath
}
Write-Host "Built & Verified: $dll"
