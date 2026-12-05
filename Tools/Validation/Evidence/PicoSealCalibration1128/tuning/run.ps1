param([string]$Plan='offline.json',[switch]$Quest)
$ErrorActionPreference='Stop'
$repo=(Resolve-Path (Join-Path $PSScriptRoot '../../../../..')).Path
$project=Join-Path $repo 'Library/SealCalibration1128/TuningProject'
$method='Compare.Run'
if($Quest){$project=Join-Path $repo 'Library/SealCalibration1128/QuestReferenceProject';$method='QuestReference.Run'}
$planPath=(Resolve-Path (Join-Path $PSScriptRoot $Plan)).Path
if (-not $planPath.StartsWith($PSScriptRoot,[StringComparison]::OrdinalIgnoreCase)) { throw 'Plan outside tuning evidence' }
$manifest=Get-Content -Raw -LiteralPath (Join-Path $project 'Packages/manifest.json') | ConvertFrom-Json
if (@($manifest.dependencies.PSObject.Properties).Count -ne 0) { throw 'Unexpected Unity package in isolated replay' }
$planStem=[IO.Path]::GetFileNameWithoutExtension($planPath)
if ($planStem -in @('native-development','native-holdout')) {
    & python -B (Join-Path $PSScriptRoot 'native.py') verify-plan --plan $planStem
    if ($LASTEXITCODE -ne 0) {throw 'Native evidence validation failed'}
}
$env:PICO_COMPARE_PLAN=$planPath
$log=[IO.Path]::ChangeExtension($planPath,'unity.log')
if($Quest){$log=Join-Path $PSScriptRoot 'quest-reference.unity.log'}
& 'D:/unity_hub/6000.3.10f1/Editor/Unity.exe' -batchmode -nographics -noUpm -buildTarget StandaloneWindows64 -job-worker-count 2 -projectPath $project -executeMethod $method -logFile $log | Out-Null
if ($LASTEXITCODE -ne 0) {throw "Unity exit $LASTEXITCODE, see $log"}
if (-not (Select-String -LiteralPath $log -SimpleMatch 'XR displays running=0')) {throw 'Missing runtime completion'}

