# 第一章「背山面谷 · 三进白盒场景」制作与多视角验收说明 (R5)

- **目标白盒场景**：`Assets/Scene/Chapter01_ThreeJinWhitebox.unity`（独立验证场景，未修改 `Chapter01_Awakening.unity`、`Chapter01_Courtyard.unity` 及 `EditorBuildSettings.asset`）
- **Unity 生成器**：`Assets/scripts/logic/Editor/Chapter01/Chapter01ThreeJinWhiteboxBuilder.cs`（菜单：`Tools/NarutoVR/第一章/生成三进白盒场景（方案Y · 现有资源组合）`）
- **最新总动线与纵剖面图**：[ch01_threejin_circulation_diagram_v2.png](ch01_threejin_circulation_diagram_v2.png)

---

## 一、 R5 核心迭代：东侧真水系重力重构 + 东西贯通无障碍通行 + 空置 ①–⑧ 全落位

针对“东侧渡槽连续落地阻断进入东坊/预留石台”与“南低北高倒流”问题，R5 依据秦汉咸阳宫/汉长安城/琅琊台给排水遗存、晋祠“结飞梁于水上”过水石桥与山地重力自流原则完成重构：

| 分区（由南至北） | 地面高程 | 水系标高（全程重力下坡） | 东向穿渠通行方式与落位内容 |
|---|---|---|---|
| **背山源头（`Z=18`, `X=+15.8`）** | 石堡顶 `+2.65 m` | **`+4.45 → +4.13 m`** | 抬升 `GB02b` 涵洞与 `3.2 m` 混元青铜水车 `Hero_BronzeWaterwheel` 上靠山高台，保持高位水头 |
| **一进（`Z=22..62`）** | `±0.00 m` | **`+4.13 → +3.93 m`** | **7 跨高架石飞渠 `GB07`**（槽底净空 **`3.45–3.65 m`**），一进平地直穿进入 **空置 ③ 东台 A**；中轴设 **空置 ① `GB13` 垂锤杆秤台**；西厢设 **空置 ② `GB12` 考工图籍室** + 门前 `Hero_TimberTransportCart` |
| **二进（`Z=62..98`）** | `+0.90 m` | **`+3.93 → +3.83 m`** | 正对双盘与东坊（`Z=75..83`）换用 **`GB07b` 宽跨石门飞渠（`6.2 m × 2.48 m` 净空）** 直通东坊与 **空置 ⑤ 东台 B**；`Z=85.5` 设旁落分水支槽注入地面水尺沉淀池驱动 **`GB08` 青铜齿轮箱** |
| **二→三进跌水（`Z=98..100.8`）** | `+0.90 → +1.80 m` | **`+3.83 ↘ +1.74 m`** | 穿校验隔墙过水石券后，经 **三级跌水石堰** 重力跌入三进台面 |
| **三进（`Z=100.8..132.2`）** | `+1.80 m` | **`+1.74 → +1.56 m`** | 台基沿 `X=+14.4..+17.2` 真正切槽镂空嵌入 **下沉青石明渠**，并用 **2 座 `GB14` 零高差青石平桥**（`Z=104.5` / `115.0`）直跨进入 **空置 ⑦ 东观景台 C（含 `GB15` 窥管与语音触发区）**；西坪设 **空置 ⑥ 松风留白** |
| **崖端关口（`Z=143.5`）** | `+1.80 m` | 东端 `GB06` 悬瀑直落深谷 | 凌虚桥 + `GB05` 咬合山岩关门；关外北云海东偏 `+42 m, Z=238 m` 设 **空置 ⑧ 第二章百米断衡悬梁剪影** |

---

## 二、 Blender 5.2 白盒（`GB01–GB15` + `GB02b` + `GB07b`）与混元 3D 英雄资产

- **混元 3D V3.6 英雄资产（已在 Blender 5.2 减面并转绑 URP）**：
  - `Hero_BronzeWaterwheel.fbx`：v2 敞开 12 叶片，`338,578v / 500,000t` → **`2,260v / 5,000t`（-99.0%）**，含 2048×2048 PBR 贴图。
  - `Hero_TimberTransportCart.fbx`：`388,542v / 495,652t` → **`1,846v / 5,199t`（-98.95%）**，含 2048×2048 PBR 贴图。
- **Blender 结构与交互白盒**：`Assets/Art/Environment/Opening/ThreeCourtV2Greybox/` 下含 `GB01–GB15` + `GB02b` + `GB07b`（单件 `108–908 tris`，详见 `ArtSource/Environment/Opening/ThreeCourtV2Greybox/greybox_manifest.json`）。

