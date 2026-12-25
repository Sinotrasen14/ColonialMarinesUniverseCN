# 装甲对抗（Armored Warfare）规则手册

> **CMU14 · 依据当前工作区源码整理 · 2026-12-18**
>
> 本文整理当前 `Content.CMU/ArmoredWarfare` 模块的行为与数值。内容以工作区源码为准，包含尚未提交、尚未重新构建验证的改动（例如驾驶员 90° 视野、车长支援、装甲与伤害分摊调整）。
>
> 文中的等效装甲和击穿结果由源码公式计算，属于规则推演，不是实机测试记录；图片由代码库中游戏实际使用的 RSI 精灵素材叠层合成，不是游戏截图。

![装甲对抗：规则、装甲与车长支援手册](assets/armored-warfare/hero.png)

## 1. 规则概览

装甲对抗是一个由游戏规则组件驱动的可选规则集，原型 ID 为 `CMUArmoredWarfareRule`。主机模式可把它加入模式预设；管理员也可以在对局中用下面的命令启用：

```text
addgamerule CMUArmoredWarfareRule
```

规则激活时，以下效果围绕坦克（当前实现以带有 `TankCookOffComponent` 的车辆为准）及其乘员生效；车长支援额外要求「车长」技能：

| 部分 | 规则激活后的效果 |
|---|---|
| 乘员观察 | 向外观察的镜头缩放到 **3×**，并同步扩大视野可见范围（PVS） |
| 乘员视野 | 每个岗位有固定视野扇区与观察方向；驾驶员、炮手有清晰距离和模糊渐变，车长为清晰的 60° |
| 炮手瞄准 | 可用按键切换瞄准和瞄准高度；瞄准后散布收紧，主炮塔转速统一限制为 **50°/秒** |
| 装甲与弹道 | 按装甲厚度、倾角和入射角计算等效装甲；分跳弹、未击穿、勉强穿甲、击穿 |
| 伤害分摊 | 击穿后的固定车体伤害优先由命中层对应的部件承担，附加装甲板也参与分摊 |
| 殉爆 | 禁用炮弹直击的随机殉爆判定；车体归零等原有殉爆途径保留 |
| 车长支援 | 拥有「车长」技能的玩家可用支援点数呼叫火炮、照明弹和烟雾弹 |

规则结束或失去条件时，乘员缩放、炮塔转速和临时组件恢复原状。

源码：[armored_warfare.yml](../Content.CMU/ArmoredWarfare/Resources/Prototypes/CMU14/ArmoredWarfare/armored_warfare.yml)、[ArmoredWarfareSystem.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredWarfareSystem.cs)

## 2. 车组岗位与视野

代码中的岗位只有 `Driver`（驾驶员）、`Gunner`（炮手）和 `Commander`（车长）。没有单独的 `Observer` 岗位；通常所说的“观察员 / 观察窗”对应车长位及其观察窗。

### 2.1 三个岗位的视野扇区

| 岗位 | 座位判定（优先顺序） | 视野总角 | 视野中心方向 | 清晰范围 | 扇区外 |
|---|---|---|---:|---|---|
| 驾驶员 | 座位带 `VehicleDriverSeatComponent` | **90°**（左右各 45°） | 车头正前方 | 2 个“屏幕距离”内清晰，3 个内逐渐完全模糊 | 变暗 |
| 炮手 | `VehicleWeaponsSeatComponent.IsPrimaryOperatorSeat` | **30°**（左右各 15°），瞄准时线性收窄到 **10°**（左右各 5°） | 主炮塔指向 | 与驾驶员相同；瞄准时准星周围另有清晰孔 | 变暗 |
| 车长（观察窗） | 其他乘员座 | **60°**（左右各 30°） | 从坦克指向鼠标的方向，可自由转动 | 整个扇区清晰、不模糊 | 变暗 |

补充细节：

- 扇区外遮黑只发生在以坦克为圆心、约 **2.2 格**之外；靠近坦克核心区域的画面不会变黑。
- 视野边缘的明暗过渡以边界为中心、两侧各 0.04 弧度（总宽 0.08 弧度）。驾驶员的视线始终跟随车体朝向，炮塔转动不会带动它；炮手的视线由“车体朝向 + 主炮塔相对转角”决定；车长的视线跟随鼠标在屏幕上的方向。
- 炮手的清晰孔外半径为 `0.6 × 屏幕距离 × 瞄准进度`：距离圆心 0.6 倍该半径以内完全清晰，再向外到外半径之间逐渐过渡回模糊。只要瞄准进度大于 0 就有清晰孔并随进度缩放，包括取消瞄准的 1 秒回落期间。
- “屏幕距离”取视口短边的一半再除以缩放系数；缩放系数由规则固定为 3×。离开坦克观察或规则结束时，原来保存的缩放与最大缩放恢复。
- 岗位识别先检查驾驶座，再检查是否为主武器操作座，其余为车长。驾驶座同时也有武器的操作组件，因此必须先判驾驶员，避免被误认成炮手。

源码：[ArmoredSightOverlay.cs](../Content.CMU/ArmoredWarfare/Client/ArmoredSightOverlay.cs)、[ArmoredLookSystem.cs](../Content.CMU/ArmoredWarfare/Client/ArmoredLookSystem.cs)、[ArmoredCrewView.cs](../Content.CMU/ArmoredWarfare/Shared/ArmoredCrewView.cs)

## 3. 炮手：瞄准、散布与炮塔

### 3.1 操作与瞄准进度

炮手有两个按键功能：

| 界面中的功能名 | 作用 |
|---|---|
| 坦克炮手：切换瞄准 | 在普通与瞄准状态间切换，影响散布和炮手视野 |
| 坦克炮手：切换瞄准高度 | 在炮塔、车体、行走机构之间循环，决定下一发炮弹瞄准的高度层 |

