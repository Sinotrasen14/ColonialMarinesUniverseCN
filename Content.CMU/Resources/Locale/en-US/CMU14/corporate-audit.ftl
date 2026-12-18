## Records & Audit terminal

cmu-audit-title = 记录与审计
cmu-audit-heading = 费用报告审计
cmu-audit-instructions = 将提交报告中的每一行与账本进行核对。标记出部门或金额不匹配的每一行，然后提交。误标会抵消正确标记。
cmu-audit-tiers-section = 开启案件
cmu-audit-tier =
    {$name}，最高 ${$reward}
    {$rows} 行，{$errors} {$errors ->
        [one] 个错误
       *[other] 个错误
    }
cmu-audit-tier-routine = 常规
cmu-audit-tier-standard = 标准
cmu-audit-tier-forensic = 取证
cmu-audit-ledger = 账本
cmu-audit-report = 已提交报告（点击标记）
cmu-audit-flag-tooltip = 将此行标记为与账本不符。
cmu-audit-submit = 提交审计
cmu-audit-entry =
    {$item}
    {$department} · ${$amount}
cmu-audit-status-active = {$name} 案件已开启。找出 {$errors} {$errors ->
    [one] 处差异
   *[other] 处差异
}。
cmu-audit-status-result = 上次审计：发现 {$found}，遗漏 {$missed}，误标 {$false} {$false ->
    [one] 个标记
   *[other] 个标记
}。已向企业预算支付 ${$payout}。
cmu-audit-status-cooldown = 下一个案件将在 {$seconds} 秒后可用。
cmu-audit-status-idle = 选择一个案件以开始。
cmu-audit-cooldown = 终端仍在归档上一次审计。

cmu-audit-department-1 = 特种服务
cmu-audit-department-2 = 企业关系
cmu-audit-department-3 = 通信
cmu-audit-department-4 = PMC 调度
cmu-audit-department-5 = 研发
cmu-audit-department-6 = 生态
cmu-audit-department-7 = 人事

cmu-audit-item-1 = 办公用品
cmu-audit-item-2 = 咖啡服务合同
cmu-audit-item-3 = 班车燃油附加费
cmu-audit-item-4 = 危险津贴
cmu-audit-item-5 = 实验室玻璃器皿
cmu-audit-item-6 = 样本收容单元
cmu-audit-item-7 = 无线电中继维护
cmu-audit-item-8 = 加密许可证续期
cmu-audit-item-9 = 防弹衣更换
cmu-audit-item-10 = 弹药补充
cmu-audit-item-11 = 高管差旅
cmu-audit-item-12 = 客户招待
cmu-audit-item-13 = 法律顾问费
cmu-audit-item-14 = 保险费
cmu-audit-item-15 = 殖民地联络礼品
cmu-audit-item-16 = 合成人维护
cmu-audit-item-17 = 医疗物资
cmu-audit-item-18 = 货运处理
cmu-audit-item-19 = 数据存储驱动器
cmu-audit-item-20 = 安全咨询
cmu-audit-item-21 = 新闻稿印刷
cmu-audit-item-22 = 加班工资
cmu-audit-item-23 = 车辆租赁
cmu-audit-item-24 = 敏感废物处理