cmu-taser-verb-reel-in = 收回电击枪导线
cmu-taser-verb-pull-out = 拔出电击枪探针
cmu-taser-reeled-in = 你收回了电击枪导线。
cmu-taser-target-dead = 电流找不到任何还能挣扎的东西。你松开了导线。
cmu-taser-no-charge = 电击枪没电了！
cmu-taser-no-purchase = 电击枪探针无法抓住{THE($target)}。
cmu-taser-prongs-feel = 你能感觉到电击枪探针扎在你身上。
cmu-taser-prongs-examine = [color=#ffd21f]{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} 电击枪探针扎在{OBJECT($target)}身上。[/color]
cmu-taser-prongs-removed-self = 你把电击枪探针从自己身上拔了出来。
cmu-taser-prongs-removed-self-others = {CAPITALIZE(THE($user))}把电击枪探针从{REFLEXIVE($user)}身上拔了出来。
cmu-taser-prongs-removed-target = {CAPITALIZE(THE($user))}把电击枪探针从你身上拔了出来。
cmu-taser-prongs-removed-others = {CAPITALIZE(THE($user))}把电击枪探针从{THE($target)}身上拔了出来。

cmu-taser-probe-hit-self = 一枚电击枪探针咬进你的身体，后面拖着一根导线！
cmu-taser-probe-hit-others = 一枚电击枪探针咬进{THE($target)}的身体，后面拖着一根导线！
cmu-taser-wire-snaps-self = 电击枪导线断了！
cmu-taser-wire-snaps-others = {THE($target)}身上的电击枪导线断了！

cmu-taser-stage-jolt-self = 电流猛地穿过你的身体！
cmu-taser-stage-jolt-others = {CAPITALIZE(THE($target))}被电流穿过，身体抽搐起来！
cmu-taser-stage-convulsing-self = 你的肌肉锁紧，身体剧烈抽搐！
cmu-taser-stage-convulsing-others = {CAPITALIZE(THE($target))}剧烈抽搐！
cmu-taser-stage-smoking-self = 你闻到自己皮肤烧焦的味道！
cmu-taser-stage-smoking-others = {CAPITALIZE(THE($target))}开始冒烟！
cmu-taser-stage-burning-self = 你身上燃起了火焰！
cmu-taser-stage-burning-others = {CAPITALIZE(THE($target))}身上燃起了火焰！

cmu-taser-status = [color=#ffe082]{$percent}%[/color] {$state}
cmu-taser-status-ready = [color=#7a8794]就绪[/color]
cmu-taser-status-wired = [color=#ffd21f]已连线[/color]
cmu-taser-status-shocking = [color=#fff176]通电[/color]