瞄准进度在 **1 秒**内从 0 线性到 100%。开始瞄准时进度上升，取消瞄准时按相同速度回落；HUD 会显示「瞄准」或「瞄准 XX%」。瞄准高度默认是**车体**，三个可选值为「炮塔」「车体」「行走机构」。

### 3.2 散布数值

规则中的散布数值是**半角**，不是整个散布锥的总角。炮手实际使用：

```text
散布半角 = clamp(lerp(普通散布, 瞄准散布, 瞄准进度) + (移动中 ? 3° : 0°), 0°, 8°)
```

| 状态 | 是否移动 | 散布半角 |
|---|---|---:|
| 未瞄准 | 静止 | 4° |
| 完全瞄准 | 静止 | 1° |
| 未瞄准 | 移动 | 7° |
| 完全瞄准 | 移动 | 4° |
| 上限 | — | 8° |

速度绝对值大于 0.1 即视为移动中，会额外加 3°。初始参数为普通 4°、瞄准 1°、移动附加 3°、上限 8°。

### 3.3 炮塔转速

规则激活期间，坦克上由车组瞄准的主炮塔，其旋转速度被统一设为 **50°/秒**；规则保存原转速，结束后恢复。只有 `HardpointType = Cannon` 且挂在坦克上的主炮才会标记为装甲对抗主炮，其命中会向射击方车组发送命中回放。

源码：[ArmoredGunner.cs](../Content.CMU/ArmoredWarfare/Shared/ArmoredGunner.cs)、[ArmoredWarfareSystem.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredWarfareSystem.cs)

## 4. 穿甲、跳弹与伤害

### 4.1 三种参与装甲判定的 86mm 坦克弹

| 86mm M369 APFSDS | 86mm M320 HEAT | 86mm M342 HESH |
|:---:|:---:|:---:|
| ![APFSDS 游戏图标](assets/armored-warfare/ammo-apfsds.png) | ![HEAT 游戏图标](assets/armored-warfare/ammo-heat.png) | ![HESH 游戏图标](assets/armored-warfare/ammo-hesh.png) |
| `CMUProjectileLTBCannonAPFSDS` | `CMUProjectileLTBCannonHEAT` | `RMCProjectileLTBCannon` |

| 属性 | APFSDS 脱壳穿甲弹 | HEAT 破甲弹 | HESH 碎甲弹 |
|---|---:|---:|---:|
| 规则穿深 | **230 mm** | **150 mm** | **60 mm** |
| 干净击穿时固定车体伤害 | **20%** 最大框架耐久 | **20%** 最大框架耐久 | **10%** 最大框架耐久 |
| 勉强穿甲时固定车体伤害 | **14%** 最大框架耐久 | **14%** 最大框架耐久 | **7%** 最大框架耐久 |
| 最大跳弹概率 | **60%** | **80%** | **80%** |
| 弹药直击伤害 | 45 穿刺 | 20 穿刺 + 6 热伤害 | 10 钝击 + 4 穿刺 + 60 结构 |
| 对载具伤害倍率（原型） | ×20 | ×12 | ×8 |
| 护甲穿透数值（`CMArmorPiercing.amount`） | 70 | 40 | 原型未设置 |

HESH 的装填与补给：

| 项目 | 86mm M342 HESH | UPP 37mm 对应弹 |
|---|---|---|
| 装填弹壳 | `VehicleCartridgeLTBCannon` | `CMUCartridgeLTBCannonQK_UPP`（37mm DM136 QK round） |
| 弹药箱 | `VehicleAmmoBoxLTBCannon` | `CMUAmmoBoxLTBCannonHESH_UPP` |
| 飞行弹体 | `RMCProjectileLTBCannon` | `RMCProjectileLTBCannon` |

说明：

- 穿深单位均为毫米，数值来自 `CMUArmoredWarfareRuleComponent.Penetration` 的默认字典：APFSDS 230、HEAT 150、HESH 60。APFSDS 与 HEAT 的击穿伤害比例来自 `armored_warfare.yml` 的 `hullDamageFractions`；HESH 没有被该字典覆盖，使用弹药原型自己的 `hullFraction: 0.10`。
- 弹药原型自身的 `hullFraction` 原值为 APFSDS 0.40、HEAT 0.30、HESH 0.10；规则集启用后 APFSDS 与 HEAT 被 0.20 覆盖，而 HESH 仍是 0.10。三者进入勉强穿甲时都会乘以 0.7，因此固定车体伤害分别为 14%、14%、7%。
- HESH 是 86mm M32B1 LTB 主炮可装填的另一种坦克弹。LTB 主炮原型默认装填的是 HEAT（`CMUCartridgeLTBCannonHEAT`），HESH 需要从 `VehicleAmmoBoxLTBCannon` 弹药箱补给。它的介绍定位是结构破坏与爆炸弹，直击穿深只有 60 mm；爆炸、破片等范围效果由原弹药系统另行结算，不在本模块的穿深公式内。
- 37mm UPP 轨道炮使用的 APFSDS、HEAT 弹壳继承了同一组 86mm 弹药原型；37mm 的 QK 碎甲弹同样使用 `RMCProjectileLTBCannon`，因此都走同一套穿甲、跳弹和伤害规则。
- HE 高爆弹（86mm M326 HE）同样不在穿深字典中，详见 4.7 节。其他 86mm 弹种（如霰弹、燃烧弹）也不参与装甲穿深对比；其中部分弹种仍按自己的条目参与跳弹判定（见 4.3）。
- 规则通过 `hullDamageFractions` 覆盖固定车体伤害比例：HESH 保留原始的 10%，但同样会触发 4.5 节的优先部件分摊。

### 4.2 等效装甲怎么算

每块装甲有基础**厚度** `thickness`（毫米）和**倾角** `slope`（从竖直面后倾的角度）。炮弹入射方向与该装甲面外法线的夹角为 `incidence`。代码先合成真实夹角，再换算成必须穿透的等效厚度：

```text
cos(有效夹角) = cos(slope) × cos(incidence)
等效厚度 = thickness / max(cos(有效夹角), 0.05)
```

