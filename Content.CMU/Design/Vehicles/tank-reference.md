# CMU 坦克、挂点与弹药总表

范围包括仓库中可生成的坦克家族车体、专用炮塔、可安装挂点、相关弹药和功能性车内装填设备。原型存在与本局能否购买是两件事，实际补给仍取决于模式、阵营目录和地图配置。耐久及容量为原型配置值。

## 车体

| 车体 | 原型 ID | 出厂挂件 | 挂点备注 |
| --- | --- | --- | --- |
| M34A2 朗斯特里特 | `VehicleTank` | 标准炮塔、标准履带 | 装甲、主炮塔、副挂点、支援、履带。标准炮塔的武器槽未预装主炮 |
| M34A2 朗斯特里特「汤谷」 | `VehicleTankPMC` | 汤谷炮塔、标准履带 | 同为坦克家族，炮塔有专用外观 |
| M34E1 装甲工程车 | `VehicleAev` | M17 推土铲、M412C1 超速模块、标准履带 | 仅装甲、支援和履带，无武器挂点。殉爆关闭 |
| UPP 猎豹 2A 轻型坦克 | `VehicleSPPTank` | UPP 炮塔、标准履带。炮塔预装 P-17702、T60P3M | 装甲、炮塔、副挂点及支援槽带 `SPPTank` 兼容标识 |
| UPP 猎豹 2A 轻型指挥坦克 | `VehicleSPPTankCommand` | 继承猎豹 2A 的炮塔、履带和炮塔武器 | 指挥型车体，继承同系列挂点 |
| FV150「霍贝拉」轻型骑兵坦克 | `VehicleTankTWE` | TBA3 炮塔、FV150 履带 | 车体与炮塔走标准坦克家族挂点，另有 TWE 系列武器和支援件 |

[坦克车体与默认挂件原型](../../../Resources/Prototypes/_RMC14/Vehicles/Tank/vehicles.yml)

## 炮塔壳体、武器与弹药

炮塔壳体装在车体主挂点，壳体内另有炮与发射器槽。容量指武器的弹药提供器容量。兼容性需同时满足车体、炮塔槽位及阵营标识。

| 类别 | 名称 | 挂件原型 ID | 耐久 | 容量与补弹 |
| --- | --- | --- | ---: | --- |
| 炮塔 | 标准朗斯特里特炮塔 | `VehicleTankTurret` | 450 | 炮槽、发射器槽 |
| 炮塔 | 汤谷朗斯特里特炮塔 | `VehicleTankTurretPMC` | 450 | 炮槽、发射器槽 |
| 炮塔 | TBA3「Vandeleur」炮塔 | `VehicleTankTurretTWE` | 450 | 炮槽、发射器槽 |
| 炮塔 | UPP 猎豹 2A 炮塔 | `VehicleSPPTankTurret` | 450 | UPP 炮槽、发射器槽，预装 P-17702 和 T60P3M |
| 炮 | 86 mm M32B1 LTB | `VehicleTankLTBCannon` | 550 | 1 发，见主炮弹表的 86 mm 列 |
| 炮 | 20 mm M238E 转管炮 | `VehicleTankLTAAAPMinigun` | 400 | 500 发，20×125 mm APC，`VehicleAmmoBoxLTAA` |
| 炮 | 30 mm XM317 机炮 | `VehicleTankAceAutocannon` | 550 | 40 发 ACE 空爆弹，`VehicleAmmoBoxAceAutocannon` |
| 炮 | 45 mm L26A2 机炮 | `VehicleTankAutocannonTWE` | 500 | 40 发，当前与 XM317 共用 ACE 弹体和补弹箱 |
| 炮 | 20 MW L215A1 重型电激光 | `VehicleTankHeavyElectrolaserTWE` | 500 | 520，弹药原型 `VehicleCartridgeElectrolaser`。未配置同类弹箱补充接口 |
| 炮 | DRG-NF 喷火器 | `VehicleTankDragonFlamer` | 450 | 60，`VehicleAmmoBoxDragonFlameTank` |
| 炮 | UPP 20 mm P-17702 转管炮 | `VehicleUPPTankP17702`、`VehicleSPPTankP17702` | 400 | 500 发，继承 M238E 的 20×125 mm APC 和 LTAA 弹箱。后一 ID 继承同一原型 |
| 炮 | UPP 37 mm D-64TM-RGm「通古斯卡」电磁炮 | `VehicleUPPTankRailgun` | 550 | 1 发，见主炮弹表的 37 mm 列 |
| 发射器 | M4A3R3 喷火器 | `VehicleTankFlamer` | 300 | 液体燃料白名单为 `RMCNapalmUTTank` |
| 发射器 | 30 mm M95C 榴弹发射器 | `VehicleTankGrenadeLauncher` | 500 | 10 发，HEDP、HEFA、WPDP、HIAM，见补弹表 |
| 发射器 | 84 mm MSS 2.4 AC「Lanca」 | `VehicleTankTowLauncher` | 500 | 5 发反装甲弹，`VehicleAmmoBoxRocketLauncher` |
| 发射器 | UPP 84 mm HJ35T | `VehicleUPPTankHJ35TLauncher` | 500 | 5 发，继承 Lanca 的弹药与补弹箱 |
| 机枪 | 10 mm M56C 炮塔机枪 | `VehicleTankM56Cupola` | 350 | 500 发，10×28 mm 普通或曳光弹 |
| 机枪 | 10 mm M56C-2R 双联机枪 | `VehicleTankRERE700` | 350 | 500 发，10×28 mm 普通或曳光弹 |
| 机枪 | 10 mm L98 车体机枪 | `VehicleTankCupolaTWE` | 350 | 500 发，10×28 mm 普通或曳光弹 |
| 机枪 | UPP 7.62 mm T60P3M | `VehicleUPPTankCupola` | 350 | 500 发，7.62×54 mmR 普通或曳光弹 |

