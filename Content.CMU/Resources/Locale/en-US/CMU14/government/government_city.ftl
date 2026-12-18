# The tabs
rumc-government-tab-relations = 派系
rumc-government-tab-cities = 城市
rumc-government-tab-credit = 信贷
rumc-government-tab-licenses = 许可证

# The kinds of cities
rumc-government-cap-tradehub = 贸易枢纽
rumc-government-cap-armsmarket = 军火市场
rumc-government-cap-intelligence = 情报
rumc-government-cap-blackmarket = 黑市

# Credit
rumc-government-credit-rating = 信用评级：{ $value }
rumc-government-credit-rating-hint = 评级越高，可借的越多，条件也越好。按时还款会提高评级，逾期会降低评级，违约则会彻底毁掉它。
rumc-government-credit-lenders = 放贷方
rumc-government-credit-terms = 整个期限的利息：{ $interest }%，分期：{ $count }，每 { $time } 一次
rumc-government-credit-available = 可借：{ $amount }
rumc-government-credit-take = 借 { $amount }
rumc-government-credit-loans = 本市的贷款
rumc-government-credit-no-loans = 没有贷款。
rumc-government-credit-loan-line = { $lender }：分期 { $instalment }，剩余 { $left }，下次在 { $time } 后
rumc-government-credit-missed-line = 逾期：{ $count }
rumc-government-credit-repay = 立即还清（{ $sum }）
rumc-government-loan-blocked-rating = 需要评级达到 { $rating }。
rumc-government-loan-blocked-default = 违约后 { $minutes } 分钟内不再放贷。
rumc-government-loan-blocked-many = 已有 { $max } 笔贷款。
rumc-government-loan-blocked-limit = 该放贷方的额度已用完。

# The cities of the map
rumc-government-cities-title = 地图上的其他城市
rumc-government-cities-hint = 赠礼和在危难中提供帮助会让城市对你更有好感。态度良好时，可以达成协议。
rumc-government-city-relation = 对你的态度：{ $value }
rumc-government-city-aid = 危难中相助（{ $cost }）
rumc-government-city-crisis = 危难：{ $crisis }，还剩 { $time }
rumc-government-city-calm = 一切平静。
rumc-government-accords = 与各城市的协议
rumc-government-accords-slots = 与各城市的协议：{ $used } / { $slots }
rumc-government-no-accords = 没有协议。
rumc-government-accord-cost = 花费：{ $money }，时间 { $time }，态度从 { $relation } 起
rumc-government-accord-requires = 城市必须是：{ $kind }
rumc-government-accord-sign = 签订
rumc-government-accord-left = 还剩 { $time }
rumc-government-accord-in-force = 已经生效。
rumc-government-accord-slots-full = 协议名额已满。
rumc-government-accord-need = 态度必须达到 { $relation }。
rumc-government-accord-city-lacks = 该城市不是这种类型。
rumc-government-city-gift = 赠礼（{ $cost }）

# Licences
rumc-government-licenses-title = 发放许可证
rumc-government-licenses-hint = 许可证发给站在控制台旁的人。费用从其银行账户转入城市预算，并为市长打印一张卡片。执法人员记录违法行为和罚款。
rumc-government-license-cost = 费用 { $fee }，时间 { $time }
rumc-government-license-nearby = 控制台旁
rumc-government-license-no-nearby = 旁边没有人。
rumc-government-license-issue = 发放
rumc-government-licenses-issued = 已发放的许可证
rumc-government-license-none = 没有许可证。
rumc-government-license-line = 编号 { $serial }，{ $type }：{ $holder }
rumc-government-license-valid = 有效，还剩 { $time }
rumc-government-license-expired = 已过期
rumc-government-license-revoked = 已收回
rumc-government-license-revoke = 收回

# The card
rumc-license-card-examine = 许可证：{ $type }。持有人：{ $holder }。编号 { $serial }。{ $status }
rumc-license-card-valid = 有效，还剩 { $minutes } 分钟。
rumc-license-card-expired = 已过期。
rumc-license-card-revoked = 已收回。
ent-RUMCCityLicenseCard = 城市许可证卡
    .desc = 市长发放的许可证卡片。仔细查看以读取上面的内容。
