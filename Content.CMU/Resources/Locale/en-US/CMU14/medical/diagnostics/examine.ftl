cmu-medical-examine-wound-line = [color=red]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-HAVE($target) } { $wounds } on { POSS-ADJ($target) } { $part }.[/color]
cmu-medical-examine-fracture-line = [color=#dca94c]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-HAVE($target) } { $fracture } in { POSS-ADJ($target) } { $part }.[/color]
cmu-medical-examine-wounds-line = [color=red]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-HAVE($target) } wounds: { $parts }.[/color]
cmu-medical-examine-fractures-line = [color=#dca94c]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-HAVE($target) } fractures: { $parts }.[/color]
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

cmu-medical-examine-and = and
cmu-medical-examine-active-bleeding = active bleeding
cmu-medical-examine-charred-burn-tissue = charred burn tissue
cmu-medical-examine-severed = SEVERED
cmu-medical-detailed-examine-severed = severed
cmu-medical-examine-stump-tourniquet = tourniquet on the stump
cmu-medical-examine-stump-bleeding = the stump is squirting blood
cmu-medical-examine-external-bleeding-detailed = external bleeding: { $tier }
cmu-medical-examine-burn-eschar-detailed = burn eschar: charred tissue
cmu-medical-examine-burn-eschar-header = Burn Eschar
cmu-medical-examine-charred-tissue = charred tissue
cmu-medical-examine-arterial-bleeding-header = Arterial Bleeding
cmu-medical-examine-wound-indef = a { $stage }
cmu-medical-examine-treated-wounds = { $count ->
    [one] wound treated
   *[other] wounds treated
}
cmu-medical-examine-fracture-simple = a simple fracture
cmu-medical-examine-fracture-simple-stabilized = a stabilized simple fracture
cmu-medical-examine-fracture-compound = a compound fracture
cmu-medical-examine-fracture-compound-stabilized = a stabilized compound fracture
cmu-medical-examine-fracture-shattered = a shattered bone
cmu-medical-examine-fracture-shattered-stabilized = a stabilized shattered bone
cmu-medical-examine-fracture-default = a broken bone
cmu-medical-examine-fracture-hairline = hairline fracture
cmu-medical-examine-fracture-hairline-stabilized = stabilized hairline fracture
cmu-medical-examine-wound-title-bullet = Bullet Wounds
cmu-medical-examine-wound-title-stab = Stab Wounds
cmu-medical-examine-wound-title-slash = Slash Wounds
cmu-medical-examine-wound-title-crush = Crush Wounds
cmu-medical-examine-wound-title-burn = Burns
cmu-medical-examine-wound-title-blast = Blast Wounds
cmu-medical-examine-wound-title-fragment = Fragment Wounds
cmu-medical-examine-wound-title-surgical = Surgical Wounds
cmu-medical-examine-wound-title-default = Wounds
cmu-medical-examine-severity-minor = Minor
cmu-medical-examine-severity-moderate = Moderate
cmu-medical-examine-severity-severe = Severe
cmu-medical-examine-severity-massive = Massive
cmu-medical-examine-treated = treated
cmu-medical-examine-untreated = untreated
cmu-medical-examine-bleed-tier-none = none
cmu-medical-examine-bleed-tier-minor = minor
cmu-medical-examine-bleed-tier-moderate = moderate
cmu-medical-examine-bleed-tier-severe = severe
cmu-medical-examine-bleed-tier-arterial = arterial
cmu-medical-examine-part-head = Head
cmu-medical-examine-part-head-left = Left head
cmu-medical-examine-part-head-right = Right head
cmu-medical-examine-part-torso = Torso
cmu-medical-examine-part-torso-left = Left torso
cmu-medical-examine-part-torso-right = Right torso
cmu-medical-examine-part-arm = Arm
cmu-medical-examine-part-arm-left = Left arm
cmu-medical-examine-part-arm-right = Right arm
cmu-medical-examine-part-hand = Hand
cmu-medical-examine-part-hand-left = Left hand
cmu-medical-examine-part-hand-right = Right hand
cmu-medical-examine-part-leg = Leg
cmu-medical-examine-part-leg-left = Left leg
cmu-medical-examine-part-leg-right = Right leg
cmu-medical-examine-part-foot = Foot
cmu-medical-examine-part-foot-left = Left foot
cmu-medical-examine-part-foot-right = Right foot
cmu-medical-examine-part-tail = Tail
cmu-medical-examine-part-tail-left = Left tail
cmu-medical-examine-part-tail-right = Right tail
cmu-medical-examine-part-other = Other
cmu-medical-examine-part-other-left = Left other
cmu-medical-examine-part-other-right = Right other