要点：

- 来弹越斜、装甲越倾斜，等效厚度越高；分母下限 0.05 相当于把极端掠射的等效厚度封顶在基础厚度的 20 倍。
- 坦克按三个高度层判定：**炮塔（Upper）**、**车体（Middle）**、**行走机构（Lower）**。每层分正面、侧面、后面三面，没有单独的顶甲、底甲分区。
- 炮塔按一个边长比例 0.6 的方形加尖头轮廓计算；`TurretFrontAngle = 120°`，因此炮塔正面的两块板各向后收 **30°**。沿炮塔正前方平射时，炮塔正面既计 30° 固有倾角，又计 30° 水平入射角，合计 `cos(有效) = cos30° × cos30° = 0.75`。
- 表格计算采用统一测试姿态：炮塔与车体同向、正对来弹；炮塔正面已计入尖头 30° 水平入射角，其余面按各自法线方向入射（水平入射角为 0°，仅计固有倾角）。

源码：[ArmoredWarfareSystem.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredWarfareSystem.cs)（`ArmoredBallistics`）、[ArmoredRicochetSystem.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredRicochetSystem.cs)

### 4.3 跳弹

跳弹在穿深对比之前判定，命中大倾角装甲时按概率先发生：

```text
有效夹角 ≤ 60°：跳弹率 0
60° < 有效夹角 < 90°：最大跳弹率 × (有效夹角 - 60°) / 30°
有效夹角 ≥ 90°：最大跳弹率
```

| 弹种原型 | 最大跳弹率 |
|---|---:|
| `CMUProjectileLTBCannonAPFSDS` | 60% |
| `CMUProjectileLTBCannonHEAT` | 80% |
| `RMCProjectileLTBCannon`（M342 HESH） | 80% |
| `CMUProjectileLTBCannonHE` | 90% |

跳弹发生时：

- 炮弹的直击伤害、固定车体伤害、殉爆判定和接触爆炸全部取消；炮弹被标记为已消耗并删除。
- 有完整的附加装甲板时，装甲板扣 **10 点耐久**；没有装甲板则由车体承受这 10 点擦伤。
- 只会出现跳弹火花、音效和一条以原速度 60% 飞出的偏转曳光，曳光存在 0.35 秒。射击方车组仍会收到「跳弹」命中回放。

### 4.4 穿深对比的三种结果

设穿深为 `P`、该面等效厚度为 `E`：

| 判定 | 条件 | 对直击伤害 | APFSDS / HEAT 固定车体伤害 | HESH 固定车体伤害 | 附加装甲损耗 |
|---|---|---:|---:|---:|---:|
| **未击穿** | `P < E` | ×0.1（10%） | 0 | 0 | 仅车体命中且装甲完整时扣装甲板最大耐久的 10% |
| **勉强穿甲** | `E ≤ P < 1.2 × E` | ×0.7（70%） | 20% × 0.7 = **14%** | 10% × 0.7 = **7%** | 不触发未击穿磨损 |
| **击穿** | `P ≥ 1.2 × E` | 100% | **20%** | **10%** | 不触发未击穿磨损 |

补充：

- HUD 命中回放把穿深对比的三种结果称为「未击穿」「勉强穿甲」「击穿」，另有「跳弹」「打偏」。HESH 同样使用这套结果文案与颜色，只是固定车体伤害比例较低。
- 未击穿的附加装甲损耗只对**车体（中段）**命中生效，因为附加装甲只覆盖车体层；同类磨损对同一发炮弹、同一辆坦克只结算一次。
- 标准附加装甲板最大耐久为 1000，因此未击穿车体时通常一次扣 **100 点**。装甲板耐久降到 0 后失去额外厚度；跳弹擦伤改由车体承受，也不再触发未击穿的装甲磨损。
- 规则中的 `nonPenetrationArmorDamageFraction` 默认是 0，模块 YAML 将其设为 0.10；`nonPenetrationDamage` 为固定 0.10。
- 对有炮塔的坦克，炮弹瞄准炮塔层但弹道完全没进入炮塔轮廓时，会从坦克上方飞过，不造成任何伤害，命中回放显示「打偏」。

源码：[ArmoredRicochetSystem.Penetration.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredRicochetSystem.Penetration.cs)、[ArmoredRicochetSystem.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredRicochetSystem.cs)

### 4.5 击穿后的固定车体伤害与部件分摊

击穿时，除了直击伤害，还会按**车辆框架最大耐久的固定百分比**额外扣除车体耐久（玩家通常把它理解为“击穿后的固定车体伤害”）。APFSDS 和 HEAT 都是 20%（勉强穿甲 14%）；HESH 是 10%（勉强穿甲 7%）。这部分不会按命中部位只扣该部件，而是按以下优先组分配：

| 命中高度层 | 优先分摊组（`HardpointType`） |
|---|---|
| 炮塔 | `Turret`（炮塔）、`Cannon`（主炮/机炮）、`Secondary`（副武器）、`Launcher`（发射器）+ **完整的附加装甲板** |
| 车体 | 所有不属于炮塔组和行走机构组的部件，包括 **附加装甲板** 和其他车体部件 |
| 行走机构 | `Treads`（履带）、`Wheel`（车轮）+ **完整的附加装甲板** |

分摊方式：

1. 先按命中区域取出优先组，并把完整附加装甲板加入炮塔或行走机构组；车体组的部件集合本来就包含装甲板。
2. 按分摊开始时的当前耐久从低到高处理：把“剩余伤害 ÷ 尚未处理的部件数”分给当前部件，单件最多扣到它归零。
3. 某件归零后，未分完的伤害继续均分给组内其他仍有耐久的部件；全组都耗尽后，剩余部分再交给原有的通用车体伤害处理。
4. 同一发炮弹对同一辆坦克的固定车体伤害只结算一次。

