ent-CMUBasketballHoopLeft = 左侧篮球筐
    .desc = 球穿过时，为左队得分。用多功能工具将其连接到记分牌。
ent-CMUBasketballHoopRight = 右侧篮球筐
    .desc = 球穿过时，为右队得分。用多功能工具将其连接到记分牌。
ent-CMUBasketballScoreboard = 篮球记分牌
    .desc = 显示与其连接的篮球筐的得分。右键点击可命名队伍或选择获胜分数。
ent-CMUBasketballReset = 篮球记分牌重置器
    .desc = 重置与其连接的记分牌并开始新的一局。

# Default team names. Used as {$team} below, so keep them usable as the subject of a sentence.
cmu-basketball-side-left = 左队
cmu-basketball-side-right = 右队

cmu-basketball-shot = {$team}得分，{$points} { $points ->
    [one] 分
   *[other] 分
}！
cmu-basketball-dunk = {$team}扣篮得分，获得{$points}分！
cmu-basketball-win = {$team}获胜，{$score}比{$otherScore}！
cmu-basketball-miss = 球从篮筐上弹开了！

cmu-basketball-reset = 篮球比分已重置。
cmu-basketball-reset-cooldown = 重置按钮正在充能。
cmu-basketball-reset-unlinked = 重置按钮未连接到记分牌。

# {$side} is "left" or "right".
cmu-basketball-verb-name = 设置{ $side ->
    [left] 左队
   *[right] 右队
}队名
cmu-basketball-verb-target = 设置获胜分数
cmu-basketball-locked = 比赛正在进行中。按重置以更改队伍或获胜分数。

cmu-basketball-name-title = 队名
cmu-basketball-name-prompt = 输入{ $side ->
    [left] 左队
   *[right] 右队
}的名称。留空以重置。
cmu-basketball-name-set = { $side ->
    [left] 左队
   *[right] 右队
}现在名为{$name}。

cmu-basketball-target-title = 获胜分数
cmu-basketball-target-score = 先得{$score}分者胜
cmu-basketball-target-none = 无限制
cmu-basketball-target-set = 获胜分数已设置：{$target}。

cmu-basketball-scoreboard-examine = [color=yellow]{$left}[/color] {$leftScore} - {$rightScore} [color=yellow]{$right}[/color]
cmu-basketball-scoreboard-examine-target = 获胜分数：{$target}。
cmu-basketball-scoreboard-examine-winner = [color=green]{$team}获胜！[/color]按重置以再次比赛。

cmu-signal-port-name-basketball-score = 得分
cmu-signal-port-description-basketball-score-source = 将此篮球筐的进球发送到记分牌。
cmu-signal-port-description-basketball-score-sink = 将连接的篮球筐的进球加到其所在队伍的得分中。
cmu-signal-port-name-basketball-reset = 重置
cmu-signal-port-description-basketball-reset-source = 按下时重置连接的记分牌。
cmu-signal-port-description-basketball-reset-sink = 将双方的得分重置为零。