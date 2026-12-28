cmu-nw-title = 核战 · Nuclear War
cmu-nw-description = 在殖民地地表争夺三台磁盘打印机。每台需完成五轮 90 秒防守，集齐磁盘后开启八分钟最终倒计时。
cmu-nw-start = 核战行动开始。战术地图上的彩色软盘图标为磁盘打印机（一台在洞穴，两台在室外），运行时闪烁，上方五格显示打印进度；打印出的磁盘不会显示在地图上。核弹位于另一处洞穴，图标在倒计时中闪烁。终端无需维修，但所在区域必须有电。人类需在终端界面逐次运行五个 90 秒阶段，打印三张磁盘并插入核弹。异形可空手干扰运行中的终端。
cmu-nw-Red = 红
cmu-nw-Green = 绿
cmu-nw-Blue = 蓝
cmu-nw-row = { $color }盘  { $done }/{ $total }  { $state }
cmu-nw-repair-weld = 维修 1/3 · 使用点燃的焊枪
cmu-nw-repair-screw = 维修 2/3 · 使用螺丝刀
cmu-nw-repair-wrench = 维修 3/3 · 使用扳手
cmu-nw-stage-reward = { $status } 政府军后勤已获得 { $amount } 点。
cmu-nw-drill-start = 地表发现 { $count } 座损坏的钻井，位置见战术地图。修复后每分钟为政府军后勤提供资金，洞穴内的二级钻井收益更高。钻井运行时地图图标闪烁，异形可将其破坏。
cmu-nw-drill-running = 钻井运行中。
cmu-nw-drill-broken = 钻井被破坏，已停止运行！
cmu-nw-drill-paid = 政府军后勤已获得 ${ $amount }。
cmu-nw-drill-examine = 运行时每分钟提供 [color=gold]${ $income }[/color]。
cmu-nw-ready = 等待启动
cmu-nw-print = 可打印
cmu-nw-replace = 可补打
cmu-nw-issued = 运送中
cmu-nw-submitted = 已插入
cmu-nw-inserted = 磁盘已插入核弹。
cmu-nw-missing = 尚未插入红、绿、蓝三张磁盘。
cmu-nw-final = 核弹已启动，倒计时开始！剩余 8 分钟。异形可在核弹处空手持续干扰 18 秒以拆除核弹、停止倒计时，移动或受伤会中断干扰。
cmu-nw-reversed = 异形拆除了核弹，倒计时已停止！磁盘仍在核弹内，政府军可在控制面板重新启动，需再坚守 8 分钟。
cmu-nw-hive = 每 15 分钟进行一次生物扫描。异形请在 5 分钟内建立蜂巢。幼虫补充速度取决于地面活跃政府军人数、双方人数比例和蜂巢建筑数量。地下幼虫储备达到 5 只时暂停补充。失去所有核心和蜂巢塔、且没有被腐化的反应堆时，有 5 分钟重建时间。
cmu-nw-collapse-start = 蜂巢失去支撑，将在 5 分钟后崩溃！异形重建核心或蜂巢塔，或腐化一台反应堆，即可阻止崩溃。
cmu-nw-collapse-stop = 蜂巢已恢复，崩溃倒计时取消。
cmu-nw-collapse-timer = 蜂巢崩溃  { $time }
cmu-nw-collapse-win = 蜂巢崩溃，人类胜利！
cmu-nw-wipe = 异形全灭，人类胜利！
cmu-nw-timer = 核弹倒计时  { $time }
cmu-nw-victory = 核弹已引爆，人类胜利！
cmu-nw-detonated-continue = 核弹已引爆，政府军完成核爆任务。回合继续！
cmu-nw-defeat = 政府部队全灭，异形胜利！
cmu-nw-draw = 双方全灭，平局。
cmu-nw-map-error = 无法加载核战地图的地表或点位，核战回合中止。

