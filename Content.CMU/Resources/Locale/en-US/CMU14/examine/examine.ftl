# Better character examine (ported from WWDP), chat-log only

examine-name = 这是 [bold]{$name}[/bold]！
examine-can-see = 看着 {OBJECT($ent)}，你可以看到：
examine-can-see-nothing = {CAPITALIZE(GENDER($ent))} 一丝不挂！

id-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 腰带上。
head-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 头上。
eyes-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 眼睛上。
mask-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 脸上。
neck-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 脖子上。
ears-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 左耳上。
ears2-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 右耳上。
jumpsuit-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] {SUBJECT($ent)} 正穿着。
outer-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 身体上。
suitstorage-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 肩膀上。
back-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 背上。
gloves-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 手上。
belt-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] {SUBJECT($ent)} 正穿着。
shoes-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 脚上。

hand-left-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 左手中。
hand-right-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 右手中。
hand-middle-examine = - {CAPITALIZE(POSS-ADJ($ent))} [color=silver][bold]{$item}[/bold][/color] 在 {POSS-ADJ($ent)} 的一只手中。

id-card-examine-full = - {CAPITALIZE(POSS-ADJ($wearer))} 身份证件：[color=silver][bold]{$nameAndJob}[/bold][/color]。

# Selfaware version

examine-name-selfaware = 这是你，[bold]{$name}[/bold]！
examine-can-see-selfaware = 看着你自己，你可以看到：
examine-can-see-nothing-selfaware = 你一丝不挂！

id-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的腰带上。
head-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的头上。
eyes-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的眼睛上。
mask-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的脸上。
neck-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的脖子上。
ears-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的左耳上。
ears2-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的右耳上。
jumpsuit-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 你正穿着。
outer-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的身体上。
suitstorage-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的肩膀上。
back-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的背上。
gloves-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的手上。
belt-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 你正穿着。
shoes-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的脚上。

hand-left-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的左手中。
hand-right-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的右手中。
hand-middle-examine-selfaware = - 你的 [color=silver][bold]{$item}[/bold][/color] 在你的一只手中。

# Selfaware examine

comp-hands-examine-empty-selfaware = 你手里什么也没拿。
comp-hands-examine-selfaware = 你正拿着 { $items }。

humanoid-appearance-component-examine-selfaware = 你是 { INDEFINITE($age) } { $age } { $species }。