例如固定车体伤害为 500、优先组只剩 3 件部件：若其中一件只剩 40 点耐久，这 40 点先由它承担，剩下 460 点由另外两件各承担 230 点；若另两件也装不下，剩余才溢出到通用车体伤害。

因此，炮塔、车体和履带的击穿伤害都会优先打各自的对应部件；**三种命中都可能顺带消耗附加装甲板**，只是车体命中时装甲板本来就和普通车体部件同组。

源码：[HardpointSystem.ArmoredWarfare.cs](../Content.CMU/ArmoredWarfare/Shared/HardpointSystem.ArmoredWarfare.cs)、[HardpointSystem.CMUImpact.cs](../Content.CMU/Shared/Vehicle/HardpointSystem.CMUImpact.cs)

### 4.6 殉爆

装甲对抗规则激活时，`ShellCookOff` 为 `false`，`TankShellCookOffAttemptEvent` 会被取消：

- APFSDS、HEAT、HESH 等炮弹直接命中时不再进行“随机殉爆”判定，哪怕弹药原型自身带有 `criticalChance`（例如 HESH 原型标有 0.05）。
- 被装甲挡住或跳弹的炮弹当然也不会触发殉爆。
- 车辆框架耐久归零、能够直接触发殉爆的大威力爆炸等原有途径仍然保留；殉爆后的爆炸和车组伤害走原有坦克殉爆系统。

源码：[ArmoredWarfareSystem.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredWarfareSystem.cs)、[ArmoredRicochetSystem.Penetration.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredRicochetSystem.Penetration.cs)

### 4.7 HE 高爆弹（86mm M326 HE）

| 86mm M326 HE |
|:---:|
| ![HE 游戏图标](assets/armored-warfare/ammo-he.png) |
| `CMUProjectileLTBCannonHE` |

**HE 不参与装甲穿深对比。** 它不在 `Penetration` 字典中，`OnBeforeShellHit` 在查找穿深时会直接返回。因此对 HE 而言：

- 没有“等效厚度 vs 穿深”的比较，也不会被标记为未击穿、勉强穿甲或干净击穿。
- 规则不会把它的直击伤害乘以 0.1 / 0.7，也不会触发未击穿的附加装甲磨损或 APFSDS / HEAT / HESH 那套固定车体伤害。
- HE 的主要威力来自爆炸和破片；这些效果仍由原本的爆炸系统完整结算。

| 属性 | 86mm M326 HE |
|---|---|
| 弹药箱 | `CMUAmmoBoxLTBCannonHE` |
| 装填弹壳 | `CMUCartridgeLTBCannonHE` |
| UPP 37mm 对应弹 | `CMUCartridgeLTBCannonHE_UPP`（37mm DM131 HE-FLAT，使用同一弹体） |
| 穿深判定 | 不参与（无规则穿深） |
| 固定车体伤害 | 0（`hullFraction: 0`） |
| 最大跳弹概率 | 90% |
| 弹药直击伤害 | 6 钝击 + 2 穿刺 |
| 对载具伤害倍率（原型） | ×3 |
| 护甲穿透数值（`CMArmorPiercing`） | 未设置 |
| 命中后的爆炸 | `CMULTBCannonImpactHE`：`RMCLTBCannon` 爆炸，最大强度 12、强度斜率 2、总强度 220 |
| 命中后的破片 | 70–160 枚，初速约 8；焦痕半径 5 格、中心半径 2 格 |
| 殉爆 | `TankCookOffProjectile.criticalChance: 0` |

补充说明：

- HE 原型把 `criticalChance` 与 `hullFraction` 都设为 0，显式退出了固定车体伤害和殉爆判定。它继承自 HESH 原型，但所有反装甲相关的车体惩罚都被关掉。
- 在装甲对抗规则中，HE 唯一保留的装甲交互是**跳弹**：它使用 4.3 节的同一公式，最大跳弹率 90%。跳弹后同样只留下 10 点擦伤，直击、爆炸和破片都不结算。
- HE 的主炮直击仍会触发命中回放。由于它没有 `Stopped` 或 `Marginal` 标记，按当前代码路径回放标题会落到「击穿」；这只是回放状态，不代表它经过了穿深比较，也不会带来规则里的固定车体伤害。

## 5. 坦克装甲数据

当前 `armored_warfare.yml` 为三种坦克、五个坦克变体分别配置了装甲。配置注释给出的历史参考分别是 M60A1、T-55 和豹 1；它们是本规则里的数值模板，不是代码中实际车辆的型号。

| M34A2 朗斯特里特 | 猎豹 2A | FV150 霍贝拉 |
|:---:|:---:|:---:|
| ![M34A2 朗斯特里特](assets/armored-warfare/tank-m34a2.png) | ![猎豹 2A](assets/armored-warfare/tank-cheetah.png) | ![FV150 霍贝拉](assets/armored-warfare/tank-fv150.png) |
| `VehicleTank` / `VehicleTankPMC` | `VehicleSPPTank` / `VehicleSPPTankCommand` | `VehicleTankTWE` |
| 参考 M60A1 | 参考 T-55 | 参考豹 1 |

> 图片由代码库中对应 `tank.rsi`、`spptank.rsi`、`fv150/exterior.rsi` 的 RSI 图层帧合成。图中是示意挂载：M34A2 装 LTB 主炮与弹道装甲板，猎豹 2A 装轨道炮与反应装甲板，FV150 装重机炮。

表格约定：**击穿** = 干净击穿（`P ≥ 1.2E`）；**勉强** = 勉强穿甲（`E ≤ P < 1.2E`）；**未穿** = 未击穿（`P < E`）。每格判定按 **APFSDS（230 mm）/ HEAT（150 mm）/ HESH（60 mm）** 的顺序给出。HE 没有穿深判定，不在下表中，详见 4.7 节。“附甲”指安装了完整附加装甲板；附加装甲只增加车体（中段）的厚度，所以炮塔层和行走机构层的数值不变。

### 5.1 M34A2 朗斯特里特（`VehicleTank`、`VehicleTankPMC`）

