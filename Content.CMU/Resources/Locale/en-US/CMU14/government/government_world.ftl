# The tab and the console
rumc-citizen-tab-world = 世界订单
ent-RUMCLogisticsConsole = 物流控制台
    .desc = 物流控制台。负责人在这里选择世界地图上的着陆区和城市，呼叫贸易穿梭机，订购城市的货物，并让穿梭机带着殖民者放上去的东西离开。

# The logistics console
rumc-foreman-title = 物流控制台：贸易穿梭机
rumc-foreman-subtitle = 买进的东西由殖民地预算支付，卖出的东西由殖民者放上去。收益的 70% 归预算，30% 归放上货物的人。
rumc-foreman-shuttle = 穿梭机
rumc-foreman-phase-idle = 穿梭机未被呼叫
rumc-foreman-phase-calling = 穿梭机正飞往着陆区
rumc-foreman-phase-landed = 穿梭机在着陆区：卸货和装货
rumc-foreman-phase-departing = 穿梭机正在离开
rumc-foreman-phase-away = 穿梭机正在前往城市
rumc-foreman-phase-left = 该阶段将在 { $time } 后结束
rumc-foreman-picked = 着陆区：{ $zone }。城市：{ $city }。
rumc-foreman-call = 呼叫穿梭机
rumc-foreman-depart = 立即派出穿梭机
rumc-foreman-hint = 穿梭机会送来你的订单，并停留 5 分钟。持有被认可的贸易货物，并在穿梭机的空投舱导航控制台上使用它们来登记你的份额；你需要一个银行账户。有人登机时穿梭机无法离开。付款在它抵达城市后到账。
rumc-foreman-zones = 着陆区
rumc-foreman-zones-hint = 殖民地的空闲着陆区。有穿梭机停放的着陆区已被占用。
rumc-foreman-zones-none = 此地图上没有着陆区。
rumc-foreman-zone-busy = { $name }（已占用）
rumc-foreman-cities = 世界地图上的城市
rumc-foreman-cities-none = 地图上没有城市。
rumc-foreman-city-line = { $name }：{ $caps }
rumc-foreman-city-crisis = 城市有麻烦：{ $crisis }
rumc-foreman-goods = 货物：{ $city }
rumc-foreman-goods-hint = 买入按城市的价格（略有偏差），卖出按当前价格：城市已经收下的某种货物越多，它为下一批支付的就越少，价格会随时间回升。
rumc-foreman-pick-city = 请先选择一个城市。
rumc-foreman-lots = { $value } 批
rumc-foreman-good-line = 城市现在支付：每件 { $sell }（全价的 { $percent }%）。一批：{ $lot } 件。
rumc-foreman-buy = 以 { $price } 买入 { $amount } 件：{ $cost }
rumc-foreman-not-sold = 此城市不出售它。
rumc-foreman-cart = 下一趟的订单
rumc-foreman-cart-none = 没有订单。
rumc-foreman-cart-line = { $good }：{ $amount } 件，由 { $payer } 支付，{ $cost }
rumc-foreman-cart-cancel = 取消订单
rumc-foreman-orders = 城市的订单
rumc-foreman-orders-hint = 城市会自行求购货物并为此支付更多。当穿梭机把这种货物运到这座城市时，订单即被完成。
rumc-foreman-orders-none = 城市没有订单。
rumc-foreman-order-line = { $city }：{ $good }，{ $amount } 中的 { $filled }，价格高出 { $percent }%
rumc-foreman-order-left = 剩余 { $time }
rumc-foreman-shipment = 穿梭机上待售的货物
rumc-foreman-shipment-hint = 持有此控制台列出的货物，并在穿梭机的空投舱导航控制台上使用它们。没有单独的贸易控制台。穿梭机上板条箱或箱子中被认可的货物也会被出售，其收益归殖民地。地板上的散落物品不会被出售。
rumc-foreman-shipment-none = 没有放上任何东西。
rumc-foreman-shipment-line = { $good }：{ $amount } 件（{ $owner }）
rumc-foreman-expected = 预计收益：{ $sum }

# Why not, and what is told
rumc-world-fail-zone = 请选择一个空闲的着陆区。
rumc-world-fail-load = 无法让穿梭机准备就绪。
rumc-world-fail-flight = 穿梭机无法起飞。订单将被退回。
rumc-world-fail-passengers = 穿梭机上有人：让他们下去。
rumc-world-intake-closed = 穿梭机现在不接收货物。
rumc-world-intake-no-account = 需要一个银行账户才能获得你的份额。
rumc-world-intake-taken = 已收下：{ $amount } 件（{ $good }），连同机上已有的货物共值 { $sum }，每件约 { $price }。
rumc-world-paid = 城市 { $city } 已为你的货物付款：{ $sum }。
rumc-world-payer-colony = 殖民地
rumc-world-order-refused = 现在无法下单：穿梭机正在途中，或购物车已满。
rumc-world-order-no-money = 账户余额不足：{ $sum }。

# The console of the people
rumc-world-title = 世界订单
rumc-world-hint = 用你自己的钱订购城市的货物。它们会在贸易穿梭机的下一趟（由负责人呼叫）送来，你可以在穿梭机停靠着陆区时取走。价格中包含少量配送费。
rumc-world-city = 穿梭机前往的城市：{ $city }
rumc-world-goods = 可订购的货物
rumc-world-buy = 以 { $price } 订购 { $amount } 件：{ $cost }
rumc-world-orders = 你的订单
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
rumc-world-crate-owner = 穿梭机货箱