[炮塔壳体](../../../Resources/Prototypes/_RMC14/Vehicles/Tank/Hardpoints/hardpoints_base.yml) · [火炮](../../../Resources/Prototypes/_RMC14/Vehicles/Tank/Hardpoints/hardpoints_cannon.yml) · [发射器与机枪](../../../Resources/Prototypes/_RMC14/Vehicles/Tank/Hardpoints/hardpoints_launcher.yml) · [UPP 挂点](../../../Resources/Prototypes/_RMC14/Vehicles/Tank/Hardpoints/spp_hardpoints.yml)

## 主炮弹药

两种口径的对应炮弹共用弹体。表中给出的百分比分别是符合条件的直击坦克车体扣血比例和对应的殉爆判定参数。每枚装填物装 1 发，补给目录另有 16 发同类箱及 86 mm 混装箱。

| 弹种 | 86 mm M32B1 的装填物 | 37 mm 通古斯卡的装填物 | 基础直击伤害及现有特点 |
| --- | --- | --- | --- |
| 脱壳穿甲 | M369 APFSDS · `CMUAmmoBoxLTBCannonAPFSDS` | DM143 KE · `CMUAmmoBoxLTBCannonAPFSDS_UPP` | 穿刺 45，车体 40%，殉爆 20% |
| 聚能破甲 | M320 HEAT · `CMUAmmoBoxLTBCannonHEAT` | DM142 MZ · `CMUAmmoBoxLTBCannonHEAT_UPP` | 穿刺 20、热伤 6，车体 30%，殉爆 15%，附带爆炸 |
| 碎甲 | M342 HESH · `VehicleAmmoBoxLTBCannon` | DM136 QK · `CMUAmmoBoxLTBCannonHESH_UPP` | 钝击 10、穿刺 4、结构 60，车体 10%，殉爆 5%，附带爆炸 |
| 高爆 | M326 HE · `CMUAmmoBoxLTBCannonHE` | DM131 HE-FLAT · `CMUAmmoBoxLTBCannonHE_UPP` | 钝击 6、穿刺 2，附带爆炸和定向破片 |
| 霰弹 | M371 Canister · `CMUAmmoBoxLTBCannonCanister` | DM155 FLAT · `CMUAmmoBoxLTBCannonCanister_UPP` | 穿刺 4，短程宽散布破片 |
| 燃烧 | M402 Napalm · `CMUAmmoBoxLTBCannonNapalm` | DM196 BRAND · `CMUAmmoBoxLTBCannonNapalm_UPP` | 穿刺 4、热伤 6，附带爆炸和黏性火焰 |
| 通用弹药物件 | 86 mm 的通用补弹类型与 HESH 物件共用 ID | `VehicleAmmoBox37mmCannon` | 37 mm 通用单发补弹物件，供电磁炮使用。上面六行是具名弹型 |

