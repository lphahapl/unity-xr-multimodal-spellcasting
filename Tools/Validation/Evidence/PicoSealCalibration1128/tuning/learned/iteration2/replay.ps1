[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('visual-bd1c36d239b7')][string]$Snapshot)

$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $src '../../../../../../..'))
$base = Join-Path $repo 'Library/SealCalibration1128/LearnedExperiment/Iteration2'
$original = Join-Path $base $Snapshot
$dest = Join-Path (Join-Path $base 'reproduced') $Snapshot
$packetPath = Join-Path $original 'submission.json'
$packetSha = (Get-Content -LiteralPath "$original/submission.sha256" -Raw).Split(' ')[0]
if ((Get-FileHash -LiteralPath $packetPath).Hash -ne $packetSha) { throw 'Packet SHA mismatch' }
$packet = Get-Content -LiteralPath $packetPath -Raw -Encoding utf8 | ConvertFrom-Json
foreach ($artifact in $packet.artifacts) {
    if ((Get-FileHash -LiteralPath (Join-Path $repo $artifact.path)).Hash -ne $artifact.sha256) {
        throw "Changed input artifact $($artifact.path)"
    }
}
$manifestPath = Join-Path $original 'visual-manifest.json'
if ((Get-FileHash -LiteralPath $manifestPath).Hash -ne 'bd1c36d239b7c0b2909f65c626eac5d9a5cc06d926d5429c5214b72c2ba7037c') {
    throw 'Wrong human review manifest'
}
$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding utf8 | ConvertFrom-Json
New-Item -Type Directory -Force $dest | Out-Null
Copy-Item -LiteralPath $manifestPath -Destination "$dest/visual-manifest.json" -Force
foreach ($shard in $manifest.shards) {
    if ([IO.Path]::GetFileName($shard.file) -ne $shard.file) { throw 'Invalid shard path' }
    Copy-Item -LiteralPath (Join-Path $original $shard.file) -Destination (Join-Path $dest $shard.file) -Force
}
$oldUtf8 = $env:PYTHONUTF8
$oldVisual = $env:PICO_LEARNED_VISUAL
$oldReplay = $env:PICO_LEARNED_REPLAY
try {
    $env:PYTHONUTF8 = '1'
    $env:PICO_LEARNED_VISUAL = $Snapshot
    $env:PICO_LEARNED_REPLAY = '1'
    python -B "$src/experiment.py" study
    if ($LASTEXITCODE) { throw 'Nested training failed' }
    foreach ($file in 'capacity.py','evaluate.py','robust.py','label_ablation.py','cases.py','export.py','intake_check.py','release.py','report.py') {
        python -B (Join-Path $src $file)
        if ($LASTEXITCODE) { throw "$file failed" }
    }
    foreach ($name in 'qa-model.json','model.json','model.onnx','splits.json','same-window.json','seed-study.json','cases.json','release-review.json','verified-fit-split.json') {
        if ((Get-FileHash "$dest/$name").Hash -ne (Get-FileHash "$original/$name").Hash) { throw "Reproduction mismatch in $name" }
    }
    Write-Host "Verified model, split, cases, seed study, ONNX, and release metrics in $dest"
} finally {
    $env:PYTHONUTF8 = $oldUtf8
    $env:PICO_LEARNED_VISUAL = $oldVisual
    $env:PICO_LEARNED_REPLAY = $oldReplay
}

