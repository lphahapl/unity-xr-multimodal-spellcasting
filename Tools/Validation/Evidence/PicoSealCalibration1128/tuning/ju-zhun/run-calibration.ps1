param([switch]$Verify)
$ErrorActionPreference='Stop'
$dir=$PSScriptRoot
$repo=(Resolve-Path "$dir/../../../../../..").Path
$project="$repo/Library/SealCalibration1128/TuningProject"
if(!(Test-Path "$project/Assets/Runtime/SealRecognizer.cs")){throw "Isolated project required: $project"}
Copy-Item "$dir/Drafts.cs" "$project/Assets/Editor/Drafts.cs"
Copy-Item "$dir/Calibrate.cs" "$project/Assets/Editor/Calibrate.cs"
$env:PICO_DRAFT_PLAN="$dir/cal-inputs.json"
$method=if($Verify){'Verify'}else{'Run'}
& 'D:/unity_hub/6000.3.10f1/Editor/Unity.exe' -batchmode -nographics -noUpm -buildTarget StandaloneWindows64 -job-worker-count 2 -projectPath $project -executeMethod "Calibrate.$method" -logFile "$dir/cal-$method.log" | Out-Null
exit $LASTEXITCODE