[补给箱目录](../../Resources/Prototypes/CMU14/Economy/Catalog/Fills/Crates/vehicle_ammo.yml) · [单发装填物与补弹箱](../../Resources/Prototypes/CMU14/Vehicles/Common/ammo.yml) · [炮弹及终止效果](../../Resources/Prototypes/CMU14/Entities/Weapons/Ammunition/Cartridges/vehicle_tank.yml) · [弹体伤害](../../Resources/Prototypes/CMU14/Entities/Weapons/Ammunition/projectiles.yml)

## 其他补弹物件

| 弹药 | 原型 ID | 每个物件数量 | 适用挂件 |
| --- | --- | ---: | --- |
| 10×28 mm M250V 普通弹 | `VehicleAmmoBoxCupola` | 500 | M56C、M56C-2R、L98 |
| 10×28 mm M250V-T 曳光弹 | `CMUAmmoBoxCupolaTracer` | 500 | 同上 |
| 7.62×54 mmR 7B24MU 普通弹 | `VehicleAmmoBoxCupola_UPP` | 500 | T60P3M |
| 7.62×54 mmR 7BT24MU 曳光弹 | `CMUAmmoBoxCupolaTracer_UPP` | 500 | T60P3M |
| 20×125 mm APC | `VehicleAmmoBoxLTAA` | 500 | M238E、P-17702 |
| ACE 机炮弹 | `VehicleAmmoBoxAceAutocannon` | 40 | XM317、L26A2 |
| 30 mm HEDP | `VehicleAmmoBoxGrenadeLauncher` | 10 | M95C。部分烟幕挂件也配置了这一补弹类型 |
| 30 mm HEFA | `CMUAmmoBoxGrenadeLauncherHEFA` | 10 | M95C，同一榴弹补给组 |
| 30 mm WPDP | `CMUAmmoBoxGrenadeLauncherWPDP` | 10 | M95C，同一榴弹补给组 |
| 30 mm HIAM | `CMUAmmoBoxGrenadeLauncherHIAM` | 10 | M95C，同一榴弹补给组 |
| 反装甲弹箱 | `VehicleAmmoBoxRocketLauncher` | 5 | Lanca、HJ35T。弹箱名写 86 mm，挂件和弹体配置为 84 mm |
| DRG-NF 燃料罐 | `VehicleAmmoBoxDragonFlameTank` | 60 | DRG-NF |
| M4A3R3 液体燃料 | `RMCNapalmUTTank` | 以试剂量计 | M4A3R3 |
| 电激光弹药物件 | `VehicleCartridgeElectrolaser` | 1 | L215A1 的弹药提供器 |
| 车载照明弹箱 | `VehicleAmmoBoxFlareLauncher` | 10 | M74A1、DM26 |
| 独立车载烟幕箱 | `VehicleAmmoBoxSmokeLauncher` | 6 | 有独立补弹类型的共享物件。本表的坦克烟幕挂件当前声明的是榴弹补弹组 |

名称含 RE700 的 `VehicleAmmoBoxRERotaryCannon` 是独立的 20 mm 弹箱。坦克挂件 `VehicleTankRERE700` 当前定义为 M56C-2R 双联机枪，补充 10×28 mm 炮塔机枪弹。

[CMU 补弹原型](../../Resources/Prototypes/CMU14/Vehicles/Common/ammo.yml) · [共享烟幕与照明弹箱](../../../Resources/Prototypes/_RMC14/Vehicles/Common/ammo.yml)

## 装甲、履带与支援配件

