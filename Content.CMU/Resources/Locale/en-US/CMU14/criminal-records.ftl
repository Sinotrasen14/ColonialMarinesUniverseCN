# Criminal records computer screen
cmu-criminal-records-heading = 犯罪记录
cmu-criminal-records-subheading = { $count ->
    [one] 安全数据库 // 已列出 1 条记录
   *[other] 安全数据库 // 已列出 { $count } 条记录
}
cmu-criminal-records-access-granted = 访问已授权
cmu-criminal-records-access-read-only = 只读
cmu-criminal-records-search = 搜索记录
cmu-criminal-records-search-placeholder = 输入以搜索……
cmu-criminal-records-show = 显示
cmu-criminal-records-show-all = 所有状态
cmu-criminal-records-none = 未找到记录
cmu-criminal-records-select = 选择一条记录
cmu-criminal-records-particulars = 个人资料
cmu-criminal-records-fingerprints = 指纹
cmu-criminal-records-dna = DNA
cmu-criminal-records-not-on-file = 无存档
cmu-criminal-records-religion = 宗教
cmu-criminal-records-squad = 小队
cmu-criminal-records-bounty = 赏金
cmu-criminal-records-set-by = 由 { $name } 设置
cmu-criminal-records-set-status = 设置状态
cmu-criminal-records-no-access = 你的 ID 无权更改记录。
cmu-criminal-records-add-entry = 添加条目
cmu-criminal-records-delete = 删除
cmu-criminal-records-delete-confirm = 确认
cmu-criminal-records-footer-edit = 通缉、嫌疑和敌对状态需要填写原因。历史条目会记录时间戳。
cmu-criminal-records-footer-read-only = 只读：请刷具有安保权限的 ID 以进行更改。
cmu-criminal-records-footer-orbital = 选择一条记录以查看指控、通缉令和逮捕历史。

## Firearm registry
cmu-criminal-records-tab-records = 记录
cmu-criminal-records-tab-firearms = 枪械
cmu-firearm-registry-subheading = { $count ->
    [one] 本轮通过殖民地后勤购买了 1 支枪械
   *[other] 本轮通过殖民地后勤购买了 { $count } 支枪械
}
cmu-firearm-registry-footer = 通过殖民地 ASRS 购买的枪械，以及订购者。使用一枚用过的弹壳、一把枪，或刚刚在此控制台上扫描过枪械的法医扫描仪，来比对它的击针特征。
cmu-firearm-registry-search-placeholder = 搜索序列号、特征、武器或购买者……
cmu-firearm-registry-empty = 尚未通过殖民地后勤购买任何枪械。
cmu-firearm-registry-no-match = 没有枪械与该搜索匹配。
cmu-firearm-registry-serial = 序列号
cmu-firearm-registry-signature = 特征
cmu-firearm-registry-buyer = 订购者
cmu-firearm-registry-order = 订单
cmu-firearm-registry-time = 送达时间
cmu-firearm-registry-ordered-by-them = 订购的枪械
cmu-firearm-registry-owned-line = { $name }（{ $serial }）
cmu-firearm-registry-compare-match = 弹道匹配：{ $name }（{ $serial }），订购者为 { $buyer }。
cmu-firearm-registry-compare-none = 没有已登记的枪械具有特征 { $signature }。

## Mugshot, description, warrants and arrests
cmu-records-photo-name = {$name} 的照片
cmu-records-photo-description = 年龄 {$age}，{$gender}，身高 {$height}。
cmu-records-photo-printed = 控制台打印出一张照片。
cmu-records-print-photo = 打印照片
cmu-records-no-photo = 无照片存档
cmu-records-age = 年龄
cmu-records-gender = 性别
cmu-records-height = 身高
cmu-records-warrants = 通缉令
cmu-records-warrants-none = 没有生效中的通缉令。
cmu-records-warrant-issue = 签发通缉令
cmu-records-warrant-revoke = 撤销
cmu-records-warrant-prompt = 指控
cmu-records-warrant-line = {$time} // 由 {$officer} 签发
cmu-records-arrests = 逮捕历史
cmu-records-arrests-none = 无逮捕记录。
cmu-records-arrest-log = 记录逮捕
cmu-records-arrest-charges-prompt = 指控
cmu-records-arrest-sentence-prompt = 刑期（分钟）
cmu-records-arrest-line = {$time} // {$officer} // { $minutes ->
    [0] 无刑期
    [one] 1 分钟
   *[other] {$minutes} 分钟
}
cmu-records-personnel = 人事档案
cmu-records-personnel-none = 无人事档案：殖民地找不到此人的任何信息。
cmu-records-prints-filed = 已采集并归档 {$name} 的指纹和 DNA。
cmu-records-prints-already = {$name} 的指纹和 DNA 已在存档中。
cmu-records-prints-not-restrained = 未采集指纹：{$name} 未被束缚。
cmu-records-gender-male = 男
cmu-records-gender-female = 女
cmu-records-gender-epicene = 未指定
cmu-records-gender-neuter = 未指定
cmu-records-print-record = 打印记录
cmu-records-print-printed = 控制台打印出该记录。
cmu-records-print-name = 犯罪记录（{$name}）
cmu-records-print-warrant = {$time}：{$charge}（由 {$officer} 签发）
cmu-records-print-arrest = {$time}：{$charges}，{ $minutes ->
    [0] 无刑期
    [one] 1 分钟
   *[other] {$minutes} 分钟
}（由 {$officer} 逮捕）
cmu-records-print-history = {$time}：{$crime}
cmu-records-print-content = [head=2]犯罪记录[/head]
    {"["}bold]{$name}[/bold]，{$job}

    年龄：{$age}
    性别：{$gender}
    身高：{$height}
    指纹：{$prints}
    DNA：{$dna}

    {"["}bold]状态：[/bold] {$status}
    原因：{$reason}

    {"["}bold]通缉令[/bold]
    {$warrants}

    {"["}bold]逮捕历史[/bold]
    {$arrests}

    {"["}bold]犯罪历史[/bold]
    {$history}