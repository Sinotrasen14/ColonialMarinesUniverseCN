ent-CMUTrayArmHarvester = 机械臂收割机
    .desc = 朝左或朝右，负责这一侧的 3x3 格种植床区域，最多三格，每次一格。收割成熟的植物，清除枯萎的植物，并储存收成，以便由机械臂取走。不会触碰自动种植床。需要供电。用扳手固定或解除固定；通过右键菜单转向另一侧。
ent-CMUTrayArmPlanter = 机械臂播种机
    .desc = 朝左或朝右，负责这一侧的 3x3 格种植床区域，最多三格，每次一格。从自身的种子槽中取出种子包，种入空的种植床。不会触碰自动种植床。可手动装载，或用机械臂装载。需要供电。用扳手固定或解除固定；通过右键菜单转向另一侧。
cmu-tray-arm-examine-harvest = 从 { $side } 的 3x3 格种植床区域收割作物，最多向前三格，并储存起来，以便机械臂从后方取走。
cmu-tray-arm-examine-plant = 向 { $side } 的 3x3 格种植床区域播种种子包，最多向前三格。
cmu-tray-arm-examine-filter = 只播种 { $count ->
    [one] 一种
    [few] { $count } 种
    [many] { $count } 种
   *[other] { $count } 种
    }。
cmu-tray-arm-verb-filter-add = 播种此种类
cmu-tray-arm-verb-filter-clear = 清除种子过滤器
cmu-tray-arm-filter-added = 播种机现在将播种：{ $seed }。
cmu-tray-arm-filter-cleared = 播种机将再次播种任何种子。
cmu-tray-arm-verb-take-seeds = 取出种子包