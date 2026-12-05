# 考工律度 · 地编地形美化、世界观地貌与美术风格指南

> **用途**：面向地形与关卡场景美术（地编）的开工依据，统一世界观地貌边界、先秦考工风格、材质光照基线、三进白盒空间红线与 PICO / Quest 性能约束。  
> **人类速读版**：[地编简明 Word 版（图文直读）](../美术需求/考工律度_地编地形美化与风格简明指南.docx)  
> **适用仓库**：PICO 优先仓（`D:\UnityProjects\NarutoVR-PICO`，依据 `PICO-FIRST-SCOPE-20261203-REQ`）。  
> **编写日期**：`2026-12-03`

---

## 一、世界观速览与「界内稳 / 界外乱」地貌铁律

### 1.1 世界本质：停摆失度的机械天钟

依据 [世界观白皮书](../world/考工律度_世界观设定白皮书.md)（V1.6）与 [世界观设定](../world/KAO_GONG_LU_DU_WORLD_SETTING_ZH.md)：

- **天地本源**：宇宙并非修仙灵气或神魔幻境，而是上古天工先圣铸造的精密机械天钟——**「玄机玉衡天钟」**，依靠**度、量、衡、规、矩、准、绳**七大正度锚定空间尺度、重力、水流与光学直行。
- **大脱扣之厄**：三千年前「天轴脱榫，机簧崩裂」引发大脱扣，导致重力失衡、水火逆理、空间折皱、古机偶失控狂暴。
- **主角与遗址属性**：玩家扮演**沈商**（血肉凡人**勘律使**），左臂佩戴**准望匣**。游戏中的庭院与遗构属于天工司前人以**定界铜基石**强行锚定的「**亚稳定工坊区**」，职责是以工匠尺规与水利构造重立物理秩序。

### 1.2 地编核心分区铁律：界内稳、界外乱

| 分区 | 适用位置 | 物理与地形制作铁律 |
|---|---|---|
| **界内（亚稳定工坊区）** | 序幕主坊、一进外庭、二进校规中庭、三进天仪台与东侧水系、可通行步道与工坊区 | **物理绝对正常**。水必须顺坡重力下流；路面、踏步、斜坡必须平稳连续；柱脚、石坛基座、桥墩、护坡与树根必须扎实落地。**严禁用普通房屋、石阶、岩石或陈设悬空来充当世界观。** |
| **界外（失度对照区）** | 三进西/北院墙外「界外失稳参照区」、三进西侧崖边 `Empty6` 留白、第二章崖外深渊、局部明确标定的断道遗迹 | 仅在院墙与崖栏之外的界外区克制布置**脱榫悬梁、静悬巨岩、崩断栈道**，与界内垂直的铅垂、顺流明渠形成可量测对照（“界内铅垂正 / 界外重梁脱榫”）。禁止用满天乱飘小碎石堆砌廉价奇观。 |

---

## 二、美术风格、材质色板与光照大气基线

### 2.1 时代气质与审美红线

- **时代定位**：春秋战国至秦汉早期的天工司**山间考工官署与水利校器遗构**（参考凤雏村、秦雍城、战国高台榭与先秦青铜器重器气质）。
- **核心构成材料**：**青灰岩承重台基** + **直坡硬山瓦木屋盖与烟熏粗榆木直梁** + **哑光老青铜包角与机械件** + **汉白冷玉/白石嵌尺刻度** + **青绿苔砾与北方山松**。
- **严格禁止（风格红线）**：
  1. 禁止明清古镇粉墙黛瓦、大翘角飞檐与繁复雕梁画栋；
  2. 禁止日式枯山水、朱红鸟居或庙亭造型；
  3. 禁止修仙霓虹发光、满屏体积光雾/能量罩或高饱和幻想植被；
  4. 禁止湿亮反光塑料感岩石、全山同频机械横条纹或高饱和嫩绿草坪。

### 2.2 材质与色板实参基线

