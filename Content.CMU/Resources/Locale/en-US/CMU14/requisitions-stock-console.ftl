cmu-req-stock-console-window-title = 补给库存
cmu-req-stock-console-refresh-button = 刷新
cmu-req-stock-console-summary = {$vendors} {$vendors ->
    [one] 个供应商
   *[other] 个供应商
}，{$items} 件物品，{$empty} 件缺货
cmu-req-stock-console-no-vendors = 本船上未找到自动补给供应商。
cmu-req-stock-console-unlimited = 无限
cmu-req-stock-console-amount = 剩余 {$amount}
cmu-req-stock-console-amount-max = {$amount} / {$max}
cmu-req-stock-console-search = 搜索
cmu-req-stock-console-of-max = 共 {$max}

## CRT 改版界面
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
## CRT refurb

cmu-req-stock-console-order-add = +
cmu-req-stock-console-order-remove = -
cmu-req-stock-console-order-heading = ORDER SLIP
cmu-req-stock-console-order-summary = {$count}/{$max}
cmu-req-stock-console-order-empty = Use + on free items to add them to a slip.
cmu-req-stock-console-order-hint = Print it and get it stamped APPROVED by requisitions.
cmu-req-stock-console-order-full = The slip is full.
cmu-req-stock-console-order-add-tooltip = Add one to the order slip
cmu-req-stock-console-order-remove-tooltip = Take one off the order slip
cmu-req-stock-console-order-print = Print slip
cmu-req-stock-console-order-clear = Clear
cmu-req-slip-line = {$count}x {$item}
cmu-req-slip-content = [head=2]REQUISITION ORDER[/head]
    Requested by: {$requester}
    {$items}
    Total items: {$total}
    {"["}italic]Requires an APPROVED stamp from requisitions. Use the stamped slip on the requisitions vendor.[/italic]
cmu-req-slip-printed = {CAPITALIZE(THE($console))} chatters and feeds out a fresh order slip.
cmu-req-slip-not-approved = The vendor won't fill this slip until it's stamped APPROVED.
cmu-req-slip-no-access = You don't have access to this vendor.
cmu-req-slip-already-filled = This order has already been filled.
cmu-req-slip-none-in-stock = The vendor has none of this order in stock.
cmu-req-slip-filled = {CAPITALIZE(THE($vendor))} reads the slip, hands out {$count} {$count ->
    [one] item
   *[other] items
} and stamps the slip filled.
cmu-req-slip-partly-filled = The vendor hands out {$count} {$count ->
}; {$left} {$left ->
    [one] is
   *[other] are
} still out of stock.
cmu-req-slip-completed-content = [head=2]REQUISITION ORDER - FILLED[/head]
    Filled by: {$filler}
    {$pays ->
        [yes] {"["}italic]Send this slip down the ASRS lift to close out the order.[/italic]
       *[other] {"["}italic]Record copy only. {$requester} has already been paid for an order this shift.[/italic]
    }
