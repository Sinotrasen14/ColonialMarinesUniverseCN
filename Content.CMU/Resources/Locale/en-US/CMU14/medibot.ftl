# CM13 medibot (code/game/machinery/bots/medbot.dm)
cmu-medibot-beaker-slot = 烧杯

cmu-medibot-idle-1 = 雷达，把口罩戴上！
cmu-medibot-idle-2 = 总有个陷阱，而且是最好的那种。
cmu-medibot-idle-3 = 我就知道，我当初该当整形外科医生的。
cmu-medibot-idle-4 = 这是什么医疗舱？大家都像死苍蝇一样倒下。
cmu-medibot-idle-5 = 真美味！
cmu-medibot-found-1 = 嘿，{$name}！坚持住，我来了。
cmu-medibot-found-2 = 等等 {$name}！我想帮忙！
cmu-medibot-found-3 = {$name}，你看起来受伤了！
cmu-medibot-done-1 = 全都包扎好了！
cmu-medibot-done-2 = 一天一苹果，医生远离我。
cmu-medibot-done-3 = 祝你早日康复！
cmu-medibot-death-1 = 不！不！
cmu-medibot-death-2 = 活下去，该死的！活下去！
cmu-medibot-death-3 = 我……我以前从没失去过病人。我是说，不是今天。

cmu-medibot-points = {CAPITALIZE(THE($bot))}指向了{THE($target)}！
cmu-medibot-trying-inject = {CAPITALIZE(THE($bot))}正试图给{THE($target)}注射！
cmu-medibot-injects = {CAPITALIZE(THE($bot))}用注射器给{THE($target)}注射！
cmu-medibot-safety = {CAPITALIZE(THE($bot))}收回了注射器。安全协议已启动！
cmu-medibot-blows-apart = {CAPITALIZE(THE($bot))}炸开了！
cmu-medibot-declare = {$bot}正在用{$reagent}治疗{$target}。
cmu-medibot-beaker-contents = 其烧杯中的内容物

cmu-medibot-locked = 控制已锁定。
cmu-medibot-unlocked = 控制已解锁。
cmu-medibot-close-panel-first = 锁定前请先关闭检修面板。
cmu-medibot-access-denied = 访问被拒绝。
cmu-medibot-panel-locked = 打开检修面板前请先解锁控制。
cmu-medibot-panel-opened = 检修面板已打开。
cmu-medibot-panel-closed = 检修面板已关闭。
cmu-medibot-no-repair-needed = {CAPITALIZE(THE($bot))}不需要修理。
cmu-medibot-repair-panel-closed = 检修面板关闭时无法修理。
cmu-medibot-repaired = {CAPITALIZE(THE($user))}修理了{THE($bot)}！
cmu-medibot-beaker-locked = 面板已锁定，无法插入烧杯。
cmu-medibot-eject-locked = 面板已锁定，无法弹出烧杯。
cmu-medibot-controls-locked = 行为控制已锁定。

cmu-medibot-examine-on = 它处于[color=green]开启[/color]状态。
cmu-medibot-examine-off = 它处于[color=red]关闭[/color]状态。
cmu-medibot-examine-panel = 它的检修面板是打开的。
cmu-medibot-examine-loose = [color=orange]{CAPITALIZE(POSS-ADJ($bot))}零件看起来松动了。[/color]
cmu-medibot-examine-very-loose = [color=red]{CAPITALIZE(POSS-ADJ($bot))}零件看起来非常松动！[/color]

cmu-medibot-ui-header = 自动医疗单元 v1.0
cmu-medibot-ui-status = 状态：
cmu-medibot-ui-on = 开启
cmu-medibot-ui-off = 关闭
cmu-medibot-ui-panel-open = 检修面板已打开。
cmu-medibot-ui-panel-closed = 检修面板已关闭。
cmu-medibot-ui-beaker = 烧杯：
cmu-medibot-ui-beaker-none = 未装载
cmu-medibot-ui-beaker-empty = 已装载
cmu-medibot-ui-beaker-loaded = 已装载 [{$volume}/{$max}]
cmu-medibot-ui-eject = 弹出
cmu-medibot-ui-locked = 行为控制已锁定。刷一张医疗ID卡以解锁。
cmu-medibot-ui-unlocked = 行为控制已解锁。
cmu-medibot-ui-threshold = 治疗阈值：
cmu-medibot-ui-injection = 注射量：
cmu-medibot-ui-safety = 过量保护：
cmu-medibot-ui-source = 试剂来源：
cmu-medibot-ui-source-beaker = 已装载的烧杯（可用时）
cmu-medibot-ui-source-synth = 内部合成器
cmu-medibot-ui-declare = 治疗报告：
cmu-medibot-ui-voice = 扬声器：