- **地形主着色器（[ExteriorTerrain.shader](../../Assets/Shaders/ExteriorTerrain.shader)）默认参数**：
  - 岩石底色 `_RockTint = (0.63, 0.68, 0.70, 1)`（冷青灰岩层）
  - 缓坡苔色 `_MossTint = (0.36, 0.43, 0.30, 1)`（低饱和灰绿苔地）
  - 纹理周期 `_TextureMetres = 3`，大尺度色块 `_MacroMetres = 16`，苔色覆盖 `_MossAmount = 0.6`，大面明暗差 `_MacroContrast = 0.28`
- **地表纹理规范**：沿用 **M01 层岩**（冷青灰断续裂隙）与 **M02 苔砾**（灰绿苔地碎砾）思路，Android 侧 1K `ASTC 6×6` + mipmap，地形主体靠底色、斜投影 UV 与顶点级明暗拉出山体体块，不叠多套重法线。
- **现行共用材质目录（[Assets/Materials/Chapter01](../../Assets/Materials/Chapter01)）**：
  - 石作与地面：`CourtyardStone.mat`、`WorkshopPaving.mat`、`WorkshopStoneWall.mat`、`青灰石.mat`、`石渠暗壁.mat`、`远山石青.mat`、`石灰墙.mat`、`WorkshopLimeInlay.mat`、`FoundationStone.mat`（[位于 MountainPolish](../../Assets/Art/Environment/Opening/MountainPolish/FoundationStone.mat)）
  - 木作、铜件、草土与水：`烟熏榆木.mat`、`WorkshopGateTimber.mat`、`旧铜.mat`、[草甸表土.mat](../../Assets/Art/Environment/Opening/CourtLayout/草甸表土.mat)、[庭院碧水.mat](../../Assets/Art/Environment/Opening/CourtLayout/庭院碧水.mat)（Shader 为 [CanalFlow.shader](../../Assets/Shaders/CanalFlow.shader)）
- **交互语义保留色约束**：
  - **朱砂红**：仅用于锁止扣、危险攻击预警与核心引导机关标记；
  - **青玉绿**：仅用于已校准的机关完成点或准望匣共振提示；
  - 自然地形、花草、岩壁与水体不得大面积使用高纯红/亮青发光抢走交互辨识度。

### 2.3 光照、天空与雾效基线

取自 [Chapter01ThreeJinWhiteboxBuilder.cs](../../Assets/scripts/logic/Editor/Chapter01/Chapter01ThreeJinWhiteboxBuilder.cs) 的 `ApplyChapter1Atmosphere`（与正式首章 [外景指南](CHAPTER01_EXTERIOR_VISUALS_ZH.md) 及 [青灰薄云天空](THIN_CLOUD_SKY_ZH.md) 保持同一青灰清冷晨曦色调）：

| 项目 | 三进白盒当前实参 | 正式首章基线 / 说明 |
|---|---|---|
| **天空材质** | [MountainCloudSky.mat](../../Assets/Art/Environment/Opening/CourtAtmosphere/MountainCloudSky.mat) | 正式 `Chapter01_Awakening` / `Courtyard` 使用动态 [青灰薄云.mat](../../Assets/Art/Environment/Opening/Skybox/青灰薄云.mat) |
| **线性雾（`Linear`）** | `fogColor = (0.69, 0.79, 0.86, 1)`，范围 `63–245 m` | 原外景为 `45–185 m`；三进纵深拉大后扩至 `63–245 m` |
| **三向环境光（`Trilight`）** | 天顶 `(0.76, 0.83, 0.91)` · 赤道 `(0.55, 0.59, 0.62)` · 地面 `(0.36, 0.355, 0.33)`，强度 `0.8` | 严禁为了夜景氛围把环境压成死黑 |
| **主方向光（太阳）** | 颜色 `(1.0, 0.938, 0.818)`，强度 `1.32`，硬阴影强度 `0.7`，角度 `Quaternion(0.31562063, -0.30689406, 0.10867689, 0.89128506)` | 原外景强度 `1.2`，`Mobile_RPAsset` 单级 1024 阴影距离 `50 m` |

---

## 三、地形空间结构、坐标与不可破坏红线

### 3.1 第一章「背山面谷 · 三进官署」空间骨架（`Chapter01_ThreeJinWhitebox`）

