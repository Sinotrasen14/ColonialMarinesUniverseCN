au14-fluid-pipe-empty = 它是空的。
au14-fluid-pipe-examine = 输送 { $fluid }，填充度为 { $percent }%。
au14-fluid-tank-empty = 里面没有储存任何东西。
au14-fluid-tank-examine = 储存 { $amount }（{ $fluid }），总容量为 { $capacity }。


au14-fluid-port-water_in = 水输入口
au14-fluid-port-water_out = 水输出口
au14-fluid-port-slag_in = 炉渣输入口
au14-fluid-port-slag_out = 炉渣输出口
au14-fluid-port-liquid_in = 输入口
au14-fluid-port-liquid_out = 输出口
au14-fluid-port-hot_in = 物质输入口
au14-fluid-port-coolant_in = 冷却剂输入口

au14-fluid-ports-title = 哪个端口？
au14-fluid-ports-hint = 选择要连接管道的端口。已经连接管道的端口会断开连接。
au14-fluid-ports-in = 输入口
au14-fluid-ports-out = 输出口
au14-fluid-ports-joined = 这根管道
au14-fluid-ports-taken = 已占用

au14-window-storage-empty = 没有储存任何东西。

au14-condenser-title = 冷凝器
au14-condenser-material = 材料
au14-condenser-status-working = 冷凝中：{ $percent }%
au14-condenser-status-idle = 空闲
au14-condenser-examine-electric = 由电网供电，将液体凝固成块（{ $percent }%）。
au14-condenser-examine-brass = 不需要能量，只需稳定的冷却剂供应（{ $percent }%）。

au14-fluid-poured-in = 你向桶中倒入 { $amount }。
au14-fluid-nothing-poured = 没有倒入任何东西：桶已满或手中没有可倒的液体。
au14-fluid-verb-draw = 将液体装入容器
au14-fluid-barrel-empty = 没有可装的：里面是空的。
au14-fluid-no-room = 容器里没有空间了。
au14-fluid-drawn = 你装取了 { $amount }（{ $fluid }）。

au14-steam-port-examine = 与其相连的管道中有 { $moles } 摩尔蒸汽，压力为 { $pressure } 千帕。
au14-window-steam-gauge = { $moles } 摩尔，{ $pressure } 千帕

reagent-name-au14-slag = 炉渣
reagent-desc-au14-slag = 熔炼后留下的熔融废料。

au14-fluid-pipe-picked = 你选中了一根管道。用螺丝刀点击机械或其他管道即可连接。
au14-fluid-pipe-put-down = 你放下了管道。
au14-fluid-link-pick-pipe = 请先用螺丝刀点击一根管道。
au14-fluid-link-wrong-kind = 这些管道输送的物质不同。
au14-fluid-link-too-far = 它们相距太远了。
au14-fluid-link-made = 你连接了管道。
au14-fluid-link-removed = 你断开了它们的连接。
au14-fluid-link-made-port = 你将管道连接到端口：{ $port }。
au14-fluid-link-no-port = 这个机械没有可供该管道所输送物质的空闲输入口或输出口。

au14-boiler-title = 锅炉
au14-boiler-status-burning = 火在燃烧
au14-boiler-status-cold = 火已熄灭
au14-boiler-examine-burning = 里面的火在燃烧。
au14-boiler-examine-cold = 里面的火没有燃烧。

au14-generator-examine-running = 它正在旋转并产生能量。
au14-generator-examine-idle = 它静止不动：没有蒸汽。


au14-steam-smelter-title = 蒸汽熔炉
au14-steam-smelter-examine-working = 运行中：{ $percent }%。
au14-steam-smelter-examine-idle = 空闲：需要材料、蒸汽、产物空间和炉渣空间。
au14-steam-smelter-steam-regulator = 蒸汽：{ $percent }%
au14-steam-smelter-slag-regulator = 炉渣排放：{ $percent }%

ent-RUMCMachineSteamPress = 蒸汽压机
    .desc = 以蒸汽驱动的重型压机。将带有蒸汽的气体管道连接到它上面。
ent-RUMCMachineSteamGrinder = 蒸汽粉碎机
    .desc = 以蒸汽而非电力驱动的粉碎机。将带有蒸汽的气体管道连接到它上面。
ent-RUMCBrassPipe = 黄铜管道
    .desc = 用于液体的黄铜管道。可输送任何液体，一次一种，相邻管道会缓慢传递。用螺丝刀连接到机械：先点管道，再点机械。
ent-RUMCSteelPipe = 钢制管道
    .desc = 用于液体的钢制管道。可输送任何液体，一次一种，相邻管道会缓慢传递。用螺丝刀连接到机械：先点管道，再点机械。
ent-RUMCBrassPipeDown = 向下黄铜管道
    .desc = 穿过地板向下的黄铜管道：其中的液体会流入下一层同一位置的管道。
ent-RUMCSteelPipeDown = 向下钢制管道
    .desc = 穿过地板向下的钢制管道：其中的液体会流入下一层同一位置的管道。
ent-RUMCSlagChunk = 炉渣
    .desc = 凝固的炉渣块。
ent-RUMCMachineBoiler = 锅炉
    .desc = 将煤、焦炭、木板或树枝放入炉膛，通过管道供水，它会在相连的气体管道中把水变成蒸汽。
ent-RUMCMachineSteamGenerator = 蒸汽发电机
    .desc = 由蒸汽驱动的发电机。连接带有蒸汽的气体管道和高压电缆，只要有蒸汽它就会产生能量。
ent-RUMCMachineBrassPump = 黄铜水泵
    .desc = 缓慢抽水并将其送入管道的黄铜泵。
