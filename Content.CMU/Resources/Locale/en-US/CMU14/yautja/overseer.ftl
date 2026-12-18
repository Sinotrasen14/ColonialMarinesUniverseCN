cmd-yautjaannounce-desc = 向 Yautja 发送一条长老监督者消息。
cmd-yautjaannounce-help = 用法：yautjaannounce <all|hunt|stranded> <message>。会显示在该网络上每个活着的 Yautja 的屏幕上。发送前请先与在线工作人员确认。
cmd-yautjaannounce-usage = 用法：yautjaannounce <all|hunt|stranded> <message>
cmd-yautjaannounce-arg-network = <all|hunt|stranded>
cmd-yautjaannounce-arg-message = <message>
cmd-yautjaannounce-sent = 长老监督者消息已发送给 { $count } 名{ $count ->
    [one] 接收者
   *[other] 接收者
}。

cmu-yautja-overseer-title-elder = 长老监督者
cmu-yautja-overseer-title-stranded = 微弱广播
cmu-yautja-overseer-title-all = 不明广播
cmu-yautja-overseer-message = [font size=16][bold][color=#af0614]{ $title }[/color][/bold][/font] [font size=14][bold][color=#af0614]{ $text }[/color][/bold][/font]
cmu-yautja-overseer-admin-alert = { $author } 已为 { $network } 创建了一条 Yautja 长老监督者消息。