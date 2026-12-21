# wording follows cmss13's mutiny abilities (human_abilities.dm, gear_presets/mutiny.dm)

## convert

cmu-mutiny-recruit-sent = 已向 {$target} 发送叛变加入请求！
cmu-mutiny-recruit-sworn = 叛变开始时，{$target} 将成为叛变者。
cmu-mutiny-recruit-joined = {$target} 现在是叛变者了！
cmu-mutiny-recruit-declined = {$target} 拒绝加入叛变。
cmu-mutiny-recruit-fail-self = 你不能转化自己！
cmu-mutiny-recruit-fail-faction = 你不能转化 {$target}！对方不在你这边。
cmu-mutiny-recruit-fail-already = {$target} 已被转化。
cmu-mutiny-recruit-fail-other-leader = 你不能转化 {$target}！对方已被其他人转化。
cmu-mutiny-recruit-fail-synth = 你不能转化 {$target}！
cmu-mutiny-recruit-fail-loyalist = 你不能转化 {$target}！
cmu-mutiny-recruit-fail-unresponsive = 你现在不能转化 {$target}。
cmu-mutiny-recruit-fail-pending = {$target} 尚未回应。
cmu-mutiny-recruit-fail-declined = {$target} 拒绝了。请稍后再询问。

## chat

cmu-mutiny-sworn = [color=#E0524A]叛变开始时，你将成为叛变者。做好准备，在成为叛变者之前不要造成任何伤害。[/color]
cmu-mutiny-sworn-released = [color=#E0524A]你的叛变领袖已不在。你不再会成为叛变者。[/color]
cmu-mutiny-invite-void = [color=#E0524A]你不能再加入那场叛变了。[/color]
cmu-mutiny-side-loyalist = [color=#5F8CC4][bold]你现在是忠诚者了！[/bold][/color] 请查看规则，了解作为忠诚者可以做什么、不能做什么。
cmu-mutiny-side-loyalist-forced = [color=#5F8CC4][bold]你现在是忠诚者了！[/bold][/color] 请查看规则，了解作为忠诚者可以做什么、不能做什么。
cmu-mutiny-side-noncombatant = [color=#A0A0A0][bold]你现在是非战斗人员了！[/bold][/color] 你不得参与叛变。你可以治疗任何一方，但不得交战或卷入战斗。

cmu-mutiny-announcement-sender = 指挥部
cmu-mutiny-announcement = 危险：收到通讯；一场叛变正在进行中。代码：拘留、逮捕、防御。

## window

cmu-mutiny-window-title = 叛变
cmu-mutiny-rules = 阅读叛变与暴动指南（核心规则 -> “叛变、暴动”）。
cmu-mutiny-timer = 剩余 {$seconds} 秒，之后：{$fallback}

cmu-mutiny-invite-heading = 成为叛变者
cmu-mutiny-invite-from = {$leader} 正在邀请你加入一场叛变。
cmu-mutiny-invite-from-job = {$leader}（{$job}）正在邀请你加入一场叛变。
cmu-mutiny-invite-body = 你想成为叛变者吗？
cmu-mutiny-invite-sworn-note = 叛变开始时，你将成为叛变者。在成为叛变者之前不要造成任何伤害。
cmu-mutiny-invite-open-note = 叛变已经开始。你会立即成为叛变者。
cmu-mutiny-invite-accept = 是
cmu-mutiny-invite-accept-open = 是
cmu-mutiny-invite-decline = 否

cmu-mutiny-begin-heading = 开始叛变？
cmu-mutiny-begin-body = 你确定要开始叛变吗？
cmu-mutiny-begin-roster = 已转化（{$count}）
cmu-mutiny-begin-roster-empty = 尚未转化任何人。
cmu-mutiny-begin-dead = 已死亡
cmu-mutiny-begin-warning = 你转化的每个人都会成为叛变者。你这边其他所有人都必须选择一方。宪兵和指挥部会成为忠诚者。
cmu-mutiny-begin-confirm = 是
cmu-mutiny-begin-cancel = 否

cmu-mutiny-side-heading = 选择一方
cmu-mutiny-side-from = {$leader} 已发起一场叛变。
cmu-mutiny-side-from-job = {$leader}（{$job}）已发起一场叛变。
cmu-mutiny-side-body = 一场叛变已经开始，你站在哪一边？
cmu-mutiny-side-mutineer = 叛变者
cmu-mutiny-side-mutineer-desc = 加入叛变。
cmu-mutiny-side-mutineer-synth = 合成人不能加入叛变。
cmu-mutiny-side-loyalist-name = 忠诚者
cmu-mutiny-side-loyalist-desc = 对抗叛变。
cmu-mutiny-side-noncombatant-name = 拒绝战斗
cmu-mutiny-side-noncombatant-desc = 你可以治疗任何一方，但不得交战或卷入战斗。