ent-RUMCMachineSteelPump = 钢制水泵
    .desc = 钢制泵：抽水速度是黄铜泵的两倍，容量也是两倍，并将水送入管道。
ent-RUMCFluidBarrel = 黄铜液体桶
    .desc = 容量一万升的桶，可接收任何液体。将容器倒入其中，用手中的容器右键装取，或用螺丝刀将管道连接到输入口和输出口。
ent-RUMCMachineCondenser = 冷凝器
    .desc = 由电网供电。一侧输入物质，另一侧输入冷却剂，槽中放入材料后物质会凝固成块。炉渣用水冷却。
ent-RUMCMachineBrassCondenser = 黄铜冷凝器
    .desc = 不消耗能量也不消耗蒸汽，但需要稳定的冷却剂供应。一侧输入物质，另一侧输入冷却剂，槽中放入材料后物质会凝固成块。炉渣用水冷却。
ent-RUMCMachineSteamSmelter = 蒸汽熔炉
    .desc = 以蒸汽驱动的黄铜熔炉，没有温度调节器，也没有自己的配方：放入三锭模具和对应数量的矿石，它会产出三个锭，并留下炉渣，炉渣通过液体管道排出。
ent-RUMCMoldIngots = 三锭模具
    .desc = 带有三个锭槽的板。与三锭矿石一起放入蒸汽熔炉后，可一次浇铸三个锭。

ent-RUMCBrassPartsItem = 黄铜零件
    .desc = 小型锻造黄铜零件：齿轮、衬套和接头。每个黄铜机械都用它们组装。
ent-RUMCBrassGasPipeBase = 黄铜气体管道
    .desc = 黄铜制气体管道。可容纳气体，蒸汽通过它的方式与钢制管道相同。
ent-RUMCBrassGasPipeHalf = 黄铜气体管道
    .suffix = 端头
    .desc = 黄铜制气体管道。可容纳气体，蒸汽通过它的方式与钢制管道相同。
ent-RUMCBrassGasPipeStraight = 黄铜气体管道
    .suffix = 直管
    .desc = 黄铜制气体管道。可容纳气体，蒸汽通过它的方式与钢制管道相同。
ent-RUMCBrassGasPipeBend = 黄铜气体管道
    .suffix = 弯头
    .desc = 黄铜制气体管道。可容纳气体，蒸汽通过它的方式与钢制管道相同。
ent-RUMCBrassGasPipeTJunction = 黄铜气体管道
    .suffix = 三通
    .desc = 黄铜制气体管道。可容纳气体，蒸汽通过它的方式与钢制管道相同。
ent-RUMCBrassGasPipeFourway = 黄铜气体管道
    .suffix = 四通
    .desc = 黄铜制气体管道。可容纳气体，蒸汽通过它的方式与钢制管道相同。

ent-RUMCMachineSteelBoiler = 钢制锅炉
    .desc = 钢制锅炉。将煤、焦炭、木板或树枝放入燃料槽并通过管道供水：它会在与其相连的气体管道中把水变成蒸汽。
ent-RUMCMachineIndustrialSteamGenerator = 工业蒸汽发电机
    .desc = 由蒸汽驱动的灰色发电机，用于工业：用同样的蒸汽产生普通蒸汽发电机两倍的能量。将带有蒸汽的气体管道和高压电缆连接到它上面。
ent-RUMCMachineIndustrialSteamDrill = 工业蒸汽钻机
    .desc = 以蒸汽驱动的灰色钻机。将带有蒸汽的气体管道连接到它上面，将其放置在矿床上，它就会从矿床中开采矿石。
ent-RUMCMachineIndustrialSolidFuelPress = 工业固体燃料压机
    .desc = 以木材而非电力驱动的重型灰色压机，由机身零件组装而成。打开它，放入木板作为燃料，插入模具和一至两个锭，它就会将它们压制成零件。
ent-RUMCMachineIndustrialSteamGrinder = 工业蒸汽粉碎机
    .desc = 以蒸汽驱动的灰色粉碎机，由机身零件组装而成。将带有蒸汽的气体管道连接到它上面，它会一次性粉碎其槽中的所有物品。
ent-RUMCMachineIndustrialCondenser = 工业冷凝器
    .desc = 不需要供电的钢制冷凝器，只需持续供应冷却液。液体从一个输入口进入，冷却剂从另一个输入口进入，如果槽中放入材料，液体会凝固成硬块。炉渣用水冷却。
ent-RUMCMachineIndustrialSteamExtractor = 工业蒸汽提取器
    .desc = 以蒸汽驱动的灰色提取器，由机身零件组装而成。从木材中压出树脂，并将树脂转化为生橡胶，在同样蒸汽下速度是黄铜提取器的两倍。将带有蒸汽的气体管道连接到它上面。
ent-RUMCMachineIndustrialSteamPress = 工业蒸汽压机
    .desc = 以蒸汽驱动的重型灰色压机。将带有蒸汽的气体管道连接到它上面，插入模具和一至两个锭，它就会将它们压制成型。
ent-RUMCMachineIndustrialSteamSmelter = 工业蒸汽熔炉
    .desc = 以蒸汽驱动的灰色熔炉。它没有恒温器，也没有自己的配方：放入三锭模具和对应数量的矿石，它会熔炼出三个锭。不留下炉渣。
ent-RUMCCrateIndustryStart = 工业起步箱
    .desc = 封存的箱子，装有工业起步所需的一切：钢制泵和管道、钢制锅炉、工业蒸汽发电机、钻机、压机和熔炉，以及两个模具。用撬棍打开。