param([ValidateSet('A','B','C')][string]$Mode='C',[string]$Serial)
$ErrorActionPreference='Stop'
$id='com.narutovr.pico.ruleab'
$adb='D:/unity_hub/6000.3.10f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe'
$device=@()
if($Serial){$device=@('-s',$Serial)}
function Adb { & $adb @device @args; if($LASTEXITCODE){throw "ADB exit $LASTEXITCODE"} }
$pkg=Adb shell pm path $id
if(($pkg -join '') -notmatch 'package:'){throw '请先安装独立测试包'}
$dir="/sdcard/Android/data/$id/files"
$marker="$dir/pico-rule-v2.enable"
Adb shell am force-stop $id
Adb shell mkdir -p $dir
$lawMarker="$dir/pico-law-only.enable"
if($Mode -eq 'C'){ Adb shell touch $lawMarker } else { Adb shell rm -f $lawMarker }
if($Mode -eq 'B'){ Adb shell touch $marker } else { Adb shell rm -f $marker }
Adb shell am start -n "$id/com.unity3d.player.UnityPlayerGameActivity"
$expected=if($Mode -eq 'C'){'C law only 421b63efa7de'}elseif($Mode -eq 'B'){'B frozen f84ff67dff70'}else{'A current'}
$deadline=(Get-Date).AddSeconds(45)
do {
  Start-Sleep -Milliseconds 800
  $appPid=(& $adb @device shell pidof -s $id | Out-String).Trim()
  if(!$appPid){continue}
  $row=& $adb @device logcat -d "--pid=$appPid" -s Unity:I | Select-String -SimpleMatch "[PICO Seal A/B] mode=$expected" | Select -Last 1
  if($row){ $row.Line; return }
} while((Get-Date) -lt $deadline)
throw "头显未在 45 秒内回报 $expected。请戴上头显完成空间确认，然后重试。"