| 类别 | 配件 | 原型 ID | 耐久 | 说明 |
| --- | --- | --- | ---: | --- |
| 装甲 | M12B 弹道装甲 | `VehicleTankArmorBallistic` | 1,000 | 正面装甲挂件 |
| 装甲 | M12C 抗冲击装甲 | `VehicleTankArmorConcussive` | 1,000 | 正面装甲挂件，爆炸系数 0.5 |
| 装甲 | M12AR 抗腐蚀装甲 | `VehicleTankArmorCaustic` | 1,000 | 正面装甲挂件 |
| 装甲 | M16P「Paladin」 | `VehicleTankArmorPaladin` | 1,000 | 正面装甲挂件，爆炸系数 0.5 |
| 装甲 | UPP FY-17「Huanji」反应装甲 | `VehicleUPPTankReactiveArmor` | 1,000 | UPP 装甲槽 |
| 履带 | 标准履带 | `VehicleTankTreads` | 300 | 朗斯特里特、猎豹 2A 和工程车的出厂件 |
| 履带 | FV150 履带 | `VehicleTankTreadsTWE` | 300 | FV150 的出厂件 |
| 履带 | 加强履带 | `VehicleTankReinforcedTreads` | 500 | 坦克履带槽 |
| 支援 | AN/VSG-21 预警阵列 | `VehicleTankWarningArray` | 250 | 传感支援 |
| 支援 | M412C1 超速模块 | `VehicleTankOverdriveEnhancer` | 250 | 行驶支援 |
| 支援 | M157A1 烟幕发射器 | `VehicleTankRocketLauncher` | 100 | 容量 6，初始弹体 `RMC40MMGrenadeM74AGMSVehicle`，补弹键 `VehicleAmmoBoxGrenadeLauncher` |
| 支援 | L-39T 烟幕发射器 | `VehicleTankRocketLauncherTWE` | 250 | 容量 6，烟幕弹体和补弹键同 M157A1 |
| 支援 | M74A1 照明弹模块 | `VehicleTankFlareModule` | 500 | 容量 10，车载照明弹箱 |
| 支援 | AN/VSG-5 火炮支援模块 | `VehicleTankArtilleryModule` | 250 | 支援挂件，无独立弹仓 |
| 支援 | L15A1 火炮支援模块 | `VehicleTankArtilleryModuleTWE` | 250 | 支援挂件，无独立弹仓 |
| 支援 | M17 推土铲 | `VehicleTankSnowplow` | 350 | M34E1 用作出厂件时装在前部装甲槽 |
| 支援 | L5C1 推土铲 | `VehicleTankSnowplowTWE` | 250 | TWE 支援挂件 |
| 支援 | UA 车载旗帜 | `VehicleTankMountedFlag` | 350 | 旗帜挂件 |
| 支援 | UPP DM25「Pokrov」烟幕发射器 | `VehicleUPPTankRocketLauncher` | 100 | 容量 6，烟幕弹体和补弹键同 M157A1 |
| 支援 | UPP DM26「Lux-Fackel」照明弹发射器 | `VehicleUPPTankFlareModule` | 500 | 容量 10，车载照明弹箱 |
| 支援 | UPP Type 96L「Erduo」预警阵列 | `VehicleUPPTankWarningArray` | 250 | UPP 传感支援 |
| 支援 | UPP Type 5D「Xigai」超速模块 | `VehicleUPPTankOverdriveEnhancer` | 250 | UPP 行驶支援 |
| 支援 | UPP Type 11P「Yanjing」火炮支援模块 | `VehicleUPPTankArtilleryModule` | 250 | UPP 支援挂件，无独立弹仓 |

[装甲挂件](../../../Resources/Prototypes/_RMC14/Vehicles/Tank/Hardpoints/hardpoints_armor.yml) · [支援挂件](../../../Resources/Prototypes/_RMC14/Vehicles/Tank/Hardpoints/hardpoints_support.yml) · [阵营配件补给箱](../../Resources/Prototypes/CMU14/Economy/Catalog/Fills/Crates/vehicle_parts.yml)

## 车内功能件与地图残骸

| 类型 | 原型 ID | 用途 |
| --- | --- | --- |
| 标准坦克弹药装载器 | `VehicleTankAmmoLoader` | 车内挂点装填 |
| UPP 坦克装填器与储弹柜 | `VehicleSPPTankAmmoLoader`、`VehicleSPPTankAmmoStorage` | UPP 车内装填与储弹 |
| 地图残骸 | `RMCPropTyrargoVehicleTankDestroyed`、`RMCPropTyrargoVehicleTankTurret`、`RMCPropTyrargoVehicleTankGLDestroyed`、`RMCPropTyrargoVehicleTankBarrelDestroyed` | Tyrargo 地图上的朗斯特里特残骸、炮塔、榴弹发射器与炮管道具 |

[标准车内设备](../../../Resources/Prototypes/_RMC14/Vehicles/Tank/interiors.yml) · [UPP 车内设备](../../../Resources/Prototypes/_RMC14/Vehicles/Tank/spp_interiors.yml) · [地图残骸原型](../../../Resources/Prototypes/_RMC14/Entities/Structures/vehicles_tyrargo.yml)
