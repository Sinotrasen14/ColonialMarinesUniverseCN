# The tab and the console
rumc-citizen-tab-world = 世界订单
ent-RUMCLogisticsConsole = 物流控制台
    .desc = 物流控制台。在这里，首领们选择世界地图上的降落区和城市，呼叫贸易穿梭机，订购城市商品，并让穿梭机带着殖民者放上去的东西出发。

# The logistics console
rumc-foreman-title = 物流控制台：贸易穿梭机
rumc-foreman-subtitle = 采购从殖民地预算中支出，销售所得归殖民者。收入的70%进入预算，30%归放置商品的人。
rumc-foreman-shuttle = 穿梭机
rumc-foreman-phase-idle = 穿梭机未呼叫
rumc-foreman-phase-calling = 穿梭机正飞往降落区
rumc-foreman-phase-landed = 穿梭机已到达降落区：请卸货和装货
rumc-foreman-phase-departing = 穿梭机正在起飞
rumc-foreman-phase-away = 穿梭机正在前往城市
rumc-foreman-phase-left = 距离本阶段结束还有 { $time }
rumc-foreman-picked = 降落区：{ $zone }。城市：{ $city }。
rumc-foreman-call = 呼叫穿梭机
rumc-foreman-depart = 立即发送穿梭机
rumc-foreman-hint = 穿梭机会带着您订购的东西飞来，在降落区停留5分钟，然后带着殖民者放上船的东西飞走（商品放在穿梭机控制台上）。它停在降落区期间，该区域被占用：其他穿梭机无法在那里降落。船上有人的时候它无法起飞。付款在它抵达城市时到账。
rumc-foreman-zones = 降落区
rumc-foreman-zones-hint = 殖民地空闲的降落区。已经停有穿梭机的区域被占用。
rumc-foreman-zones-none = 此地图上没有降落区。
rumc-foreman-zone-busy = { $name }（已占用）
rumc-foreman-cities = 世界地图上的城市
rumc-foreman-cities-none = 地图上没有城市。
rumc-foreman-city-line = { $name }：{ $caps }
rumc-foreman-city-crisis = 城市陷入危机：{ $crisis }
rumc-foreman-goods = 商品：{ $city }
rumc-foreman-goods-hint = 购买按城市价格进行（有小幅波动），出售按当前价格：城市已经接收的这种商品越多，之后支付的价格就越低，价格会随时间恢复。
rumc-foreman-pick-city = 请先选择城市。
rumc-foreman-lots = { $value } 批
rumc-foreman-good-line = 城市当前支付：每件 { $sell }（全价的 { $percent }%）。一批：{ $lot } 件。
rumc-foreman-buy = 购买 { $amount } 件，单价 { $price }：{ $cost }
rumc-foreman-not-sold = 这个城市不卖这种东西。
rumc-foreman-cart = 下一趟航班的订单
rumc-foreman-cart-none = 没有订单。
rumc-foreman-cart-line = { $good }：{ $amount } 件，付款人 { $payer }，{ $cost }
rumc-foreman-cart-cancel = 取消订单
rumc-foreman-orders = 城市订单
rumc-foreman-orders-hint = 城市会主动求购商品并支付更高的价格。当穿梭机把该商品运往该城市时，订单即完成。
rumc-foreman-orders-none = 没有城市订单。
rumc-foreman-order-line = { $city }：{ $good }，{ $filled } / { $amount }，价格加成 { $percent }%
rumc-foreman-order-left = 剩余 { $time }
rumc-foreman-shipment = 穿梭机上待售的货物
rumc-foreman-shipment-hint = 殖民者把商品放在穿梭机控制台上或装入船上的任意箱子：箱子里的一切也会被出售（箱子的钱归殖民地）。留在地板上的东西会随船飞走并消失，不会付款。
rumc-foreman-shipment-none = 没有放置任何东西。
rumc-foreman-shipment-line = { $good }：{ $amount } 件（{ $owner }）
rumc-foreman-expected = 预计收入：{ $sum }

# Why not, and what is told
rumc-world-fail-zone = 请选择一个空闲的降落区。
rumc-world-fail-load = 无法准备穿梭机。
rumc-world-fail-flight = 穿梭机无法起飞。订单已退回。
rumc-world-fail-passengers = 穿梭机上有人员：请让他们下船。
rumc-world-intake-closed = 穿梭机当前不接收货物。
rumc-world-intake-no-account = 需要银行账户才能获得您的份额。
rumc-world-intake-taken = 已接收：{ $amount } 件（{ $good }），城市当前支付每件 { $price }。
rumc-world-paid = 城市 { $city } 已为您的商品付款：{ $sum }。
rumc-world-payer-colony = 殖民地
rumc-world-order-refused = 当前无法下单：穿梭机正在执行航班或购物车已满。
rumc-world-order-no-money = 账户余额不足：{ $sum }。

# The console of the people
rumc-world-title = 世界订单
rumc-world-hint = 用您自己的钱订购城市商品。它们会由下一趟贸易穿梭机运来（穿梭机由首领呼叫），穿梭机停在降落区时可以取货。价格中包含少量配送加价。
rumc-world-city = 穿梭机前往城市：{ $city }
rumc-world-goods = 可订购的商品
rumc-world-buy = 订购 { $amount } 件，单价 { $price }：{ $cost }
rumc-world-orders = 您的订单
rumc-world-orders-none = 没有订单。
rumc-world-order-line = { $good }：{ $amount } 件，{ $cost }

# The goods
rumc-good-steel-name = 钢板
rumc-good-wood-name = 木板
rumc-good-glass-name = 玻璃
rumc-good-cloth-name = 布料
rumc-good-plastic-name = 塑料
rumc-good-iron-ore-name = 铁矿石
rumc-good-copper-ore-name = 铜矿石
rumc-good-iron-ingot-name = 铁锭
rumc-good-copper-ingot-name = 铜锭
rumc-good-silver-ingot-name = 银锭
rumc-good-titanium-ingot-name = 钛锭
rumc-good-weapon-steel-ingot-name = 武器钢锭
rumc-good-plasteel-ingot-name = 塑钢锭
rumc-world-crate-owner = 穿梭机箱子