ent-RUMCCityLicenseCardWeapon = 武器许可卡
    .desc = 行政部门发放的许可证卡片。仔细查看以读取上面的内容。
ent-RUMCCityLicenseCardTrade = 贸易许可证卡
    .desc = 行政部门发放的许可证卡片。仔细查看以读取上面的内容。
ent-RUMCCityLicenseCardMining = 采矿许可证卡
    .desc = 行政部门发放的许可证卡片。仔细查看以读取上面的内容。
ent-RUMCCityLicenseCardNightWork = 夜班工作许可卡
    .desc = 行政部门发放的许可证卡片。仔细查看以读取上面的内容。
ent-RUMCCityLicenseCardBuild = 建筑许可卡
    .desc = 行政部门发放的许可证卡片。仔细查看以读取上面的内容。
ent-RUMCCityDeedCard = 地块契约
    .desc = 城市地块的契约。仔细查看以了解它属于谁以及在哪里。

# The lenders
rumc-lender-city-bank-name = 城市银行
rumc-lender-city-bank-desc = 小额贷款，高利息。任何人都能借，即使评级很差。
rumc-lender-trading-house-name = 商行
rumc-lender-trading-house-desc = 中等额度，利息公道。需要不错的评级。
rumc-lender-metropolis-name = 大都会
rumc-lender-metropolis-desc = 大额贷款，低利息，但只提供给信誉良好的城市。

# The agreements with the cities
rumc-accord-trade-union-name = 贸易联盟
rumc-accord-trade-union-desc = 与枢纽城市统一贸易规则：资金和关税分成。
rumc-accord-mutual-aid-name = 互助
rumc-accord-mutual-aid-desc = 城市在危难中互相帮助：第三方呼叫更便宜。
rumc-accord-joint-works-name = 联合工程
rumc-accord-joint-works-desc = 共同施工与维修：从共同工作中获得不错的收入。
rumc-accord-arms-supply-name = 军火供应
rumc-accord-arms-supply-desc = 军火城市以优惠价格向卫队出售武器：第三方呼叫便宜得多。

# The licences
rumc-license-weapon-name = 武器许可
rumc-license-weapon-desc = 在城市中携带和使用武器的权利。
rumc-license-trade-name = 贸易许可证
rumc-license-trade-desc = 在城市市场和通过贸易平台进行贸易的权利。
rumc-license-mining-name = 采矿许可证
rumc-license-mining-desc = 在城市土地上采矿的权利。
rumc-license-night-work-name = 夜班工作许可
rumc-license-night-work-desc = 上夜班的权利。
rumc-license-build-name = 建筑许可
rumc-license-build-desc = 在土地规划标记区域之外建造的权利（仍然不允许在他人地块上建造）。
rumc-license-card-permanent = 只要地块属于持有人，就没有到期日。

# The tabs
rumc-government-tab-land = 土地

