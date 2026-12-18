cmu-slot-machine-title = 老虎机
cmu-slot-machine-unpowered = {CAPITALIZE(THE($machine))}没有通电！
cmu-slot-machine-already-spinning = {CAPITALIZE(THE($machine))}已经在转动了！
cmu-slot-machine-insufficient = {CAPITALIZE(THE($machine))}闪烁着余额不足！
cmu-slot-machine-cash-inserted = 已投入 ${$amount}。
cmu-slot-machine-pull = {CAPITALIZE(THE($user))}拉下拉杆，{THE($machine)}开始转动！
cmu-slot-machine-win = {CAPITALIZE(THE($machine))}叮咚作响：{$hand}！{$chips} 筹码 × {$mult} 倍率，赢得 ${$amount}！
cmu-slot-machine-jackpot = {CAPITALIZE(THE($machine))}说道：“头奖！你赢了 {$amount} 美元！”
cmu-slot-machine-lose = 运气不佳！
cmu-slot-machine-cash-out = 兑现
cmu-slot-machine-spin = 转动（${$price}）
cmu-slot-machine-spin-unpowered = 无电力

cmu-slot-machine-ui-jackpot = 头奖：${$amount}
cmu-slot-machine-ui-balance = 余额：${$amount}
cmu-slot-machine-ui-pool = 奖池：${$amount}
cmu-slot-machine-ui-stats = {$plays} 次游玩，{$jackpots} 次头奖
cmu-slot-machine-ui-spinning = 转动中……
cmu-slot-machine-ui-ready = 投入美元
cmu-slot-machine-ui-line = 第 {$line} 线：{$chips} × {$mult}
cmu-slot-machine-ui-lines = {$count} {$count ->
    [one] 条线
   *[other] 条线
}得分，{$score} 分
cmu-slot-machine-ui-payout = + ${$amount}
cmu-slot-machine-ui-jackpot-hit = 头奖！
cmu-slot-machine-ui-hands = 牌型
cmu-slot-machine-ui-symbols = 符号
cmu-slot-machine-ui-rules = 五条线：3 行和 2 个 V 形。得分 = 筹码 × 倍率，赔付 ÷ {$divisor}。中间行出现五个 7 即中头奖。

cmu-slot-hand-five = 五条
cmu-slot-hand-four = 四条
cmu-slot-hand-full-house = 葫芦
cmu-slot-hand-flush = 同花
cmu-slot-hand-three = 三条
cmu-slot-hand-none = 运气不佳

cmu-slot-symbol-lemon = 柠檬
cmu-slot-symbol-star = 星星
cmu-slot-symbol-bomb = 炸弹
cmu-slot-symbol-biohazard = 生物危害
cmu-slot-symbol-gold = 黄金
cmu-slot-symbol-diamond = 钻石
cmu-slot-symbol-apple = 苹果
cmu-slot-symbol-seven = 七
cmu-slot-symbol-dollar = 美元

cmu-slot-machine-panel-closed = {CAPITALIZE(THE($machine))}的维护面板被螺丝拧紧了。
cmu-slot-machine-panel-opened = 你拧开了{THE($machine)}的维护面板。
cmu-slot-machine-panel-closed-now = 你把{THE($machine)}的维护面板拧紧了。
cmu-slot-machine-already-hacked = {CAPITALIZE(THE($machine))}的转轮已经被做过手脚了。
cmu-slot-machine-hacked = 你摆弄了{THE($machine)}的转轮控制器。赔率感觉友好多了。
cmu-slot-machine-hack-reset = 你重置了{THE($machine)}的转轮控制器。
cmu-slot-machine-not-owner = 你不拥有{THE($machine)}。
cmu-slot-machine-claimed = 你将{THE($machine)}登记在自己名下。
cmu-slot-machine-deposit-no-cash = 请拿着你想加入头奖的现金。
cmu-slot-machine-deposit = 已向头奖加入 ${$amount}。

cmu-slot-machine-owner-controls = 管理老虎机
cmu-slot-machine-owner-title = 老虎机管理
cmu-slot-machine-owner-claim = 认领
cmu-slot-machine-owner-colony = 归殖民地行政机构所有。
cmu-slot-machine-owner-unclaimed = 未认领。殖民地或 Neroid 帮派成员可以认领这台机器。
cmu-slot-machine-owner-private = 归 {$name} 所有。
cmu-slot-machine-owner-price = 转动价格（$）：
cmu-slot-machine-owner-set = 设置
cmu-slot-machine-owner-deposit = 将手持现金加入头奖
cmu-slot-machine-owner-hacked = 转轮控制器已被篡改！
cmu-slot-machine-owner-not-hacked = 转轮控制器未被改动。
cmu-slot-machine-owner-reset-hack = 重置控制器
cmu-slot-machine-owner-symbols = 符号
cmu-slot-machine-owner-keep-picture = 保留图片
cmu-slot-machine-owner-name = 符号名称
cmu-slot-machine-owner-chips = 筹码：
cmu-slot-machine-owner-apply = 应用
cmu-slot-machine-owner-jackpot-symbol = 中间行出现五个此符号即中头奖。
cmu-slot-machine-examine-panel-open = [color=yellow]它的维护面板已被拧开，露出了转轮控制器。[/color]
cmu-slot-machine-deposit-pool = 已向奖池加入 ${$amount}。
cmu-slot-machine-withdraw = 你从机器中取出了 ${$amount}。
cmu-slot-machine-relinquished = 你放弃了{THE($machine)}的所有权。
cmu-slot-machine-owner-deposit-pool = 将手持现金加入奖池
cmu-slot-machine-owner-withdraw = 取出所有钱
cmu-slot-machine-owner-withdraw-amount = 取出所有钱（${$amount}）
cmu-slot-machine-owner-relinquish = 放弃所有权

cmu-flatpack-restricted = 你不知道如何组装这个平板包装。
cmu-slot-machine-examine = 拉一次花费 ${$price}。余额：${$balance}。头奖奖金：${$jackpot}。每 {$divisor} 分赔付 $1。使用机器转动，或右键点击兑现。
cmu-slot-machine-points-per-dollar = 每美元得分点数（1-100）
cmu-slot-machine-jackpot-percent = 头奖赔付比例（0-100%）
cmu-slot-machine-search = 按名称查找玩家
cmu-slot-machine-ledger-total = 机器总计：{$spins} 次转动，{$jackpots} 次头奖，下注 ${$wagered}，赔付 ${$paid}
cmu-slot-machine-ledger-player = {$name}：{$spins} 次转动，{$jackpots} 次头奖，下注 ${$wagered}，赔付 ${$paid}，净额 ${$net}
cmu-slot-machine-no-players = 没有匹配的玩家。