详情配合 [三进白盒验收说明](../visuals/20261202_ch01_threejin_whitebox/README.md) 查阅，整体由南向北呈三阶抬升：

- **背山收口（$Z < -3.7\text{ m}$）**：南侧靠山 `GB01` 阶梯挡土墙（$Z=-7.5$）及西南/东南护山墙、`SaddlePeaks_S/SW/SE`、`GraniteSpire_S` 形成靠山环抱。
- **Zone 0 · 序幕主坊（$Z=-4\sim 34\text{ m},\ Y=0\text{ m},\ X=-12\sim +12\text{ m}$）**：室内苏醒与试炼空间，北外门出至迎庭石坪（$Z=34\sim 39$）。
- **一进外庭（$Z=34\sim 61.8\text{ m},\ Y=0\text{ m},\ X=-36\sim +36\text{ m}$）**：中轴 `Empty1` 垂锤杆秤台（$X=0, Z=40.5$）、西侧 `Empty2` 考工图籍室（$X=-24, Z=48$）、东侧 `Empty3` 近战台 A（$X=+26.5, Z=48$）；北侧经二进仪门、$9.09^\circ$ `GB03` 石阶及双侧 $7.9^\circ$ 无障碍坡道升入二进。
- **二进校规中庭（$Z=62\sim 97.8\text{ m},\ Y=+0.90\text{ m},\ X=-39\sim +39\text{ m}$）**：中轴双盘校规坛（$X=0, Z=79$）、西/西北/东三座校器坊（`Empty4`）、东北 `Empty5` 远程台 B（$X=+27, Z=93.4$）；北侧经校验闸、`GB03` 石阶及双侧 $7.9^\circ$ 缓坡升入三进。
- **三进高台与崖端（$Z=98\sim 149\text{ m},\ Y=+1.80\text{ m},\ X=-35\sim +35\text{ m}$）**：中轴 `GB11` 两层高台天仪阁（$X=0, Z=115$，阁基 $+3.36\text{ m}$）、西侧 `Empty6` 松风留白与悬石（$X=-24, Z=115$）、东侧 `Empty7` 观景台 C + 折光铜鉴台（$X=+26, Z=115$），向北经凌虚悬石桥（$Z=135.48$）过 `GB05` 崖端关门（$Z=143.5$）抵达崖台边缘（$Z=144.02$）。
- **北谷远景（$Z > 150\text{ m}$）**：深谷云海（$Y\approx -20.5\sim -22.5\text{ m}$）及东北悬峰上的**第二章百米断衡悬梁剪影 `Empty8`**（$X=+54, Y=-34, Z=246$）。

### 3.2 四大地形雕刻硬性红线（绝对不可破坏）

1. **东侧重力自流真水系通道（$X=+15.8\text{ m}$ 全线）**
   - 源头高台涵洞进水 $+4.45\text{ m}$（$X=+15.8, Z=11.2\sim 18.0$，坐实于东水轮山肩基岩上）→ 一进 `GB07` 高架飞渠（**桥底穿行净高 $3.45\sim 3.65\text{ m}$，地面保持平直穿入东台 A**）→ 二进 `GB07b` 宽跨石门（$Z=75\sim 83$，**净宽 $6.2\text{ m} \times$ 净高 $2.48\text{ m}$，直通东廊与东坊**）及 $Z=85.5$ 旁落水柱/沉淀池 → `GB18` 三级跌水（$Z=98\sim 101.2$，$+3.91\rightarrow +1.72\text{ m}$）→ 三进切槽镂空下沉明渠（$X=+14.4\sim +17.2$，底槽顶 $+1.22\text{ m}$，架设两座 $Z=104.5$ / $115.0$ 零高差 `GB14` 平桥）→ `GB06` 崖口悬瀑落谷。
   - **禁止**：抬高地面遮埋飞渠柱脚、堵死 `GB07` / `GB07b` 东西穿行净空，或用高程地形填平三进 $X=+14.4\sim +17.2$ 的明渠槽口。