![M34A2 朗斯特里特装甲示意](assets/armored-warfare/tank-m34a2.png)

| 部位 | 裸甲厚度 / 倾角 | 裸甲等效 | 裸甲判定 APFSDS / HEAT / HESH | 附甲等效 | 附甲判定 APFSDS / HEAT / HESH |
|---|---:|---:|---|---:|---|
| 炮塔正面 | 250 mm / 30° | 333.3 mm | 未穿 / 未穿 / 未穿 | 333.3 mm | 未穿 / 未穿 / 未穿 |
| 炮塔侧面 | 75 mm / 15° | 77.6 mm | 击穿 / 击穿 / 未穿 | 77.6 mm | 击穿 / 击穿 / 未穿 |
| 炮塔后面 | 50 mm / 15° | 51.8 mm | 击穿 / 击穿 / 勉强 | 51.8 mm | 击穿 / 击穿 / 勉强 |
| 车体正面 | 110 mm / 65° | 260.3 mm | 未穿 / 未穿 / 未穿 | 354.9 mm | 未穿 / 未穿 / 未穿 |
| 车体侧面 | 75 mm / 0° | 75.0 mm | 击穿 / 击穿 / 未穿 | 95.0 mm | 击穿 / 击穿 / 未穿 |
| 车体后面 | 35 mm / 15° | 36.2 mm | 击穿 / 击穿 / 击穿 | 46.6 mm | 击穿 / 击穿 / 击穿 |
| 行走机构正面 | 100 mm / 55° | 174.3 mm | 击穿 / 未穿 / 未穿 | 174.3 mm | 击穿 / 未穿 / 未穿 |
| 行走机构侧面 | 50 mm / 0° | 50.0 mm | 击穿 / 击穿 / 击穿 | 50.0 mm | 击穿 / 击穿 / 击穿 |
| 行走机构后面 | 35 mm / 15° | 36.2 mm | 击穿 / 击穿 / 击穿 | 36.2 mm | 击穿 / 击穿 / 击穿 |

汤谷变体 `VehicleTankPMC` 使用独立的 `wytank.rsi` 外观，但装甲数值与普通型相同。

### 5.2 猎豹 2A（`VehicleSPPTank`、`VehicleSPPTankCommand`）

![猎豹 2A 装甲示意](assets/armored-warfare/tank-cheetah.png)

| 部位 | 裸甲厚度 / 倾角 | 裸甲等效 | 裸甲判定 APFSDS / HEAT / HESH | 附甲等效 | 附甲判定 APFSDS / HEAT / HESH |
|---|---:|---:|---|---:|---|
| 炮塔正面 | 200 mm / 30° | 266.7 mm | 未穿 / 未穿 / 未穿 | 266.7 mm | 未穿 / 未穿 / 未穿 |
| 炮塔侧面 | 135 mm / 15° | 139.8 mm | 击穿 / 勉强 / 未穿 | 139.8 mm | 击穿 / 勉强 / 未穿 |
| 炮塔后面 | 65 mm / 15° | 67.3 mm | 击穿 / 击穿 / 未穿 | 67.3 mm | 击穿 / 击穿 / 未穿 |
| 车体正面 | 100 mm / 60° | 200.0 mm | 勉强 / 未穿 / 未穿 | 280.0 mm | 未穿 / 未穿 / 未穿 |
| 车体侧面 | 80 mm / 0° | 80.0 mm | 击穿 / 击穿 / 未穿 | 100.0 mm | 击穿 / 击穿 / 未穿 |
| 车体后面 | 45 mm / 8.5° | 45.5 mm | 击穿 / 击穿 / 击穿 | 55.6 mm | 击穿 / 击穿 / 勉强 |
| 行走机构正面 | 100 mm / 55° | 174.3 mm | 击穿 / 未穿 / 未穿 | 174.3 mm | 击穿 / 未穿 / 未穿 |
| 行走机构侧面 | 20 mm / 0° | 20.0 mm | 击穿 / 击穿 / 击穿 | 20.0 mm | 击穿 / 击穿 / 击穿 |
| 行走机构后面 | 45 mm / 8.5° | 45.5 mm | 击穿 / 击穿 / 击穿 | 45.5 mm | 击穿 / 击穿 / 击穿 |

指挥型 `VehicleSPPTankCommand` 使用相同的装甲表。

### 5.3 FV150 霍贝拉（`VehicleTankTWE`）

![FV150 霍贝拉装甲示意](assets/armored-warfare/tank-fv150.png)

| 部位 | 裸甲厚度 / 倾角 | 裸甲等效 | 裸甲判定 APFSDS / HEAT / HESH | 附甲等效 | 附甲判定 APFSDS / HEAT / HESH |
|---|---:|---:|---|---:|---|
| 炮塔正面 | 55 mm / 30° | 73.3 mm | 击穿 / 击穿 / 未穿 | 73.3 mm | 击穿 / 击穿 / 未穿 |
| 炮塔侧面 | 60 mm / 15° | 62.1 mm | 击穿 / 击穿 / 未穿 | 62.1 mm | 击穿 / 击穿 / 未穿 |
| 炮塔后面 | 60 mm / 15° | 62.1 mm | 击穿 / 击穿 / 未穿 | 62.1 mm | 击穿 / 击穿 / 未穿 |
| 车体正面 | 70 mm / 60° | 140.0 mm | 击穿 / 勉强 / 未穿 | 220.0 mm | 勉强 / 未穿 / 未穿 |
| 车体侧面 | 35 mm / 50° | 54.5 mm | 击穿 / 击穿 / 勉强 | 85.6 mm | 击穿 / 击穿 / 未穿 |
| 车体后面 | 25 mm / 10° | 25.4 mm | 击穿 / 击穿 / 击穿 | 35.5 mm | 击穿 / 击穿 / 击穿 |
| 行走机构正面 | 70 mm / 55° | 122.0 mm | 击穿 / 击穿 / 未穿 | 122.0 mm | 击穿 / 击穿 / 未穿 |
| 行走机构侧面 | 25 mm / 0° | 25.0 mm | 击穿 / 击穿 / 击穿 | 25.0 mm | 击穿 / 击穿 / 击穿 |
| 行走机构后面 | 25 mm / 10° | 25.4 mm | 击穿 / 击穿 / 击穿 | 25.4 mm | 击穿 / 击穿 / 击穿 |

