cmu-medical-examine-wound-line = [color=red]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-HAVE($target) } { $wounds }，位于 { POSS-ADJ($target) } { $part }。[/color]
cmu-medical-examine-fracture-line = [color=#dca94c]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-HAVE($target) } { $fracture }，位于 { POSS-ADJ($target) } { $part }。[/color]
cmu-medical-examine-wounds-line = [color=red]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-HAVE($target) } 伤口：{ $parts }。[/color]
cmu-medical-examine-fractures-line = [color=#dca94c]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-HAVE($target) } 骨折：{ $parts }。[/color]
cmu-medical-examine-body-part-line = { $part }：{ $conditions }。
cmu-medical-detailed-examine-verb = 检查伤势
cmu-medical-detailed-examine-verb-message = 仔细查看其伤势。
cmu-medical-detailed-examine-start = 你开始检查 { THE($target) } 的伤势。
cmu-medical-detailed-examine-none = 未发现明显伤势。
cmu-medical-detailed-examine-window-title = 伤势 - { $target }
cmu-medical-detailed-examine-window-heading = 伤势报告
cmu-medical-detailed-examine-window-bleeding = 出血：{ $tier }

cmu-robotic-limb-material-synthetic = 合成
cmu-robotic-limb-examine-state = 假肢
cmu-robotic-limb-examine-brute = 凹陷的镀层
cmu-robotic-limb-examine-burn = 烧焦的线路
cmu-robotic-limb-detailed-state = 假肢
cmu-robotic-limb-detailed-brute = 机械创伤：凹陷的镀层
cmu-robotic-limb-detailed-burn = 热损伤：烧焦的线路
cmu-robotic-limb-inspect-header = 机械肢体损伤

cmu-medical-examine-and = 和
cmu-medical-examine-active-bleeding = 活动性出血
cmu-medical-examine-charred-burn-tissue = 烧焦的烧伤组织
cmu-medical-examine-severed = 断离
cmu-medical-detailed-examine-severed = 断离
cmu-medical-examine-stump-tourniquet = 残端上的止血带
cmu-medical-examine-stump-bleeding = 残端正在喷血
cmu-medical-examine-external-bleeding-detailed = 外出血：{ $tier }
cmu-medical-examine-burn-eschar-detailed = 烧伤焦痂：烧焦组织
cmu-medical-examine-burn-eschar-header = 烧伤焦痂
cmu-medical-examine-charred-tissue = 烧焦组织
cmu-medical-examine-arterial-bleeding-header = 动脉出血
cmu-medical-examine-wound-indef = 一处{ $stage }
cmu-medical-examine-treated-wounds = { $count ->
    [one] 伤口已处理
   *[other] 伤口已处理
}
cmu-medical-examine-fracture-simple = 单纯性骨折
cmu-medical-examine-fracture-simple-stabilized = 已固定的单纯性骨折
cmu-medical-examine-fracture-compound = 开放性骨折
cmu-medical-examine-fracture-compound-stabilized = 已固定的开放性骨折
cmu-medical-examine-fracture-shattered = 粉碎性骨骼
cmu-medical-examine-fracture-shattered-stabilized = 已固定的粉碎性骨骼
cmu-medical-examine-fracture-default = 骨折
cmu-medical-examine-fracture-hairline = 发丝状骨折
cmu-medical-examine-fracture-hairline-stabilized = 已固定的发丝状骨折
cmu-medical-examine-wound-title-bullet = 枪伤
cmu-medical-examine-wound-title-stab = 刺伤
cmu-medical-examine-wound-title-slash = 割伤
cmu-medical-examine-wound-title-crush = 挤压伤
cmu-medical-examine-wound-title-burn = 烧伤
cmu-medical-examine-wound-title-blast = 爆炸伤
cmu-medical-examine-wound-title-fragment = 破片伤
cmu-medical-examine-wound-title-surgical = 手术伤口
cmu-medical-examine-wound-title-default = 伤口
cmu-medical-examine-severity-minor = 轻度
cmu-medical-examine-severity-moderate = 中度
cmu-medical-examine-severity-severe = 重度
cmu-medical-examine-severity-massive = 极重度
cmu-medical-examine-treated = 已处理
cmu-medical-examine-untreated = 未处理
cmu-medical-examine-bleed-tier-none = 无
cmu-medical-examine-bleed-tier-minor = 轻度
cmu-medical-examine-bleed-tier-moderate = 中度
cmu-medical-examine-bleed-tier-severe = 重度
cmu-medical-examine-bleed-tier-arterial = 动脉性
cmu-medical-examine-part-head = 头部
cmu-medical-examine-part-head-left = 左侧头部
cmu-medical-examine-part-head-right = 右侧头部
cmu-medical-examine-part-torso = 躯干
cmu-medical-examine-part-torso-left = 左侧躯干
cmu-medical-examine-part-torso-right = 右侧躯干
cmu-medical-examine-part-arm = 手臂
cmu-medical-examine-part-arm-left = 左臂
cmu-medical-examine-part-arm-right = 右臂
cmu-medical-examine-part-hand = 手
cmu-medical-examine-part-hand-left = 左手
cmu-medical-examine-part-hand-right = 右手
cmu-medical-examine-part-leg = 腿
cmu-medical-examine-part-leg-left = 左腿
cmu-medical-examine-part-leg-right = 右腿
cmu-medical-examine-part-foot = 脚
cmu-medical-examine-part-foot-left = 左脚
cmu-medical-examine-part-foot-right = 右脚
cmu-medical-examine-part-tail = 尾部
cmu-medical-examine-part-tail-left = 左侧尾部
cmu-medical-examine-part-tail-right = 右侧尾部
cmu-medical-examine-part-other = 其他
cmu-medical-examine-part-other-left = 左侧其他
cmu-medical-examine-part-other-right = 右侧其他