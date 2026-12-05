param(
    [string]$UnityData = "D:/unity_hub/6000.3.10f1/Editor/Data",
    [string]$UnityProject = "D:/UnityProjects/NarutoVR-PICO"
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $env:TEMP = $PSScriptRoot
    $env:TMP = $PSScriptRoot
    $refs = @(
        "$UnityData/MonoBleedingEdge/lib/mono/4.8-api/mscorlib.dll",
        "$UnityData/MonoBleedingEdge/lib/mono/4.8-api/Facades/netstandard.dll",
        "$UnityData/MonoBleedingEdge/lib/mono/4.8-api/System.dll",
        "$UnityData/Managed/UnityEngine/UnityEngine.CoreModule.dll",
        "$UnityData/Managed/UnityEngine/UnityEngine.AndroidJNIModule.dll",
        "$UnityProject/Library/ScriptAssemblies/Unity.XR.OpenXR.dll"
    )
    $editor = @("$UnityProject/Library/ScriptAssemblies/Unity.XR.OpenXR.Editor.dll","$UnityData/Managed/UnityEngine/UnityEditor.CoreModule.dll")
    foreach ($build in 'Android','Editor') {
        $arguments = @('/nologo','/target:library','/nostdlib+','/langversion:latest',"/out:$build.dll")
        $arguments += $refs | ForEach-Object { "/reference:$_" }
        if ($build -eq 'Editor') {
            $arguments += $editor | ForEach-Object { "/reference:$_" }
            $arguments += '/define:UNITY_ANDROID;UNITY_EDITOR'
        } else { $arguments += '/define:UNITY_ANDROID' }
        & "$UnityData/NetCoreRuntime/dotnet.exe" "$UnityData/DotNetSdkRoslyn/csc.dll" @arguments '../PicoRgbFeature.cs'
        if ($LASTEXITCODE) { throw "$build compile failed" }
        Write-Output "PASS $build managed feature compile (Unity OpenXR assemblies)"
    }
    & "$UnityData/NetCoreRuntime/dotnet.exe" "$UnityData/DotNetSdkRoslyn/csc.dll" '/nologo' '/target:exe' '/platform:x64' '/nostdlib+' "/reference:$($refs[0])" '/out:check-layout.exe' 'check-layout.cs'
    if ($LASTEXITCODE) { throw "layout test compile failed" }
    & "$UnityData/NetCoreRuntime/dotnet.exe" exec --runtimeconfig "$UnityData/DotNetSdkRoslyn/csc.runtimeconfig.json" './check-layout.exe' "$UnityProject/Library/ScriptAssemblies" "$UnityData/Managed/UnityEngine" "$UnityData/Managed"
    if ($LASTEXITCODE) { throw "managed ABI field offsets failed" }
} finally { Pop-Location }

