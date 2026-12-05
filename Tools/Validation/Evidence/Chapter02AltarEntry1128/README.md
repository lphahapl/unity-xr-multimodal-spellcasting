# PICO 二章断桥至祭坛首次接敌

正式场景为 `Assets/Scene/Chapter02_SuspendedPath.unity`，写入后 SHA-256 为 `9fd0ffa6e6dfdf49fcbf7fdbe837ad2b5e6378698a8ee3adcb9549380700f71f`。触发范围北边界是世界坐标 z = 49.950 m，走面 y = 80 m。对岸残桥到 z = 50.000 m，脚底进入祭坛平台内 0.05 m 才切战斗。后沿仍在 z = 22.000 m。三处原出生点保持。修桥阶段完成是入场条件。 主编辑器在 Edit 状态安装并重新导入正式场景文件，导入后再次核对 SHA-256。

## 同路线 Unity Play 数据

| 导航方式 | 修前首次进入 z（m） | 修后首次进入 z（m） |
| --- | ---: | ---: |
| 指向步行 | 40.995 | 49.943 |
| 选点自动行走 | 40.985 | 49.948 |
| 选点传送 | 40.800 | 49.800 |

测试使用正式场景、地址化守敌和实际移动输入。旧档分支在隔离私有存档中写入已完成的画桥阶段，再由正式恢复逻辑重建走面。脚底经过符桥中央 z = 55、对岸残桥 z = 52，均未进入遭遇。修桥前的跨岸请求受到现行物理通道约束。[修前 Play](before-play.txt) · [修后 Play](after-play.txt) · [序列化几何对照](serialized-geometry.json)

已有预览租约会在脚底进区后允许索敌、受击和追击。近战和远程守机在入场时收到正式玩家目标，背石工奴保持搬运与受击撤离。测试中第一个实际攻击通过原距离及视线检查。

```text
ATTACK ZhiHuoCanJi_Enemy(Clone) distance=14.98/15.00 elapsed=4.647s legal=True
```

清场后离开再进入，仍处于探索。读取同一实际检查点后无需重新战斗。A 篮留在上站时，示例落石处恢复一块仍需牵引入槽的镇石。头显佩戴与现场画符动作待测。

Unity 6000.3.10f1，Android 目标的桌面隔离 Play。将[复验脚本](Chapter02AltarEntryPlayChecks.cs)放到验证副本的 Editor 程序集，以 `-batchmode -force-d3d11 -buildTarget Android -executeMethod NarutoVR.SealCombat.Editor.Chapter02AltarEntryPlayChecks.Run` 启动。旧版使用环境变量 `CH02_ALTAR_BASELINE=1`。两轮均使用随机私档。[正式变更前后哈希](formal-inputs.json)
