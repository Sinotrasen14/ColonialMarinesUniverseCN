cmu-req-stock-console-window-title = 补给库存
cmu-req-stock-console-refresh-button = 刷新
cmu-req-stock-console-summary = {$vendors} {$vendors ->
    [one] 个供应商
   *[other] 个供应商
}，{$items} 件物品，{$empty} 件缺货
cmu-req-stock-console-no-vendors = 本船上未找到自动补给供应商。
cmu-req-stock-console-unlimited = 无限
cmu-req-stock-console-amount = 剩余 {$amount}
cmu-req-stock-console-search = 搜索
cmu-req-stock-console-of-max = 共 {$max}
cmu-req-stock-console-heading = 军需补给库存
cmu-req-stock-console-search-placeholder = 搜索物品...
cmu-req-stock-console-low-only = 仅显示低库存
cmu-req-stock-console-footer = 本舰自动军需贩卖机的实时库存。物品库存不足初始量的四分之一时将显示为库存告急。
cmu-req-stock-console-tag-out = { $count } 项缺货
cmu-req-stock-console-tag-low = { $count } 项库存不足
cmu-req-stock-console-tag-ok = 全部有货
cmu-req-stock-console-status-ok = 充足
cmu-req-stock-console-status-low = 告急
cmu-req-stock-console-status-out = 缺货
cmu-req-stock-console-order-heading = 订货单
cmu-req-stock-console-order-empty = 在免费物品上使用“+”将其加入订货单。
cmu-req-stock-console-order-hint = 打印后请让军需处盖上“批准”章。
cmu-req-stock-console-order-full = 订货单已满。
cmu-req-stock-console-order-add-tooltip = 将一件加入订货单
cmu-req-stock-console-order-remove-tooltip = 从订货单移除一件
cmu-req-stock-console-order-print = 打印订货单
cmu-req-stock-console-order-clear = 清空
cmu-req-slip-content = [head=2]军需订单[/head]
    申请人：{$requester}
    {$items}
    物品总数：{$total}
    {"["}italic]需要军需处的“批准”章。将盖章的订货单用于军需售货机。[/italic]
cmu-req-slip-printed = {THE($console)}咔咔作响，吐出一张新的订货单。
cmu-req-slip-not-approved = 订货单盖上“批准”章之前，售货机不会配货。
cmu-req-slip-no-access = 你没有使用此售货机的权限。
cmu-req-slip-already-filled = 此订单已经配货。
cmu-req-slip-none-in-stock = 售货机没有此订单中任何物品的库存。
cmu-req-slip-filled = {THE($vendor)}读取订货单，发放{$count}件物品，并盖上已配货章。
cmu-req-slip-partly-filled = 售货机发放了{$count}件物品；仍有{$left}件缺货。
cmu-req-slip-completed-content = [head=2]军需订单 - 已配货[/head]
    申请人：{$requester}
    配货人：{$filler}
    {$items}
    物品总数：{$total}
    {$pays ->
    [yes] {"["}italic]将此单通过ASRS升降台送回以结清订单。[/italic]
    *[other] {"["}italic]仅作记录副本。{$requester}本班次已获得过一次订单报酬。[/italic]
    }
