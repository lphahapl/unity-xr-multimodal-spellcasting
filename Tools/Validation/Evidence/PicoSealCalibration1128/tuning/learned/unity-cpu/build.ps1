[CmdletBinding()]
param([string]$UnityData = 'D:/unity_hub/6000.3.10f1/Editor/Data',
      [switch]$Check)
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $src '../../../../../../..'))
$out = Join-Path $repo 'Library/SealCalibration1128/LearnedExperiment/UnityCpu'
$assemblies = Join-Path $repo 'Library/ScriptAssemblies'
$unity = Join-Path $UnityData 'Managed/UnityEngine'
$core = Join-Path $unity 'UnityEngine.CoreModule.dll'
$mono = Join-Path $UnityData 'MonoBleedingEdge/bin/mono.exe'
$profile = Join-Path $UnityData 'MonoBleedingEdge/lib/mono/4.5'
$compiler = Join-Path $profile 'csc.exe'
$facade = Join-Path $profile 'Facades/netstandard.dll'
$dll = Join-Path $out 'NarutoVR.LearnedCandidate.dll'
$exe = Join-Path $out 'Verify.exe'
$weights = Join-Path $out 'FrozenSealWeights.bin'
$pin = '8dd94c32c2f71db3d5e6d1a46581192599b430f82e92cb5bd029e70044a1f3a1'
$env:PYTHONUTF8 = '1'
python -B (Join-Path $src 'pack.py')
if ($LASTEXITCODE) { throw 'Model pin/pack failed' }
$priorMonoPath = $env:MONO_PATH
try {
    & $mono $compiler /nologo /optimize+ /deterministic+ /target:library "/out:$dll" "/reference:$facade" "/reference:$core" "/resource:$weights,FrozenSealWeights" (Join-Path $src 'SealCpu.cs')
    if ($LASTEXITCODE) { throw 'Unity profile compilation failed' }
    & $mono $compiler /nologo /optimize+ /deterministic+ /target:exe "/out:$exe" "/reference:$facade" "/reference:$dll" "/reference:$core" "/reference:$assemblies/NarutoVR.Game.Runtime.dll" (Join-Path $src 'Verify.cs') (Join-Path $src 'ProjectAdapter.cs')
    if ($LASTEXITCODE) { throw 'Project adapter compilation failed' }
    if ($Check) {
        $vectors = Join-Path $out 'private-vectors.bin'
        python -B (Join-Path $src 'vectors.py')
        if ($LASTEXITCODE) { throw 'Python/ONNX vector generation failed' }
        $env:MONO_PATH = "$assemblies;$unity;$profile/Facades"
        & $mono $exe $vectors | Tee-Object -FilePath (Join-Path $out 'last-run.txt')
        if ($LASTEXITCODE) { throw 'C# parity/cost check failed' }
        python -B (Join-Path $src '../freeze.py') verify --expected $pin
        if ($LASTEXITCODE) { throw 'Post-run freeze verification failed' }
    }
} finally {
    $env:MONO_PATH = $priorMonoPath
}
Write-Host $dll
