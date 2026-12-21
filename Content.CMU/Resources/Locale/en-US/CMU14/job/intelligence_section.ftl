cmu-department-intelligence-section = 情报科
cmu-department-intelligence-section-description = 一个隐秘的殖民地部门，负责收集情报、执行外勤小组任务，并维持一支小型武装力量。

cmu-job-supervisors-intel-handler = 负责指挥行动的人（管理员）
cmu-job-supervisors-intel-gru-spetsnaz-officer = GRU 特种部队军官
cmu-job-supervisors-intel-cia-sad-officer = CIA SAD 军官
cmu-job-supervisors-intel-sas-officer = 特别空勤团分遣队军官

cmu-job-name-intel-case-officer = 案件军官
cmu-job-description-intel-case-officer = 为情报科带领一支外勤小组。你携带真实的部门证件和一张殖民者掩护证件，以便融入殖民地。

cmu-job-name-intel-gru-spetsnaz-officer = GRU 特种部队军官
cmu-job-description-intel-gru-spetsnaz-officer = 带领情报科的 GRU 特种部队小组：重型护甲、重型武器，以及将人活着带回来的手段。
cmu-job-prefix-intel-gru-spetsnaz-officer = GRU OFF

cmu-job-name-intel-gru-spetsnaz-member = GRU 特种部队成员
cmu-job-description-intel-gru-spetsnaz-member = 在 GRU 特种部队军官麾下，于情报科的 GRU 特种部队小组中服役。
cmu-job-prefix-intel-gru-spetsnaz-member = GRU

cmu-job-name-intel-cia-sad-officer = CIA SAD 军官
cmu-job-description-intel-cia-sad-officer = 带领情报科的 CIA 特别活动处小组：一支轻装、可否认的武装力量。
cmu-job-prefix-intel-cia-sad-officer = SAD OFF

cmu-job-name-intel-cia-sad-member = CIA SAD 成员
cmu-job-description-intel-cia-sad-member = 在 CIA SAD 军官麾下，于情报科的 CIA 特别活动处小组中服役。
cmu-job-prefix-intel-cia-sad-member = SAD

cmu-job-name-intel-sas-officer = 特别空勤团分遣队军官
cmu-job-description-intel-sas-officer = 带领 SIS 的特别空勤团分遣队，即情报科的轻装三世界帝国武装力量。
cmu-job-prefix-intel-sas-officer = SAS OFF

cmu-job-name-intel-sas-member = 特别空勤团分遣队成员
cmu-job-description-intel-sas-member = 在特别空勤团分遣队军官麾下，于 SIS 的特别空勤团分遣队中服役。
cmu-job-prefix-intel-sas-member = SAS

cmu-spawn-role-intel-case-officer = 情报案件军官（CM14）
cmu-spawn-role-intel-gru-spetsnaz-officer = 情报 GRU 特种部队军官（CM14）
cmu-spawn-role-intel-gru-spetsnaz-member = 情报 GRU 特种部队成员（CM14）
cmu-spawn-role-intel-cia-sad-officer = 情报 CIA SAD 军官（CM14）
cmu-spawn-role-intel-cia-sad-member = 情报 CIA SAD 成员（CM14）
cmu-spawn-role-intel-sas-officer = 情报特别空勤团分遣队军官（CM14）
cmu-spawn-role-intel-sas-member = 情报特别空勤团分遣队成员（CM14）

cmu-access-intelligence-section = 情报科

cmu-radio-intel-section = 情报

reagent-name-cmu-intel-gru-sedative = 镇静剂
reagent-desc-cmu-intel-gru-sedative = 一种速效镇静剂，能让目标保持沉睡，直到它离开血液。

cmu-intel-briefcase-locked = {CAPITALIZE(THE($briefcase))}已上锁。你需要把钥匙拿在手中才能打开它。
cmu-intel-briefcase-wrong-key = 这把钥匙打不开{THE($briefcase)}。
cmu-intel-briefcase-cuff-gone = {THE($briefcase)}上的手铐已被割断。
cmu-intel-briefcase-hold-to-cuff = 将{THE($briefcase)}拿在手中以铐上。
cmu-intel-briefcase-cuffed = 你将{THE($briefcase)}铐在自己的手腕上。
cmu-intel-briefcase-uncuffed = {CAPITALIZE(THE($briefcase))}从你的手腕上松脱。
cmu-intel-briefcase-uncuffed-others = {CAPITALIZE(THE($user))}解开了{THE($briefcase)}上的手铐。
cmu-intel-briefcase-cut-start-self = 你开始割断{THE($briefcase)}上的手铐。
cmu-intel-briefcase-cut-start-others = {CAPITALIZE(THE($user))}开始割断{THE($wearer)}手腕上的公文包手铐。
cmu-intel-briefcase-cut-self = {THE($briefcase)}上的手铐被割断了。
cmu-intel-briefcase-cut-others = {CAPITALIZE(THE($user))}将{THE($briefcase)}从{THE($wearer)}的手腕上割下。
cmu-intel-briefcase-examine-cuffed = 它被铐在{THE($wearer)}的手腕上。
cmu-intel-briefcase-examine-cut = 它的手铐已被割断。
cmu-intel-briefcase-examine-free = 它的手铐敞开着。
cmu-intel-briefcase-examine-wearer = {CAPITALIZE(SUBJECT($wearer))} {CONJUGATE-HAVE($wearer)}一个铐在{POSS-ADJ($wearer)}手腕上的公文包。
cmu-intel-briefcase-verb-unlock = 解锁公文包手铐
cmu-intel-briefcase-verb-cut = 割断公文包手铐

cmu-intel-briefcase-key-verb-swallow = 吞下
cmu-intel-briefcase-key-mouth-blocked = 你的嘴被遮住了。
cmu-intel-briefcase-key-swallow-start = 你试图吞下{THE($key)}。
cmu-intel-briefcase-key-swallow-start-others = {CAPITALIZE(THE($user))}把什么东西放进了{POSS-ADJ($user)}嘴里。
cmu-intel-briefcase-key-swallowed = 你吞下了{THE($key)}。
cmu-intel-briefcase-key-swallowed-others = {CAPITALIZE(THE($user))}吞下了什么东西。
cmu-intel-swallowed-vomit-self = 有硬物被吐了出来！
cmu-intel-swallowed-vomit-others = 有东西随着{THE($user)}的呕吐物一起出来了。