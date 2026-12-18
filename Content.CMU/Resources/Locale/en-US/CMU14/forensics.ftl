cmu-forensic-scanner-copy = 复制
cmu-forensic-scanner-copy-tooltip = 复制到剪贴板，然后粘贴到犯罪记录搜索中。
cmu-forensic-scanner-time-since-death = 死亡时间
cmu-forensic-scanner-matches = 记录匹配
cmu-forensic-scanner-no-matches = 没有匹配的记录

cmu-forensics-gunshot-residue = 枪击残留物
cmu-forensics-death-recent = 不到一分钟前
cmu-forensics-death-minutes = 大约 {$minutes} {$minutes ->
    [one] 分钟
   *[other] 分钟
}前
cmu-forensics-match = 匹配：{$names}
cmu-forensics-no-match = 没有匹配的记录。

cmu-forensic-scanner-card-death = 死亡
cmu-forensic-scanner-card-injuries = 伤势
cmu-forensic-scanner-card-evidence = 证据
cmu-forensic-scanner-cause-of-death = 死因：
cmu-forensic-scanner-none = 未发现
cmu-forensic-scanner-severity-minor = 轻微
cmu-forensic-scanner-severity-moderate = 中度
cmu-forensic-scanner-severity-severe = 严重
cmu-forensic-scanner-severity-critical = 危重
cmu-forensic-scanner-severity-missing = 缺失

cmu-forensics-cause-decapitation = 斩首
cmu-forensics-cause-blood-loss = 失血
cmu-forensics-cause-gunshot = 枪伤
cmu-forensics-cause-explosive = 爆炸创伤
cmu-forensics-cause-stab = 刺伤
cmu-forensics-cause-laceration = 撕裂伤
cmu-forensics-cause-blunt = 钝器创伤
cmu-forensics-cause-piercing = 穿透伤
cmu-forensics-cause-burns = 烧伤
cmu-forensics-cause-hypothermia = 失温
cmu-forensics-cause-electrocution = 电击
cmu-forensics-cause-chemical-burns = 化学烧伤
cmu-forensics-cause-asphyxiation = 窒息
cmu-forensics-cause-poisoning = 中毒
cmu-forensics-cause-radiation = 辐射中毒
cmu-forensics-cause-cellular = 细胞损伤
cmu-forensics-cause-unknown = 未确定

cmu-forensics-wound-gunshot = 枪伤
cmu-forensics-wound-stab = 刺伤
cmu-forensics-wound-laceration = 撕裂伤
cmu-forensics-wound-blunt = 钝器创伤
cmu-forensics-wound-burn = 烧伤
cmu-forensics-wound-blast = 爆炸伤
cmu-forensics-wound-shrapnel = 弹片伤
cmu-forensics-wound-surgical = 手术切口
cmu-forensics-wound-bruise = 瘀伤
cmu-forensics-wound-stump = 残肢
cmu-forensics-wound-generic = 伤口

cmu-forensics-injury-wound = { $count ->
    [one] { $kind }
   *[other] { $count } 处{ $kind }
}（最严重：{ $worst }）{ $treated ->
    [yes] ，已处理
   *[other] {""}
}
cmu-forensics-injury-bleeding = { $tier }外出血
cmu-forensics-injury-internal-bleeding = 内出血
cmu-forensics-injury-fracture = { $severity }骨折
cmu-forensics-injury-shrapnel = 嵌有 { $count } {$count ->
    [one] 块
   *[other] 块
}弹片
cmu-forensics-injury-missing = 缺失

cmu-forensic-tool-signature = 工具特征 {$signature}
cmu-forensic-pry-marks = 与工具特征 {$signature} 相符的撬痕
cmu-forensic-weld-marks = 与工具特征 {$signature} 相符的焊接痕迹
cmu-forensics-floor-nothing = 这里没有可供扫描的血液。
cmu-forensics-blood-stain = 血迹
cmu-forensics-degraded-blood = 陈旧血液，降解过度，无法分型