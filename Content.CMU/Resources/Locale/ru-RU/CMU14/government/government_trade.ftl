# The tab
rumc-citizen-tab-trade = 贸易

# The mayor
rumc-land-sales-tax = 销售税：价格的 { $value }%
rumc-land-sales-tax-hint = 市民之间每笔交易（手递手、柜台、拍卖）的这一比例都会进入预算。其余归卖家所有。

# The console of the people
rumc-trade-title = 成品交易
rumc-trade-hint = 买家始终自掏腰包并当场拿到物品，因此无法互相欺骗。每笔交易的 { $tax }% 进入城市预算。第三种方式是贸易柜台：它有独立的窗口。
rumc-trade-hand = 手递手
rumc-trade-hand-hint = 将物品拿在手中，选择控制台旁的人并设定价格。对方在自己的控制台确认后，物品即转交给他。
rumc-trade-price-placeholder = 价格
rumc-trade-offer = 提供手中的物品
rumc-trade-offers = 报价
rumc-trade-offers-none = 没有报价。
rumc-trade-offer-line = { $seller } 向 { $buyer } 出售：{ $item }，价格 { $sum }
rumc-trade-accept = 以 { $sum } 购买
rumc-trade-auctions = 物品拍卖
rumc-trade-auction-hint = 将物品拿在手中并挂牌拍卖。拍卖期间物品保留在控制台中。最高出价者获胜，出价会立即从账户中扣除。如果没有出价，物品将退还给您。
rumc-trade-auction-start-placeholder = 起拍价
rumc-trade-auction-start = 将手中的物品挂牌拍卖
rumc-trade-auctions-none = 没有物品拍卖。
rumc-trade-auction-line = { $item }（卖家 { $seller }）
rumc-trade-auction-cancel = 取回物品
rumc-trade-stall = 贸易柜台
rumc-trade-stall-hint = 柜台是持证商人使用的桌子。将物品放上去（手持物品点击柜台），在柜台窗口中设定价格，任何买家都可以立即购买。
rumc-trade-offer-refused = 失败：需要手持物品、您已有报价，或队列已满。
rumc-trade-offered = 报价已发送：{ $name }。
rumc-trade-offered-to-you = { $name } 向您提出购买物品。请打开市民控制台的“贸易”选项卡。
rumc-trade-both-here = 双方都必须站在控制台旁。
rumc-trade-item-gone = 物品已不在卖家手中。
rumc-trade-no-account = 双方都必须拥有银行账户。
rumc-trade-no-money = 账户余额不足：{ $sum }。
rumc-trade-sold = 已售出：{ $item }，价格 { $sum }。
rumc-trade-bought = 已购买：{ $item }，价格 { $sum }。
rumc-trade-auction-refused = 失败：需要手持物品和银行账户，或拍卖已满。
rumc-trade-own-auction = 不能对自己的拍卖出价。
rumc-trade-auction-won = 您赢得了拍卖：{ $item }，价格 { $sum }。

# The market stall
ent-RUMCMarketStall = 贸易柜台
    .desc = 商人用于摆放商品的桌子。需要贸易许可证：手持物品点击柜台即可放置，并在柜台窗口中设定价格。买家可以看到价格并立即购买。
rumc-stall-title = 贸易柜台
rumc-stall-free = 柜台空闲
rumc-stall-owner = 经营者：{ $owner }
rumc-stall-tax = 销售税：{ $value }%（由卖家从收入中支付）
rumc-stall-owner-hint = 为每件物品设定价格，柜台上最多 { $max } 件物品。价格为零表示“不出售”。
rumc-stall-free-hint = 要占用柜台，需要贸易许可证：手持物品点击柜台。
rumc-stall-empty = 柜台上没有任何物品。
rumc-stall-price = 价格：{ $sum }
rumc-stall-not-for-sale = 不出售
rumc-stall-price-placeholder = 价格
rumc-stall-set-price = 设定价格
rumc-stall-take = 取回物品
rumc-stall-buy = 以 { $sum } 购买
rumc-stall-release = 腾空柜台
rumc-stall-examine-free = 柜台空闲。
rumc-stall-examine-owner = 经营者：{ $owner }。柜台上物品数：{ $count }。
rumc-stall-not-yours = 柜台已被占用：经营者为 { $owner }。
rumc-stall-need-license = 要经营需要贸易许可证。
rumc-stall-full = 柜台上没有空位。
rumc-stall-cannot = 无法将物品放到柜台上。
rumc-stall-placed = 已放到柜台：{ $item }。请在柜台窗口中设定价格。
rumc-stall-cannot-pay = 支付失败：账户中需要 { $sum }，且卖家必须拥有账户。
rumc-stall-bought = 已购买：{ $item }，价格 { $sum }。
rumc-stall-sold = 已售出：{ $item }，价格 { $sum }。