### 5.4 附加装甲板

![M12B 弹道装甲板图标](assets/armored-warfare/icon-armor.png)

- 只要车辆上装着一块仍完整（耐久大于 0）的 `VehicleArmorHardpointComponent` 装甲板，规则就把下列附加厚度加到**车体层**对应面上；原始斜面倾角不变。
- 当前规则不区分装甲板型号（M12B 弹道、M12C 抗震、M12AR 耐酸、M16P 圣骑士）：只要是完整的附加装甲板，规则统一按下列厚度加成。
- 炮塔层和行走机构层**不会**因此变厚，但击穿分摊时仍会优先消耗装甲板耐久。

| 车体面 | 附加厚度 |
|---|---:|
| 正面 | +40 mm |
| 侧面 | +20 mm |
| 后面 | +10 mm |

除此之外，`armored_warfare.yml` 的 `hulls` 中没有列出的车辆会使用代码里的 `DefaultHull`（注释标明为占位值）：炮塔正面 90 mm / 30°、侧面 40 mm、后面 30 mm；车体正面 80 mm / 60°、侧面 40 mm、后面 30 mm；行走机构正面 50 mm / 30°、侧面 20 mm、后面 20 mm。M34E1 装甲工程车不在专门配置中。调整新车型时，应优先在 `hulls` 中补充，而不是依赖占位值。

源码：[armored_warfare.yml](../Content.CMU/ArmoredWarfare/Resources/Prototypes/CMU14/ArmoredWarfare/armored_warfare.yml)、[ArmoredWarfareSystem.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredWarfareSystem.cs)

## 6. 车长技能与支援

拥有「车长」技能的玩家在装甲对抗规则激活期间获得三个支援动作，以及一套独立恢复的支援点数。它们只在通过坦克观察窗向外观察时可用，并在方位罗盘下方显示剩余点数。

| 车长 1 级手册 | 呼叫火炮支援 | 呼叫照明弹 | 呼叫烟雾弹 |
|:---:|:---:|:---:|:---:|
| ![教学手册图标](assets/armored-warfare/icon-pamphlet.png) | ![呼叫火炮支援图标](assets/armored-warfare/support-artillery.png) | ![呼叫照明弹图标](assets/armored-warfare/support-illumination.png) | ![呼叫烟雾弹图标](assets/armored-warfare/support-smoke.png) |
| 阅读后获得「车长」1 级 | 2 发 M889 高爆迫击炮弹 | 1 发 M853 照明观测迫击炮弹 | 1 发普通烟雾弹 |

### 6.1 技能与手册

| 项目 | 原型 ID |
|---|---|
| 车长技能（1 级） | `CMUSkillTankCommander` |
| 车长 1 级教学手册 | `CMUPamphletAdminTankCommander1` |

手册继承 `RMCPamphletAdmin`，阅读后把 `CMUSkillTankCommander` 加到 1 级。管理员可以生成手册测试：

```text
spawn CMUPamphletAdminTankCommander1
```

规则激活时，所有拥有该技能的玩家都会得到 `CMUCommanderSupportComponent` 和以下三个动作原型：

- `CMUActionCommanderArtillery`
- `CMUActionCommanderIllumination`
- `CMUActionCommanderSmoke`

### 6.2 三个支援动作

| 动作 | 消耗支援点 | 弹药 | 落地时间（点击后） | 效果 |
|---|---:|---|---:|---|
| **呼叫火炮支援** | 3.5 | 2 发 `RMCMortarShellHE`（M889 高爆迫击炮弹） | 第 1 发 4 秒；第 2 发 6 秒 | 两发各自独立选择落点，命中点可相同可不同 |
| **呼叫照明弹** | 2.0 | 1 发 `RMCMortarShellFlare`（M853 照明观测迫击炮弹） | 4 秒 | 落点生成原版照明弹与观测摄像头，照明弹寿命 180 秒（前 150 秒照明、随后 30 秒淡出） |
| **呼叫烟雾弹** | 1.0 | 1 发 `CMUCommanderMortarShellSmoke` | 4 秒 | 落地时在落点生成 `CMUSmokeGrenade`，与 M47 普通烟雾同一烟雾实体：覆盖范围 3 格、持续 35 秒 |

火炮落点的随机方式：

- 代码遍历横纵坐标 `x, y ∈ [-3, 3]`，排除 `(0, 0)`，并对每个偏移做迫击炮落点解算；只有解算出的落点有效时才进入候选列表。
- 每一发都从候选列表中独立均匀随机抽取，所以每发在横纵方向各最多偏离目标 3 格，但不会正好落在正中心；两发可能落在同一个落点。
- 照明弹和烟雾弹则使用目标点解算出的 `FirstImpact` 作为唯一落点，不做额外偏移。

时间与警告：

- 所有支援弹药的飞行时间为 **4 秒**（`ShellFlightTime`）。
- 火炮第二发在 2 秒后发射，因此第 6 秒落地。
- 来袭警告和呼啸声在炮弹发射时触发（`WarnAt`）：第一发在点击后立即触发，第二发在第 2 秒触发。另有单独的「即将命中」警告（`ImpactWarnAt`）在落地前 2 秒触发：第一发在第 2 秒，第二发在第 4 秒。
- 这套 4 秒 / 2 秒计时只用于车长支援，不会改动普通迫击炮的飞行时间。

### 6.3 支援点数

| 规则 | 数值 |
|---|---:|
| 初始点数 | 5.0 |
| 上限 | 5.0 |
| 恢复速度 | 每分钟 +0.5 |
| 火炮支援消耗 | 3.5 |
| 照明弹消耗 | 2.0 |
| 烟雾弹消耗 | 1.0 |

