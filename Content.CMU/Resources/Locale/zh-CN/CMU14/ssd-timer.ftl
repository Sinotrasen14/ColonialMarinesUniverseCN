cmu-ssd-timer-examined = [color=yellow]{ CAPITALIZE(SUBJECT($ent)) } { CONJUGATE-HAVE($ent) } 已睡了 { $time ->
    [0] 不到一分钟
    [one] { $time } 分钟
   *[other] { $time } 分钟
}。[/color]