2. **VR 步行坡度、通行净宽与视线走廊红线**
   - 玩家可行坡道须保持 **$\le 7.9^\circ$**（VR 舒适上限 $\le 12^\circ$）；主通路净宽 $\ge 2.4\text{ m}$，支路 $\ge 2.1\text{ m}$，机关台前净空 $\ge 2.5\text{ m}$。
   - 不得用地形起伏或岩石遮挡 `Empty1`–`Empty7` 操作点、三进 `GB11` 西侧 $7.9^\circ$ 上台缓坡，以及东观景台 C `OpticalVistaController` 的**「全院全景 / 天仪高阁 / 二章断衡」高空视廊**。
3. **群峰与深崖彻底接地（零穿帮 / 零露底）**
   - 三进主体深崖基座与序幕山脊基座均下延至 $Y=-34\text{ m}$；现行远山 `SaddlePeaks` / `GraniteSpire` 底座沉在 $Y=-32\sim -34\text{ m}$（穿过 `-33 m` 谷底）。地形雕刻或替换连续山谷网格后，须从**崖边俯视、谷底仰视、3/4 鸟瞰**检查山脚接缝与水系背靠山体是否有透天底缝；同时注意避让远北尖峰 `GraniteSpire_NNE`（$X=+10, Z=256$）与 `Empty8`（$X=+54, Z=246$）之间连线视野。
4. **西南塌断旧道保留断路叙事（$X=-32, Z=6\sim 12$）**
   - `GB09` 塌断栈道、滚石与微倾弃置运木车是「大脱扣」断供叙事的一部分，美化山坡时应顺势融合崩塌岩屑，**不要修整成可供玩家通行的完好盘山大路**。

### 3.3 第二章《断衡悬道》地形衔接要点

若涉及第二章（[美术场景搭建](../architecture/第二章_断衡悬道/05_美术场景搭建.md) 与 [山地实测与侵蚀方案](../research/CHAPTER02_MOUNTAIN_TERRAIN_20261123_ZH.md)）：

- 地形基底源自 **Copernicus GLO-30（虎跳峡区域 `N27E100` / `N27E099`）+ 浅水轻量水力侵蚀**。
- 采用**三层地形架构**：① **近景三维地形 / 崖壁饰面网格**（严格让出 $+80 / 0 / -80\text{ m}$ 三标高平台、$120\text{ m}$ 衡梁与双吊篮扫掠空间、断桥修复后 $\ge 3.0\text{ m}$ 桥面净宽及 $-80\text{ m}$ 谷底落点）；② **中景降采样连续山体**（提供 $+80\leftrightarrow -80\text{ m}$ 垂直运动视差，关掉不必要的投影）；③ **最远天际线烘入 360° 全景天空盒**（统一晨曦雾色与方位）。

---

## 四、Shader、植被风动与 PICO / Quest 性能规范

### 4.1 渲染基线与帧预算

- **引擎与管线**：Unity `6000.3.10f1` + URP `17.3.0`，移动端配置见 [Mobile_RPAsset.asset](../../Assets/Settings/Mobile_RPAsset.asset)（Forward、4× MSAA、HDR 关闭、`renderScale = 0.8`、单级 1024 主阴影 / `50 m`）。
- **项目帧率目标**：**72 Hz（单帧预算 13.89 ms）**；若测 90 Hz 则为 11.11 ms。一切真机表现以 PICO / Quest 双目实测为准，PC 编辑器截图或离线统计不等于达标。

### 4.2 地形、岩石与植被 Shader 策略

1. **地形优先走 [ExteriorTerrain.shader](../../Assets/Shaders/ExteriorTerrain.shader)**：单不透明 Forward Pass、单次纹理采样、斜投影 UV（防止陡坡拉花）+ 顶点级巨型冷暖苔岩明暗差。**禁止在移动 VR 上用多权重 Splat 地形或每块山石挂高消耗半透明/多通道材质**，严禁场景出现 `Standard` 着色器或丢材质槽。
2. **LOD 与合批规范**（参见 [外景资产计划](../architecture/CHAPTER01_EXTERIOR_ASSET_PLAN_ZH.md) 与 [外景指南](CHAPTER01_EXTERIOR_VISUALS_ZH.md)）：
   - 中大型山体、层岩与山松应提供真实降面三档 LOD（硬切换，**禁止 CrossFade**）；远级关闭 `Cast Shadows`。
   - 按空间分块适度合并网格，既避免上千个碎石各自独立 Draw Call，也避免全场合并成一块导致视锥剔除与草块剔除失效。
