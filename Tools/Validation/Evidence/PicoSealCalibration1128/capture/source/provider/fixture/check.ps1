$ErrorActionPreference='Stop'
$unityData='D:/unity_hub/6000.3.10f1/Editor/Data'
$project='D:/UnityProjects/NarutoVR-PICO'
$scriptAssemblies=Join-Path $project 'Library/ScriptAssemblies'
$providerDir=Split-Path $PSScriptRoot -Parent
$engine=Join-Path $unityData 'Managed/UnityEngine'
$net=Join-Path $unityData 'NetStandard/ref/2.1.0'
$references=@((Join-Path $net 'netstandard.dll'))
foreach($name in 'CoreModule','InputLegacyModule','SubsystemsModule','XRModule'){
    $references += (Join-Path $engine "UnityEngine.$name.dll")
}
foreach($lib in 'Oculus.Interaction','Oculus.Interaction.UnityXR','Unity.XR.Hands','Unity.XR.OpenXR','Unity.Collections'){
    $references += (Join-Path $scriptAssemblies "$lib.dll")
}
$refArgs=$references | ForEach-Object { "/r:$_" }
$binary=Join-Path $PSScriptRoot 'ProviderSnapshotFixture.exe'
$csc=Join-Path $unityData 'DotNetSdkRoslyn/csc.dll'
$dotnet=Join-Path $unityData 'NetCoreRuntime/dotnet.exe'
& $dotnet $csc /noconfig /nostdlib /nologo /langversion:latest /target:exe /define:PROVIDER_SNAPSHOT_FIXTURE "/out:$binary" @refArgs (Join-Path $providerDir 'HandSnapshot.cs') (Join-Path $providerDir 'SealXRHandsSource.cs') (Join-Path $PSScriptRoot 'ProviderSnapshotFixture.cs')
if($LASTEXITCODE){throw "C# compilation failed: $LASTEXITCODE"}
$env:MONO_PATH="$scriptAssemblies;$engine;$unityData/Managed"
& (Join-Path $unityData 'MonoBleedingEdge/bin/mono-bdwgc.exe') $binary
if($LASTEXITCODE){throw "Fixture failed: $LASTEXITCODE"}
