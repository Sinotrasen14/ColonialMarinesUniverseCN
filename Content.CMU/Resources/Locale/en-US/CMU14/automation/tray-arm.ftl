ent-CMUTrayArmHarvester = 收割臂
    .desc = 朝左或朝右工作，处理该侧 3x3 范围内的水培托盘，最远可达三格，每次处理一个托盘。它会收割成熟的植物、清除枯死的植物，并将产物保留供机械臂取走。它不会动自动托盘。需要供电。用扳手将其固定或移动；右键点击可将其转向另一侧。
ent-CMUTrayArmPlanter = 播种臂
    .desc = 朝左或朝右工作，处理该侧 3x3 范围内的水培托盘，最远可达三格，每次处理一个托盘。它会从种子槽中取出一包种子，种入空托盘。它不会动自动托盘。可手动或使用机械臂装填。需要供电。用扳手将其固定或移动；右键点击可将其转向另一侧。
cmu-tray-arm-examine-harvest = 收割位于{ $side }侧 3x3 范围内的水培托盘，最远可达三格，并将产物保留供其后方机械臂取走。
cmu-tray-arm-examine-plant = 在位于{ $side }侧 3x3 范围内的水培托盘中播种种子包，最远可达三格。
cmu-tray-arm-examine-filter = 它只播种 { $count ->
    [one] 一个物种
   *[other] { $count } 个物种
    }。
cmu-tray-arm-verb-filter-add = 播种此物种
cmu-tray-arm-verb-filter-clear = 清除种子过滤器
cmu-tray-arm-filter-added = 播种臂现在将播种 { $seed }。
cmu-tray-arm-filter-cleared = 播种臂将重新播种任意种子。
cmu-tray-arm-verb-take-seeds = 取出种子包