3. **植被选材与 GPU 顶点风（[植被调研](../../docs/research/CHAPTER01_FOLIAGE_ASSETS_AND_WIND_20261123_ZH.md)）**：
   - **选材层次**：以**挺干疏冠 / 偏冠低展山松**为主体（原山松 3 档 `2,022 / 1,750 / 1,484` 面），仅在**水渠边、背阴石脚、工坊门角与折角台缘**点缀少量高草、蕨叶与奶白/淡黄野花打破石面死角；保持视廊通透，不要在院心与道路上铺设大量高大植被遮挡导航线或造成近眼叠层透明 Overdraw。
   - **风动机制**：草花统一使用 [OpeningGrass.shader](../../Assets/Shaders/OpeningGrass.shader) + [OpeningGrassWind.cs](../../Assets/scripts/logic/Environment/OpeningGrassWind.cs)（默认 `0.5 Hz`、叶尖最大摆幅 `2.5 cm`，`6–12 m` 风幅衰减、`14–18 m` 收缩、**超过 `19 m` 整块剔除**）。
   - **严禁**：禁止给单棵花草挂 `Update()`、`Animator` 或物理刚体；小草一律关闭实时投影；若使用 Alpha Clip 蕨叶或花草卡片，须贴合叶缘剪裁减小透明填充开销。
4. **碰撞体独立**：通行地表、坡道与崖墙碰撞（简单 `BoxCollider` 或低面数专用碰撞壳）不得绑定在会切档或剔除的视觉 `LODGroup` 节点上；植被按最低一档地形高度贴地采样，避免低配/远距降档时出现树根悬空或石块穿插。

---

## 五、工程目录速查与「防覆盖」协作工作流

### 5.1 关键工程资产目录速查

| 资产类别 | 工程相对路径 |
|---|---|
| 三进白盒场景与构建器 | [Chapter01_ThreeJinWhitebox.unity](../../Assets/Scene/Chapter01_ThreeJinWhitebox.unity) · [Chapter01ThreeJinWhiteboxBuilder.cs](../../Assets/scripts/logic/Editor/Chapter01/Chapter01ThreeJinWhiteboxBuilder.cs) |
| 山体地形与层岩资源 | [CourtTerrain](../../Assets/Art/Environment/Opening/CourtTerrain)（含 `SaddlePeaks` / `GraniteSpire` / `GateSpur`） · [StrataRock](../../Assets/Art/Environment/Opening/StrataRock) |
| 山松与风动草地 | [MountainPine](../../Assets/Art/Environment/Opening/MountainPine) · [Grass](../../Assets/Art/Environment/Opening/Grass)（含 `OpeningGrass.prefab`、`DenseMeadow`、`ShortVerge`、`FlowerBank`） |
| 建筑与水系白盒模块 | [ThreeCourtV2Greybox](../../Assets/Art/Environment/Opening/ThreeCourtV2Greybox)（`GB01–GB18`） · [ThreeCourtV2Hero](../../Assets/Art/Environment/Opening/ThreeCourtV2Hero) |
| 地形/水/草着色器 | [ExteriorTerrain.shader](../../Assets/Shaders/ExteriorTerrain.shader) · [CanalFlow.shader](../../Assets/Shaders/CanalFlow.shader) · [OpeningGrass.shader](../../Assets/Shaders/OpeningGrass.shader) |
| 天空与首章材质库 | [MountainCloudSky.mat](../../Assets/Art/Environment/Opening/CourtAtmosphere/MountainCloudSky.mat) · [青灰薄云.mat](../../Assets/Art/Environment/Opening/Skybox/青灰薄云.mat) · [Chapter01 材质目录](../../Assets/Materials/Chapter01) |

### 5.2 重要防坑：如何防止美化成果被白盒脚本重建覆盖

