cmu-gun-safety-verb-on = 保险开启
cmu-gun-safety-verb-off = 保险关闭
cmu-gun-safety-on = 你将 {THE($gun)} 置于保险状态。
cmu-gun-safety-off = 你解除 {THE($gun)} 的保险。
cmu-gun-safety-blocked = {CAPITALIZE(THE($gun))} 处于保险状态！
cmu-gun-safety-examine-on = 保险处于[color=yellow]开启[/color]状态。
cmu-gun-safety-examine-carried = {CAPITALIZE(POSS-ADJ($user))} {$gun} {$loaded ->
    [yes] [color=red]已装填[/color]
   *[no] [color=gray]未装填[/color]
}{$safety ->
    [on] {" "}且保险[color=yellow]开启[/color]。
    [off] {" "}且保险[color=orange]关闭[/color]。
   *[none] 。
}
cmu-gun-chamber-loaded-examine = 弹膛内[color=yellow]已上膛[/color]。
cmu-gun-chamber-empty-examine = 弹膛[color=gray]为空[/color]。
