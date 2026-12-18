# The tab
rumc-citizen-tab-trade = 交易

# The mayor
rumc-land-sales-tax = 销售税：价格的 { $value }%
rumc-land-sales-tax-hint = 镇民之间每笔交易（当面交易、摊位交易、拍卖交易）中，这一比例会进入预算。卖家获得其余部分。

# The console of the people
rumc-trade-title = 成品出售
rumc-trade-hint = 买家始终自掏腰包，并同时将物品拿到手中，因此双方都无法欺骗对方。每笔交易的 { $tax }% 会进入城市预算。第三种方式是市场摊位，它有自己的窗口。
rumc-trade-hand = 当面交易
rumc-trade-hand-hint = 将物品拿在手中，选择站在控制台旁的人并设定价格。他在自己的控制台确认后，物品就归他。
rumc-trade-price-placeholder = 价格
rumc-trade-offer = 出售手中的物品
rumc-trade-offers = 报价
rumc-trade-offers-none = 没有报价。
rumc-trade-offer-line = { $seller } 向 { $buyer } 出售：{ $item }，价格 { $sum }
rumc-trade-accept = 以 { $sum } 购买
rumc-trade-auctions = 物品拍卖
rumc-trade-auction-hint = 将物品拿在手中并放上拍卖。拍卖进行期间，物品会留在控制台中。出价最高者获胜，出价会立即从账户中冻结。如果没有出价，物品会归还给你。
rumc-trade-auction-start-placeholder = 起拍价
rumc-trade-auction-start = 将手中的物品放上拍卖
rumc-trade-auctions-none = 没有物品拍卖。
rumc-trade-auction-line = { $item }（卖家 { $seller }）
rumc-trade-auction-cancel = 取回物品
rumc-trade-stall = 市场摊位
rumc-trade-stall-hint = 摊位是持有执照的商人经营的桌子。将物品放上去（手持物品点击它），在摊位窗口中设定价格，任何买家都可以立即购买该商品。
rumc-trade-offer-refused = 操作失败：需要手持物品、你已有报价，或队列已满。
rumc-trade-offered = 报价已发送：{ $name }。
rumc-trade-offered-to-you = { $name } 向你提供一件物品购买。打开人民控制台中的“交易”标签页。
rumc-trade-both-here = 双方都必须站在控制台旁。
rumc-trade-item-gone = 该物品已不在卖家手中。
rumc-trade-no-account = 双方都必须拥有银行账户。
rumc-trade-no-money = 账户余额不足：{ $sum }。
rumc-trade-sold = 已售出：{ $item }，价格 { $sum }。
rumc-trade-bought = 已购买：{ $item }，价格 { $sum }。
rumc-trade-auction-refused = 操作失败：需要手持物品和银行账户，或拍卖已满。
rumc-trade-own-auction = 你不能在自己的拍卖中出价。
rumc-trade-auction-won = 你赢得了拍卖：{ $item }，价格 { $sum }。

# The market stall
ent-RUMCMarketStall = 市场摊位
    .desc = 用于摆放商人商品的桌子。需要交易执照：手持物品点击摊位即可放上物品，并在摊位窗口中设定价格。买家可以看到价格并立即购买。
rumc-stall-title = 市场摊位
rumc-stall-free = 摊位空闲
rumc-stall-owner = 经营者：{ $owner }
rumc-stall-tax = 销售税：{ $value }%（由卖家从收入中支付）
rumc-stall-owner-hint = 为每件物品设定价格，摊位上最多可放 { $max } 件物品。价格为零表示“不出售”。
rumc-stall-free-hint = 要占用摊位需要交易执照：手持物品点击它。
rumc-stall-empty = 摊位上没有物品。
rumc-stall-price = 价格：{ $sum }
rumc-stall-not-for-sale = 不出售
rumc-stall-price-placeholder = 价格
rumc-stall-set-price = 设定价格
rumc-stall-take = 取回物品
rumc-stall-buy = 以 { $sum } 购买
rumc-stall-release = 放弃摊位
rumc-stall-examine-free = 摊位空闲。
rumc-stall-examine-owner = 经营者：{ $owner }。摊位上的物品：{ $count }。
rumc-stall-not-yours = 摊位已被占用：{ $owner } 在此经营。
rumc-stall-need-license = 需要交易执照才能经营。
rumc-stall-full = 摊位上没有空位。
rumc-stall-cannot = 无法将物品放上摊位。
rumc-stall-placed = 已放上摊位：{ $item }。请在摊位窗口中设定价格。
rumc-stall-cannot-pay = 无法支付：账户中需要 { $sum }，且卖家必须拥有账户。
rumc-stall-bought = 已购买：{ $item }，价格 { $sum }。
rumc-stall-sold = 已售出：{ $item }，价格 { $sum }。