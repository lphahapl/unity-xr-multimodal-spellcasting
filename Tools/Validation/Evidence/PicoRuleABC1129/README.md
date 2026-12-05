# PICO 章节游戏的三种识印规则

测试应用包名为 `com.narutovr.pico.ruleab`。安装覆盖同包名的上一版 A/B 测试应用时保留其测试存档。正式游戏、结印采集器各有独立的包名及存档目录。游戏通过原有庭院、觉醒、断衡悬道场景的玩家和技能控制器运行，照常遵守技能解锁、口令与配方。

| 模式 | 实际识印 | 启动日志 |
|---|---|---|
| A | 现行 PICO 原生规则 | `A current` |
| C | 现行规则，加上已结成的律印在同一姿势下最多 260 毫秒的续认 | `C law only 421b63efa7de` |
| B | 完整 V2，使用规印和衡印的专用变体，再加已成律印的续认 | `B frozen f84ff67dff70` |

## 佩戴测试

在 PICO 工程根目录的 PowerShell 中安装一次。后面的脚本只重启这个测试应用，读到新进程的实际模式后输出确认行。第一轮建议先测 A，再用同样的手势测 C，需要比较规、衡时再测 B。

```powershell
& 'D:/unity_hub/6000.3.10f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe' install -r 'D:/UnityProjects/NarutoVR-PICO/Builds/Pico/NarutoVR-PICO-Game-RuleABC-421b63e.apk'
./Tools/Validation/Evidence/PicoRuleABC1129/select-mode.ps1 A
```

换到 C 或 B，在同一路径运行 `./Tools/Validation/Evidence/PicoRuleABC1129/select-mode.ps1 C` 或将末尾改为 `B`。有多个设备时给安装命令加 `-s <设备序列号>`，给切换脚本加 `-Serial <设备序列号>`。

1. 各模式选同一章节、同一技能和同一站位。自然张手，结一次律印，留意第一次成印是否需要重做。保持姿势约两秒，观察是否反复提示或再次触发。
2. 自然张开双手，停一下再结印。记录张手后旧印是否解除、下一次是否正常触发。再试说口令、结律、结规的飞炎完整流程，确认每次只发一次。
3. 按已解锁的章节教学单独做规印、衡印和自然张掌、握拳、指向。分别记录印名、漏认、串印和意外施术。识印反馈和实际施术分开记录，便于识别口令或技能许可的影响。

模式是测试包持久目录下的两个空文件。两者都在时 C 优先，其次 B，都没有时启动 A。每次进入应用读取一次。切换脚本会清理另一个模式的标记并用当前 PID 核验。可以随时切回 A，进度按同一测试应用存档。

## 验收证据

`route-verification.txt` 为三个正式场景的玩家技能识印入口的关节回放。每个输入经过实际特征提取和识印入口，并与对应独立源码实现逐帧比对。脚本在编辑器中向同一入口注入 PICO 关节数据。`apk-readback.json` 和 `signature.txt` 记录成品实际包和签名。当前佩戴体验需在头显上另验。