- **现状警示**：当前 [Chapter01_ThreeJinWhitebox.unity](../../Assets/Scene/Chapter01_ThreeJinWhitebox.unity) 仍可通过菜单 `Tools/NarutoVR/第一章/生成三进白盒场景（方案Y · 现有资源组合）` 执行 `EditorSceneManager.NewScene` **整场景清空重写**！
- **地编开工建议做法**：
  1. **地形与岩植资产沉淀为独立 Prefab / 独立地形资产**：把雕刻后的 Unity Terrain / 连续山体网格、层岩修饰组、植被分块分别保存为独立资产或模块化 Prefab（勿只留在未导出的 Scene 临时层级中）；
  2. **场景隔离**：先在独立美化场景或 Additive SubScene 中做地貌雕刻与刷草验证，确定边界坐标与贴图材质后，再由程序将 `01 · 第一章外景` / `02 · 三进阶梯台基` / `09 · 庭院山松草甸点景` 的 Builder 生成节点替换为地编 Prefab，避免互相覆盖丢工。

---

## 六、交付自检清单与扩展查阅索引

### 6.1 地编交付前 6 项自检

1. **材质与 Shader 合规**：场景内地形/岩石/水/植被 `Standard` 着色器数量为 `0`，缺失/粉红材质为 `0`。
2. **接地与崖底闭环**：从一/二/三进地面、崖栏边和谷底 `-34 m` 多角度查看，建筑基座、水车山肩、水渠、山峰底边与近景树石无悬空、无露底黑缝。
3. **水系与通行净空**：`GB07`（$3.45\sim 3.65\text{ m}$ 净高）与 `GB07b`（$6.2\times 2.48\text{ m}$ 净口）东西穿行畅通；三进 $X=+15.8$ 下沉明渠未被地形填埋；所有可走坡道 $\le 12^\circ$。
4. **核心视线与留白**：未遮挡室内外窗景、二进双盘坛、三进天仪阁、`Empty7` 三镜折光铜鉴台高空视廊及东北 `Empty8` 断衡剪影；`Empty1`–`Empty7` 交互台周边保留 $\ge 2.5\text{ m}$ 净空。
5. **碰撞与植被开销**：可行地面碰撞与视觉 LOD 分离；草花走 GPU 顶点风并启用区块剔除，近眼不堆叠多层高透明叶片。
6. **真机对照**：在 [Mobile_RPAsset.asset](../../Assets/Settings/Mobile_RPAsset.asset) 质量下，于 PICO（及必要时 Quest）做地面步行 + 高处俯瞰同机位帧时复核，确认满足 72 Hz（$\le 13.89\text{ ms}$）目标预算余量。

### 6.2 延伸参考文档

- 世界观源头：[考工律度_世界观设定白皮书.md](../world/考工律度_世界观设定白皮书.md) · [KAO_GONG_LU_DU_WORLD_SETTING_ZH.md](../world/KAO_GONG_LU_DU_WORLD_SETTING_ZH.md)
- 首章架构与先秦建筑：[CHAPTER01_EXTERIOR_ASSET_PLAN_ZH.md](../architecture/CHAPTER01_EXTERIOR_ASSET_PLAN_ZH.md) · [第一幕先秦建筑 A1](../visuals/chapter01_preqin_architecture/README.md) · [三进白盒验收说明](../visuals/20261202_ch01_threejin_whitebox/README.md)
- 天空、外景实测与植被：[THIN_CLOUD_SKY_ZH.md](THIN_CLOUD_SKY_ZH.md) · [CHAPTER01_EXTERIOR_VISUALS_ZH.md](CHAPTER01_EXTERIOR_VISUALS_ZH.md) · [CHAPTER01_FOLIAGE_ASSETS_AND_WIND_20261123_ZH.md](../research/CHAPTER01_FOLIAGE_ASSETS_AND_WIND_20261123_ZH.md)
- 第二章山地与悬道：[CHAPTER02_MOUNTAIN_TERRAIN_20261123_ZH.md](../research/CHAPTER02_MOUNTAIN_TERRAIN_20261123_ZH.md) · [第二章美术场景搭建](../architecture/第二章_断衡悬道/05_美术场景搭建.md)