# The land
rumc-land-title = 土地规划
rumc-land-hint = 市长划定允许建造的区域：住宅、贸易、生产。人们来到控制台申请地块（右键点击控制台）。地块是所申请类型区域中 5×5 的方格；其租金每个周期从银行账户扣除，并额外征收土地税。
rumc-land-tax = 土地税：租金的 { $value }%
rumc-land-tax-hint = 地块持有人随租金一起缴税：税率越高，持有土地越贵。
rumc-land-enforce-on = 区域外无许可禁止建造：开启
rumc-land-enforce-off = 随处可建：关闭
rumc-land-enforce-hint = 开启时，区域外（控制台所在的地图上）以及他人地块上的建造菜单会被关闭。例外是“{ $permit }”（费用 { $fee }，在许可证标签页发放）。
rumc-land-tablet = 发放测量员平板
rumc-land-tablet-hint = 站在未来区域的中心，右键打开平板菜单：选择区域的大小和类型。一次标记花费 { $cost }，最多 { $max } 个区域；最多两块平板。
rumc-land-income = 租金现在每周期带来 { $sum }（{ $time }）
rumc-land-kinds = 区域类型
rumc-land-kind-line = { $name }：地块租金每周期 { $rent }
rumc-land-zones = 区域：{ $used } / { $max }
rumc-land-zones-none = 没有区域。
rumc-land-zone-line = { $size }×{ $size }，角点 X { $x }，Y { $y }；已占用地块 { $plots } / { $capacity }
rumc-land-zone-remove = 撤销区域
rumc-land-requests = 地块申请
rumc-land-requests-hint = 地块自动选取：所申请类型区域中的第一个空闲格。契约交到市长手中，由市长交给持有人。
rumc-land-requests-none = 没有申请。
rumc-land-request-line = { $name } 申请地块：{ $kind }
rumc-land-request-nofree = 该类型区域中没有空闲地块。
rumc-land-allot = 分配地块
rumc-land-decline = 拒绝
rumc-land-plots = 已分配的地块
rumc-land-plots-none = 没有人持有地块。
rumc-land-plot-line = 编号 { $id }：{ $holder }，{ $zone }
rumc-land-plot-place = { $place }；租金每周期 { $rent }
rumc-land-plot-missed = 未缴租金：{ $count } 次
rumc-land-plot-revoke = 收回地块

# The land, in the world
rumc-land-zone-name = { $kind } 编号 { $id }
rumc-land-verb-mark = 标记区域：{ $kind }（{ $size }×{ $size }）
rumc-land-verb-size = 区域大小：{ $size }×{ $size }
rumc-land-verb-unmark = 撤销你所在的区域
rumc-land-verb-request = 申请地块：{ $kind }
rumc-land-verb-zones = 城市中可建造的地方
rumc-land-size-set = 下一个区域将是 { $size }×{ $size }。
rumc-land-tablet-examine = 下一次标记的大小：{ $size }×{ $size }。
rumc-land-tablet-in-zone = 你站在区域中：{ $zone }。
rumc-land-no-grid = 只能在城市的土地上标记区域。
rumc-land-too-many = 已有 { $max } 个区域，不能再标记了。
rumc-land-no-money = 预算不足以支付标记费用：{ $cost }。
rumc-land-overlap = 这里已经标记了区域：{ $zone }。
rumc-land-marked = 已标记区域：{ $zone }（{ $size }×{ $size }）。
rumc-land-not-in-zone = 你站在区域之外。
rumc-land-unmarked = 已撤销区域：{ $zone }。
rumc-land-request-refused = 你已经有一个申请了，或者队列已满。
rumc-land-request-has-plots = 你已有 { $max } 个地块，不能再分配了。
rumc-land-request-sent = 地块申请（{ $kind }）已发送给市长。
rumc-land-zones-empty = 市长还没有标记任何区域。
rumc-land-zones-line = { $zone }：角点 X { $x }，Y { $y }，{ $size }×{ $size }
rumc-land-card-type = 地块：{ $zone }，角点 X { $x }，Y { $y }
rumc-land-allotted = 你在区域“{ $zone }”中获得了一个地块，角点 X { $x }，Y { $y }。
rumc-land-declined = 市长拒绝了你的地块申请。
rumc-land-taken-back = 你的地块编号 { $plot } 已被收回。
rumc-land-rent-missed = 你无法支付地块编号 { $plot } 的租金（{ $rent }）。再有一次就会被收回。
rumc-land-denied-outside = 此处不允许建造：位于城市区域之外。需要市长的许可。
rumc-land-denied-plot = 这是他人的地块：{ $holder }。

# The zones
rumc-zone-housing-name = 住宅
rumc-zone-housing-desc = 房屋、营房、宿舍。租金较低。
rumc-zone-trade-name = 贸易
rumc-zone-trade-desc = 广场旁的商店和商铺。租金最贵。
rumc-zone-production-name = 生产
rumc-zone-production-desc = 工坊、熔炉、车间。租金中等。
ent-RUMCSurveyorTablet = 测量员平板
    .desc = 带有城市规划图的指令平板。右键点击以标记区域；拿在手中时，已标记的区域会显示在地面上方。