# Control panels
cmu-nw-ui-bomb-title = 核弹控制面板
cmu-nw-ui-bomb-heading = 核裂变爆炸物
cmu-nw-ui-bomb-status = 授权 { $disks }/3 · { $anchor } · { $safety }
cmu-nw-ui-anchored-short = 已固定
cmu-nw-ui-loose-short = 未固定
cmu-nw-ui-safe-short = 保险开启
cmu-nw-ui-unsafe-short = 保险关闭
cmu-nw-ui-tag-locked = 未授权
cmu-nw-ui-tag-ready = 已授权
cmu-nw-ui-tag-armed = 倒计时
cmu-nw-ui-timer = 剩余时间
cmu-nw-ui-disks = 授权磁盘
cmu-nw-ui-disk-name = { $color }色磁盘
cmu-nw-ui-disk-in = 已插入
cmu-nw-ui-disk-out = 空槽
cmu-nw-ui-insert = 插入
cmu-nw-ui-eject = 弹出
cmu-nw-ui-controls = 控制
cmu-nw-ui-anchor = 固定
cmu-nw-ui-unanchor = 解除固定
cmu-nw-ui-safety-disable = 关闭保险
cmu-nw-ui-safety-enable = 开启保险
cmu-nw-ui-start = 启动
cmu-nw-ui-confirm = 确认启动？
cmu-nw-ui-hint-disks = 手持对应颜色的磁盘按"插入"。集齐三张后解锁控制。
cmu-nw-ui-hint-anchor = 拖到目标位置后按"固定"。
cmu-nw-ui-hint-safety = 关闭保险后即可启动。
cmu-nw-ui-hint-start = 准备就绪。启动后需坚守 8 分钟。
cmu-nw-ui-hint-armed = 倒计时进行中，控制已锁定。
cmu-nw-ui-locked = 倒计时进行中，控制已锁定。
cmu-nw-ui-need-disk = 需要手持{ $color }色授权磁盘。
cmu-nw-ui-need-anchor = 核弹必须先固定。
cmu-nw-ui-need-safety = 保险仍然开启。
cmu-nw-ui-anchored = 固定螺栓滑出，将核弹锁在地面上。
cmu-nw-ui-unanchored = 固定螺栓缩回，核弹可以拖动了。
cmu-nw-ui-bad-site = 核弹只能固定在殖民地地面上。
cmu-nw-ui-safety-on = 核弹保险已开启。
cmu-nw-ui-safety-off = 核弹保险已关闭！
cmu-nw-ui-printer-title = 磁盘打印终端
cmu-nw-ui-printer-heading = { $color }色磁盘打印终端
cmu-nw-ui-printer-sub = 核裂变计时程序 · 授权磁盘生成
cmu-nw-ui-progress = 生成进度
cmu-nw-ui-stages = 已完成阶段 { $done }/{ $total }
cmu-nw-ui-segment-running = 当前阶段剩余 { $time }
cmu-nw-ui-segment-idle = 当前没有运行中的阶段
cmu-nw-ui-run = 继续运行
cmu-nw-ui-print = 打印磁盘
cmu-nw-ui-reprint = 补打磁盘

# Hijack
cmu-nw-hijack-blocked = 地面仍有 { $ground } 名政府军（共 { $total } 名）。地面政府军需少于总数的 { $percent }% 才能劫持。
cmu-nw-hijacked = 运输机遭到劫持！核弹与磁盘打印机已失效，行动转为全面歼灭战。

# Power
cmu-nw-no-power = 断电
cmu-nw-need-power = 终端没有供电，无法运行程序。
cmu-nw-power-lost = 磁盘打印终端因断电而关闭，当前阶段已中止。