---

## 三、 12 视角 Unity GPU 实拍验收清单（`1600×900`）

| 截图文件名 | 验证重点 |
|---|---|
| `01_topdown_plan.png` | 正交总平面（核对全院三进、西南断道、东侧水系 `X=+15.8` 与 `空置 ①–⑧`） |
| `02_birdseye_34.png` | 3/4 俯瞰背山靠峰、云海深谷、高架飞渠与三进错层关系 |
| `03_1st_jin_gate_view.png` | 一进迎庭：`空置 ① GB13`、`空置 ② 图籍室 GB12` 与门前 `Hero_TimberTransportCart` |
| `04_2nd_jin_courtyard.png` | 二进校规庭、双盘坛、高台天仪阁远望与东侧 `GB07b`/旁落齿轮组 |
| `05_3rd_jin_tianyi_canal.png` | 三进 `GB11` 两层秦汉高台榭、天仪阁、`GB05` 关门与远山群峰 |
| `06_cliff_portal_vista.png` | 凌虚桥望 `GB05` 咬山石门框住云海与远景 `空置 ⑧` 二章衡梁剪影 |
| `07_east_elevation_profile.png` | 东侧侧视纵剖：直观核验重力下坡高架飞渠、飞渠下穿与 `GB07b` 主跨空间 |
| `08_closeup_hero_waterwheel.png` | 靠山 `+2.65 m` 高台水石堡、`GB02b` 涵洞与 `3.2 m` 敞开叶片青铜水车近景 |
| `09_closeup_hero_timber_cart.png` | 西南接料坪 `Hero_TimberTransportCart` 运木重车近景 |
| `10_closeup_workshop_hoist_gear.png` | 北坊门前 `GB04` 静态木铜吊架与 `CanJiOu` 展示 |
| `11_2ndjin_aqueduct_east_passage.png` | **玩家视高穿 `GB07b`（`6.2 m × 2.48 m`）大跨直通东坊/东台 B 与旁落水柱沉淀池** |
| `12_3rdjin_canal_flat_bridge_and_vista.png` | **三进下沉明渠、双座 `GB14` 零高差平桥与 `空置 ⑦` 东观景台 C + `Hero_BronzeSightingScope` 窥管** |
| `13_closeup_hero_plumb_plinth.png` | **R6 新增：一进核心 `Hero_PlumbScalePlinth`（混元 V3.6 8,500t 减面，定界铜徽+悬锤架+杆秤砝码）近景** |
| `14_closeup_hero_lectern_book.png` | **R6 新增：西图籍室模块化可翻页经案（`Hero_LecternStand` + `Hero_BookCoverSpine` + 变厚左右书页叠层 + `BookPage_SingleLeaf` 形态键弓起宣纸翻页）近景** |
| `15_closeup_transparent_canal_weir.png` | **R6 新增：二→三进 `GB18` 三级跌水石堰与 `GB16` 下沉明渠绑定 `庭院碧水.mat` 透明流水（透底见渠底石条）近景** |
| `16_closeup_2ndjin_puzzle_altar.png` | **R7 新增：二进中庭两级规矩礼坛（`A1_Bench` 承双盘 + `A1_Plinth` 承 `A1_Box` + `A1_Stele` + 嵌铜规矩框）** |
| `17_closeup_east_workshop_bench.png` | **R7 新增：二进东坊实木工作案承托 `EastGaugeCase`（标准度量匣）与后墙挂装 `GraduatedRuleRack`** |
| `18_cliff_mountains_grounded.png` | **R7 新增：三进凌虚关外群峰（`SaddlePeaks` / `GraniteSpire` / `MountainPolish`）底座落地深谷与 `Empty8` 避让全景** |

---

## 四、 R6 精细化迭代：重点道具 Hero 化、模块化可翻页《考工图录》与透明碧水重构

- **解耦可翻页古书体系**：
  - 书台与书脊封面外壳拆分为独立可复用资产 `Hero_LecternStand.fbx`（2,124t）与 `Hero_BookCoverSpine.fbx`（984t），配 `2048×2048` PBR 贴图；
  - 单独建模 `BookPage_SingleLeaf.fbx`（546v / 1,088t，携带 `Basis / CurlMid / CornerLift` 形态键）与 `BookPage_StackBlock_Left/Right.fbx`（各 234v / 464t，侧面纸叠边纹密度随左右厚度联动），配合定制 `Assets/Shaders/KaogongPaper.shader`（宣纸纤维法线 + 背光半透明透光 + 书脊暗角）与 `Assets/scripts/logic/Interaction/InteractiveTurnableBook.cs` 实现运行期/编辑器动态翻页与左右书叠物理厚薄变化。
