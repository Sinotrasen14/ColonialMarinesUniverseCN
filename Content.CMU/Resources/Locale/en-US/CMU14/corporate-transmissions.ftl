## Secure Transmissions terminal

cmu-transmissions-title = 安全传输
cmu-transmissions-heading = 信号拦截
cmu-transmissions-instructions = 从网格中选取代码，破解被拦截的信号。你的第一次选取来自顶行。之后，选取会在你上一次选取的列和行之间交替进行，且任何代码都不能使用两次。每次选取都会进入缓冲区。每个按顺序且不间断地出现在缓冲区中的目标序列都会带来收益。如果缓冲区中已有你需要的内容，请尽早上传。
cmu-transmissions-tiers-section = 拦截信号
cmu-transmissions-tier =
    {$name}，最高 ${$reward}
    {$size}x{$size} 网格，{$sequences} 个{$sequences ->
        [one] 目标
       *[other] 目标
    }，缓冲区 {$buffer}
cmu-transmissions-tier-timed =
    {$name}，最高 ${$reward}
    {$size}x{$size}，{$sequences} 个目标，缓冲区 {$buffer}，{$seconds}秒
cmu-transmissions-tier-commercial = 商业
cmu-transmissions-tier-military = 军事
cmu-transmissions-tier-blacksite = 黑站
cmu-transmissions-targets = 目标序列
cmu-transmissions-target = {$codes}
cmu-transmissions-target-done = {$codes}   [color=#7fd47f]已上传[/color]
cmu-transmissions-buffer = 缓冲区
cmu-transmissions-signal = 信号
cmu-transmissions-upload = 上传
cmu-transmissions-timer = 剩余 {$seconds}秒
cmu-transmissions-timer-waiting = 开始后 {$seconds}秒
cmu-transmissions-status-active = {$name} 信号。缓冲区中还剩 {$left} 次{$left ->
    [one] 选取
   *[other] 选取
}。
cmu-transmissions-status-done = 已上传 {$completed}/{$total} 个{$total ->
    [one] 序列
   *[other] 序列
}。已向企业预算支付 ${$payout}。
cmu-transmissions-status-timed-out = 信号在上传前关闭。未回收任何内容。
cmu-transmissions-status-cooldown = 下一个信号将在 {$seconds}秒后出现。
cmu-transmissions-status-idle = 选择一个信号以开始。
cmu-transmissions-cooldown = 终端仍在重新调谐至下一个信号。