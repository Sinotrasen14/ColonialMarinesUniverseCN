cmu-sentry-broken = {CAPITALIZE(THE($sentry))} 迸出火花、剧烈颤抖，然后戛然而止！
cmu-sentry-broken-cant-turn-on = {CAPITALIZE(THE($sentry))} 已损毁，无法启动。需要先修理。
cmu-sentry-broken-examine = [color=red]它已损毁。[/color] 要在部署状态下修理它：

cmu-sentry-repair-step-done = [color=gray]{ $number }. { $step }（已完成）[/color]
cmu-sentry-repair-step-next = [color=yellow]{ $number }. { $step }（下一步）[/color]
cmu-sentry-repair-step-todo = { $number }. { $step }

cmu-sentry-repair-step-cut = 用剪线钳剪掉烧毁的线路。
cmu-sentry-repair-step-weld-frame = 用焊接工具把开裂的框架重新焊合。
cmu-sentry-repair-step-rewire = 用 { $amount } 段电缆线圈重新布线。
cmu-sentry-repair-step-screw = 用螺丝刀把内部面板重新拧紧。
cmu-sentry-repair-step-tune = 用访问调谐器重新校准其瞄准系统。
cmu-sentry-repair-step-weld-casing = 用焊接工具把外壳焊封。

cmu-sentry-repair-deploy-first = {CAPITALIZE(THE($sentry))} 必须先部署才能修理。
cmu-sentry-repair-wrong-tool = 这不是 {THE($sentry)} 现在需要的。下一步：{ $step }
cmu-sentry-repair-need-cable = 你至少需要 { $amount } 段电缆线圈。

cmu-sentry-repair-start-cut = 你开始从 {THE($sentry)} 上剪除烧毁的线路。
cmu-sentry-repair-start-weld-frame = 你开始焊接 {THE($sentry)} 开裂的框架。
cmu-sentry-repair-start-rewire = 你开始为 {THE($sentry)} 重新布线。
cmu-sentry-repair-start-screw = 你开始把 {THE($sentry)} 的面板重新拧紧。
cmu-sentry-repair-start-tune = 你开始重新校准 {THE($sentry)} 的瞄准系统。
cmu-sentry-repair-start-weld-casing = 你开始把 {THE($sentry)} 的外壳焊封。

cmu-sentry-repair-done-cut = 你剪掉了 {THE($sentry)} 上最后一段烧毁的线路。
cmu-sentry-repair-done-weld-frame = {CAPITALIZE(THE($sentry))} 的框架恢复完整。
cmu-sentry-repair-done-rewire = 你完成了 {THE($sentry)} 的重新布线。
cmu-sentry-repair-done-screw = {CAPITALIZE(THE($sentry))} 的面板已固定牢靠。
cmu-sentry-repair-done-tune = {CAPITALIZE(THE($sentry))} 的瞄准系统发出提示音，恢复运作。
cmu-sentry-repair-finished = 你封好了 {THE($sentry)} 的外壳。它又能工作了。
cmu-sentry-repair-finished-others = { $user } 完成了 {THE($sentry)} 的修理。

# RMC sentry lines that had no text
rmc-sentry-disassembled-with-wrench = 可以用[color=cyan]扳手[/color]将其拆解。
rmc-sentry-faction-set-with-multitool = 用[color=cyan]多功能工具[/color]对它操作，将其设为你的敌我识别。
rmc-sentry-no-faction-set = {CAPITALIZE(THE($sentry))} 尚未设置敌我识别。请先用多功能工具对它操作。