- **重点道具 Hero 升级**：
  - **混元 3D V3.6（免费 `.glb` 导出 + Blender 5.2 减面）**：`Hero_PlumbScalePlinth.fbx`（`499,518t -> 8,500t`，2048 PBR）；另有 `Hero_LecternCombined.glb` 存档于 `ArtSource/.../ThreeCourtV2HeroRaw/` 供参照。
  - **Blender 5.2 精修雕刻 PBR 回退**：`Hero_BronzeSightingScope.fbx`（1,612t）与 `Hero_RationsRewardChest.fbx`（1,776t）（说明：Tripo AI `Lv.0` 免费账号在测试 `4k GLB`、`2k GLB` 及 `2k OBJ` 时均拦截弹窗“升级解锁多格式导出”，遵守合规边界未绕过付费墙；已生成的窥管草模仍保存在用户 Tripo 工作台，实机采用 Blender 雕刻 PBR 资产无缝顶替）。
- **水渠精细化与透明水流**：精修 `GB07`（516t）、`GB07b`（768t）、`GB14`（312t），新增 `GB16_SunkenCanalModule`（132t）、`GB17_SideDropSpoutAndBasin`（204t）、`GB18_CascadeWeir3Tier`（108t）；全面改绑 `Assets/Art/Environment/Opening/CourtLayout/庭院碧水.mat`（`NarutoVR/Canal Flow`，`_OpenChannel = 1`），使用带 `UV1(width, air, turbulence, dist)` 的连续细分透明水带并持久化至 `WaterMeshes/*.asset`。

---

## 五、 R7 白盒结构与接地精修（响应编辑器检视反馈）

1. **残机偶上展示吊架（`GB04` + `CanJiOu`）**：在 Blender 5.2 移除原 `GB04` 内部躺姿假人占位块并加宽龙门吊架至内净宽 `2.98 m`（容纳 `CanJiOu` `2.343 m` 臂展）、增设 `0.34 m` 阶梯展示台座及肩部青铜平衡吊担；场景中将 `静态重工展示残机偶_CanJiOu` 移入架台中心 `(0, 0.34, 0)` 并改设为端正朝南 `(0, 180°, 0)`。
2. **二进双盘校规坛去散乱重构**：由裸平大板改建为两级规矩石坛（`5.8×4.8 m` 青石下座 + 南向踏步 + `4.6×3.6 m` 嵌铜规矩框上台 + 四隅石灯），并依 `Chapter01_Courtyard.unity` 原组合关系将 `A1_Bench` 设为居中主案承托 `A1_Bed/Outer/Inner`、`A1_Plinth` 移至右侧承托 `A1_Box/Lid`、`A1_Stele` 置于左侧 `14°` 微斜面向玩家。
3. **三坊挂墙板归位与悬空桌面道具配案**：在三坊分别新增 `BuildTimberWorkbench`（高 `0.832 m` 带连枨铜角实木案台）托起悬空的 `WestViseAndInk`（西坊）、`EastGaugeCase`（东坊标准度量匣）与 `AssemblyPartsCase`（北坊装配零件箱）；将 `PlumbSquareBoard`（悬锤方矩板）与 `GraduatedRuleRack`（刻度规尺架）正式挂装到东西坊后檐实墙内面；`PartsCabinet` 落地并错开 `SearchContainer_North_ToolChest`。
4. **群峰与深崖彻底接地、解除 `Empty8` 穿插**：全部 `SaddlePeaks`、`GraniteSpire`、`MountainPolish` 与 `Empty8` 山峰底座下延/沉入 `-32..-34 m`（扎进 `-33 m` `FarValleyFloor` 与 `ValleyLandscape` 下方）并放大 Y 缩放维持天际线，深崖基座下延至 `-34 m`，将 `Empty8` 悬梁移至 `X=+54, Z=246` 避让 `GraniteSpire_NNE`。
5. **GPU 批处理重建与 18 视角验收**：已完成 `Chapter01_ThreeJinWhitebox.unity`（SHA-256 `47537F9689F58CE295786276232CA084EA42E2AD799D022D002F6D9094C9585A`）批处理重建与 `Shader Verification (PASS)`（`renderers=1330, slots=1453, nullMaterials=0, Hidden/InternalErrorShader=0, Standard=0`），并经实拍图 `02`、`04`、`06`、`10`、`16`、`17`、`18` 逐张核验确认全部 5 项调整均显示正常。