# Hive structures and royal resin
cmu-nw-build-title = 蜂巢工程
cmu-nw-build-message = 当前王室树脂：{ $current }。建筑会建在你或女王之眼所在的杂草上。
cmu-nw-build-option = { $name } — { $cost } 王室树脂
cmu-nw-build-too-poor = 王室树脂不足：需要 { $cost }，现有 { $current }。
cmu-xeno-larva-queue-added-full = 你已加入幼虫队列，位置为{ $position }。蜂巢的异形名额已满，有空位时会通知你。
cmu-nw-build-limit = 蜂巢最多同时拥有 { $max } 座{ $name }。
cmu-nw-build-too-close = 离同类建筑太近，至少需要间隔 { $tiles } 格。
cmu-nw-build-done = 已建造{ $name }。
cmu-nw-pheromone-title = 信息素之塔
cmu-nw-pheromone-Recovery = 恢复信息素
cmu-nw-pheromone-Warding = 守护信息素
cmu-nw-pheromone-Frenzy = 狂暴信息素
cmu-nw-reactor-corrupt-verb = 腐化反应堆
cmu-nw-reactor-corrupted = 反应堆被树脂腐化，停止供电！
cmu-nw-reactor-corrupted-examine = [color=purple]它被异形树脂腐化了，正在为蜂巢提供资源。修复后可清除腐化。只有超过两成 GOVFOR 在地面时才会产出。[/color]
cmu-nw-drain-verb = 抽取生命力
cmu-nw-drain-on-fire = 你身上着火了，无法抽取！
cmu-nw-drain-start = 异形张开内颚，开始抽取尸体的生命力！
cmu-nw-drain-done = 你抽干了它的生命力，蜂巢获得 { $amount } 份王室树脂。
cmu-nw-drain-examine = [color=purple]它的生命力已经被抽干了。[/color]
cmu-nw-reactor-cleansed = 反应堆已修复，腐化被清除。

# Admin-only panel controls
cmu-nw-ui-admin = 管理员
cmu-nw-ui-admin-disks = 生成磁盘
cmu-nw-ui-admin-add-minute = +1 分钟
cmu-nw-ui-admin-remove-minute = −1 分钟
cmu-nw-ui-admin-complete = 完成一个阶段
cmu-nw-ui-admin-remove-stage = 总阶段 −1
cmu-nw-ui-admin-add-stage = 总阶段 +1

# In-character warnings to the hive about the bomb's countdown
cmu-nw-xeno-armed = 人类启动了核弹！它会在八分钟后焚毁我们脚下的一切。姐妹们，立刻前往拆除！
cmu-nw-xeno-five = 核弹只剩五分钟就会引爆！所有姐妹立刻前往拆除！
cmu-nw-xeno-one = 核弹只剩一分钟就会引爆！不惜一切代价阻止它！

# In-character income reports, every quarter of an hour
cmu-nw-income-funds = [color=#CECECE][font size=16][bold]APOLLO MK.II - 后勤结算[/bold][/font][/color][color=#FFB454][font size=14]

    过去 { $minutes } 分钟，我部后勤账户共入账 ${ $total }。款项来源如下：
    { $lines }

    个人账户：每人入账 ${ $personal }。

    各单位继续执行任务。[/font][/color]
cmu-nw-income-funds-none = [color=#CECECE][font size=16][bold]APOLLO MK.II - 后勤结算[/bold][/font][/color][color=#FFB454][font size=14]

    过去 { $minutes } 分钟，我部后勤账户没有任何入账。请各单位尽快为后续补给筹措资金。

    个人账户：每人入账 ${ $personal }。[/font][/color]
cmu-nw-income-funds-line = · { $source }：${ $amount }
cmu-nw-income-funds-printer = 磁盘终端数据回传
cmu-nw-income-funds-drill = 钻井矿石出口
cmu-nw-income-funds-cargo = 货物回收出售
cmu-nw-income-funds-cash = 现金上缴
cmu-nw-income-funds-reinforcements = 增援部队经费
cmu-nw-income-funds-intel = 情报换取的拨款
cmu-nw-income-funds-hospital = 医院救治酬金
cmu-nw-income-funds-research = 科研成果奖金
cmu-nw-income-funds-colony = 殖民地拨款
cmu-nw-income-funds-other = 其他拨款
cmu-nw-income-resin = 姐妹们，过去 { $minutes } 分钟里，蜂巢凝聚了 { $total } 份王室树脂。它们来自：
    { $lines }
cmu-nw-income-resin-none = 姐妹们，过去 { $minutes } 分钟里，蜂巢没有凝聚出一滴王室树脂。去扩张蜂巢，让更多幼虫破体而出！
cmu-nw-income-resin-line = · { $source }：{ $amount } 份
cmu-nw-income-resin-passive = 蜂巢自身的滋养
cmu-nw-income-resin-reactor = 被腐化的反应堆
cmu-nw-income-resin-pylon = 蜂巢塔的供给
cmu-nw-income-resin-burst = 破体而出的幼虫
cmu-nw-income-resin-drain = 从尸体抽取的生命力
cmu-nw-income-resin-hijack = 被夺下的铁鸟