- 点数内部以 **0.5 点为一单位**存成整数（5.0 点 = 10 单位），因此消耗和恢复没有浮点误差。
- 满点时不会存储额外的恢复进度；如果从满点状态消耗点数，下一次恢复从这次消耗后的 1 分钟开始计时；未满点时按原有的每分钟节点继续恢复。
- 点数不足时，对应动作不可用（界面变灰）；规则结束或失去技能后，支援组件和动作会被移除。

### 6.4 使用条件与目标限制

支援动作必须在**正在通过观察窗向外观察**时使用：

1. 装甲对抗规则处于激活状态，且玩家拥有 `CMUSkillTankCommander` 1 级。
2. 玩家意识清醒、位于该坦克内部，并持有该坦克的乘员观察视图。
3. 玩家当前的眼部目标指向该坦克，而且正在使用载具观察窗（`VehicleViewportUserComponent` 的源带有 `VehicleViewportComponent`）。
4. 点数足够支付所选动作。

上述条件都由服务端每 0.25 秒检查并同步。观察窗关闭、退出观察或离开车辆后，动作禁用，罗盘下方的支援点数也不再绘制。实现上没有额外硬编码“必须是车长座”，而是以技能、乘员视图和观察窗状态为准。

目标与反馈：

- 三个动作都是世界目标动作（`WorldTargetActionEvent`）：先在快捷栏选中，再点击地图上的目标位置。
- 目标必须与坦克处于同一张地图，且该位置能通过现有迫击炮顶攻逻辑（`TryResolveImpactColumn`）解算出有效落点。
- 目标无效时提示「无法在该位置呼叫支援。」；成功时提示「支援已呼叫。」并立即扣除点数。
- 正在等待落地的支援炮弹在所属地图被移除时会被清理。
- 剩余的支援点数以「支援点数：X.X / 5.0」的形式显示在屏幕中央方向罗盘正下方，颜色为琥珀色 `#FFC24D`；只有观察窗条件成立时才显示。

源码：[crew_skills.yml](../Content.CMU/ArmoredWarfare/Resources/Prototypes/CMU14/ArmoredWarfare/crew_skills.yml)、[commander_support.yml](../Content.CMU/ArmoredWarfare/Resources/Prototypes/CMU14/ArmoredWarfare/commander_support.yml)、[ArmoredCommanderSupportSystem.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredCommanderSupportSystem.cs)、[CommanderSupport.cs](../Content.CMU/ArmoredWarfare/Shared/CommanderSupport.cs)、[SharedMortarSystem.CommanderSupport.cs](../Content.CMU/ArmoredWarfare/Shared/SharedMortarSystem.CommanderSupport.cs)

## 7. 界面与命中回放

### 7.1 方位罗盘

每个向外观察的坦克乘员都会在屏幕中央看到一圈方位罗盘：

- 半径是视口短边的 18%；北为 000°，顺时针增大，符合地图方位（东 090°、南 180°、西 270°）。
- 每 15° 有一个刻度，45° 与 90° 的刻度更长；只有 0、90、180、270 四个主方位标注数字。
- 琥珀色 `#FFC24D` 的三线标记指向当前岗位正在看的方向，旁边显示三位数方位角。驾驶员标记始终跟车头，炮手跟主炮塔，车长跟鼠标。
- 车长满足观察窗条件时，罗盘下方 60 像素处绘制支援点数。

### 7.2 炮手专属标记

- **散布圆**：以主炮塔指向、到鼠标距离为“瞄准距离”，在炮管指向的对应点上绘制琥珀色圆。圆半径 = 距离 × tan(当前散布半角)，即与服务端实际使用的散布半角一致。
- **瞄准状态**：瞄准进度大于 0 时，在罗盘下方显示「瞄准」；未满 100% 时附百分比。
- **瞄准高度**：罗盘下方显示「高度：炮塔 / 车体 / 行走机构」。

### 7.3 命中回放（Hit Cam）

只有坦克主炮（`CMUArmoredCannonComponent`）命中另一辆坦克时，才会向**射击方坦克的所有乘员**发送命中回放；被攻击方不会收到。回放面板固定在屏幕左侧，尺寸 240×240，共显示 3 秒，其中最后 0.6 秒淡出。

面板内容：

- 标题为「命中层 · 结果」，命中层是「炮塔」「车体」「行走机构」。
- 中间是按比例绘制的被击中坦克：车头朝上，炮塔按命中瞬间的相对转角绘制，带尖头轮廓和炮管。
- 一条浅黄色弹道从面板边缘飞向命中点（0.35 秒飞入）。跳弹和打偏会继续画出偏转后的弹道（0.35 秒飞出）；击穿、勉强穿甲、未击穿则在命中点留下圆点。

| 回放文字 | 含义 | 颜色 |
|---|---|---:|
| 击穿 | 干净击穿，直击 100%、固定车体伤害 20% | 红色 `#FF3B3B` |
| 勉强穿甲 | `E ≤ P < 1.2E`，直击 70%、固定车体伤害 14% | 橙色 `#FF9B42` |
| 未击穿 | 装甲挡住，直击 10%、无固定车体伤害 | 灰色 `#C8CDD2` |
| 跳弹 | 大倾角跳飞，只擦伤装甲或车体 10 点 | 琥珀色 `#FFC24D` |
| 打偏 | 瞄准炮塔但弹道完全没进入炮塔轮廓，从上方飞过 | 灰色 `#C8CDD2` |

源码：[ArmoredCompassOverlay.cs](../Content.CMU/ArmoredWarfare/Client/ArmoredCompassOverlay.cs)、[ArmoredHitCamOverlay.cs](../Content.CMU/ArmoredWarfare/Client/ArmoredHitCamOverlay.cs)

## 8. 代码索引

