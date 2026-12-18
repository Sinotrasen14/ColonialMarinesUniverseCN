# Mentor help window: the "before you send this" intro shown when the window opens.

cmu-mentor-help-intro-header = 发送前请先看：

cmu-mentor-help-intro-message =
    • 导师帮助很忙——有些问题可能得不到回答。Discord 上的 #gameplay-help 频道让任何人都能参与，不只是导师，只要内容与帮助相关，在那里讨论当前回合也没问题。
    • 想回答而不是提问？报名成为导师——这会附带 Senior Enlisted Advisor 角色以及 imaginary friend 和 mghost 等特殊权限。
    • 在第一条消息里就把问题完整问出来——‘有导师在线吗？’只会多绕一步。

# Live count line at the bottom of the window, filled from the server's reply on open.
cmu-mentor-help-online-mentors = { $count ->
    [0] 目前没有导师在线。
    [one] 目前有 { $count } 位导师在线。
   *[other] 目前有 { $count } 位导师在线。
}