| 文件 | 职责 |
|---|---|
| [armored_warfare.yml](../Content.CMU/ArmoredWarfare/Resources/Prototypes/CMU14/ArmoredWarfare/armored_warfare.yml) | 规则原型与全部可调参数：跳弹率、车体伤害比例、三车装甲表、跳弹曳光、视线着色器原型 |
| [ArmoredWarfareSystem.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredWarfareSystem.cs) | 规则组件字段、生效/停用同步、乘员缩放、炮塔转速、主炮标记、殉爆拦截、穿深/散布默认值、等效厚度函数 |
| [ArmoredRicochetSystem.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredRicochetSystem.cs) | 跳弹概率、炮塔轮廓、命中报告、瞄炮塔打偏 |
| [ArmoredRicochetSystem.Penetration.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredRicochetSystem.Penetration.cs) | 穿深对比、未击穿减伤与装甲磨损、勉强穿甲 70% |
| [HardpointSystem.ArmoredWarfare.cs](../Content.CMU/ArmoredWarfare/Shared/HardpointSystem.ArmoredWarfare.cs) | 固定车体伤害的分摊与溢出、装甲板加入优先组 |
| [HardpointSystem.CMUImpact.cs](../Content.CMU/Shared/Vehicle/HardpointSystem.CMUImpact.cs) | 高度层到受击部件的映射（上/中/下） |
| [ArmoredCrewView.cs](../Content.CMU/ArmoredWarfare/Shared/ArmoredCrewView.cs) | 岗位识别、3× 缩放、PVS 扩增与恢复 |
| [ArmoredGunner.cs](../Content.CMU/ArmoredWarfare/Shared/ArmoredGunner.cs) | 瞄准切换、1 秒进度、散布计算、瞄准高度循环 |
| [ArmoredSightOverlay.cs](../Content.CMU/ArmoredWarfare/Client/ArmoredSightOverlay.cs) | 岗位视野扇区、清晰/模糊距离、炮手准星清晰孔 |
| [ArmoredLookSystem.cs](../Content.CMU/ArmoredWarfare/Client/ArmoredLookSystem.cs) | 驾驶/炮手/车长的视野方向 |
| [ArmoredCompassOverlay.cs](../Content.CMU/ArmoredWarfare/Client/ArmoredCompassOverlay.cs) | 方位罗盘、散布圆、瞄准状态、高度与支援点数 |
| [ArmoredHitCamOverlay.cs](../Content.CMU/ArmoredWarfare/Client/ArmoredHitCamOverlay.cs) | 命中回放面板与结果颜色 |
| [CommanderSupport.cs](../Content.CMU/ArmoredWarfare/Shared/CommanderSupport.cs) | 支援动作定义、点数常量、目标同地图校验 |
| [ArmoredCommanderSupportSystem.cs](../Content.CMU/ArmoredWarfare/Server/ArmoredCommanderSupportSystem.cs) | 技能发放、点数恢复、观察窗判定、支援选点与生成 |
| [SharedMortarSystem.CommanderSupport.cs](../Content.CMU/ArmoredWarfare/Shared/SharedMortarSystem.CommanderSupport.cs) | 车长支援弹的 4 秒落地、2 秒落点警告计时 |
| [armored_sight.swsl](../Content.CMU/ArmoredWarfare/Resources/Textures/CMU14/ArmoredWarfare/armored_sight.swsl) | 视野遮罩与模糊着色器 |

## 9. 图片与素材来源

本文使用的坦克、弹药和物品图标全部来自仓库中的 RSI 精灵，由这些图层按游戏原型的组合方式合成排版：

| 图片 | 代码库素材 |
|---|---|
| `hero.png`、`tank-m34a2.png` | `Resources/Textures/_RMC14/Structures/Vehicles/tank.rsi`：`tank_base`、`ballistic_armor_0`、`tank_turret_0`、`ltb_cannon_0`、`wheels_1` |
| `tank-cheetah.png` | `Resources/Textures/_RMC14/Structures/Vehicles/spptank.rsi`：`tank_base`、`reactive_armor_0`、`tank_turret_0`、`railgun_0`、`wheels_1` |
| `tank-fv150.png` | `Content.CMU/Resources/Textures/CMU14/Structures/vehicles/fv150/exterior.rsi`：`tank_base`、`tank_turret_0`、`heavy_autocannon_0`、`wheels_1` |
| `ammo-apfsds.png`、`ammo-heat.png`、`ammo-hesh.png`、`ammo-he.png` | `Content.CMU/Resources/Textures/CMU14/Structures/vehicles/ammo/vehicles.rsi`：`lbtshell_apfsds`、`lbtshell_heat`、`lbtshell_hesh`、`lbtshell_he` |
| `support-artillery.png`、`support-illumination.png`、`support-smoke.png` | `Resources/Textures/_RMC14/Objects/Weapons/mortar.rsi`：`mortar_ammo_he`、`mortar_ammo_flr`、`mortar_ammo_smk` |
| `icon-armor.png` | `Resources/Textures/_RMC14/Structures/Vehicles/hardpoints/tank.rsi`：`ballistic_armor` |
| `icon-pamphlet.png` | `Resources/Textures/_RMC14/Objects/Misc/pamphlets.rsi`：`pamphlet_written` |

图片的深色卡片、标题文字和边框是文档排版层；坦克和物品本体均来自以上代码库精灵。

## 10. 状态备注

- 本文对应工作区当前源码状态；截至整理时，本轮装甲数值、车长支援、驾驶员 90° 视野等改动仍在工作区中，未有证据表明服务器或客户端已重新构建并实机验证。
- 文中的等效装甲和击穿/勉强/未击穿结果来自对源码公式的直接计算（四舍五入到小数点后一位），用于帮助理解规则；由于入射角、炮塔朝向、装甲板是否完整都会改变实际结果，实机结果会随姿态变化。
- 如果后续调整 `armored_warfare.yml` 或 `CommanderSupportRules` 等常量，请同步更新本文相关表格。
