detailed-examine-verb-text = 详细检查
detailed-examine-verb-message = 查看他们的详细角色描述。
detailed-examine-window-title = 详细检查

detailed-examine-age = 年龄
detailed-examine-height = 身高
detailed-examine-weight = 体重
detailed-examine-weight-value = { $weight } 磅
detailed-examine-build = 体型
detailed-examine-skin-tone = 肤色
detailed-examine-hair-color = 发色
detailed-examine-eye-color = 瞳色
detailed-examine-allegiance = 效忠
detailed-examine-origin = 出身
detailed-examine-full-description = 完整角色描述
detailed-examine-medical-record = 医疗记录
detailed-examine-criminal-record = 犯罪记录
detailed-examine-general-record = 一般记录

detailed-examine-age-tooltip = 角色的年龄。
detailed-examine-height-tooltip = 角色的身高，以英尺'英寸表示。
detailed-examine-weight-tooltip = 角色的体重，以磅为单位。
detailed-examine-build-tooltip = 角色的体格。
detailed-examine-skin-tone-tooltip = 与角色肤色最接近的命名颜色。
detailed-examine-hair-color-tooltip = 与角色发色最接近的命名颜色。
detailed-examine-eye-color-tooltip = 与角色瞳色最接近的命名颜色。
detailed-examine-allegiance-tooltip = 角色声明的效忠对象。
detailed-examine-origin-tooltip = 角色的出身。
detailed-examine-full-description-tooltip = 角色外貌与举止的完整描述。
detailed-examine-medical-record-tooltip = 角色的医疗记录。残疾特质会自动列出。
detailed-examine-criminal-record-tooltip = 角色的犯罪记录。
detailed-examine-general-record-tooltip = 角色的一般记录。

medical-record-disability-line = 患有 { $trait }。
medical-record-allergy-line = 对 { $reagent } 过敏。

build-type-thin = 瘦削
build-type-lean = 精瘦
build-type-average = 普通
build-type-athletic = 健壮
build-type-muscular = 肌肉发达
build-type-broad = 宽厚
build-type-stocky = 敦实
build-type-heavyset = 魁梧

faction-roster-console-window-title = 人员名册
faction-roster-console-refresh-button = 刷新
faction-roster-console-count = 已登记 { $count } { $count ->
        [one] 份档案
       *[other] 份档案
    }
faction-roster-console-colonist-job = 殖民者
faction-roster-console-count-tooltip = 当前在册的人员数量。
faction-roster-console-refresh-tooltip = 重新查询名册以获取新加入或已离开的人员。
faction-roster-console-entry-tooltip = 点击打开 { $name } 的完整档案。
faction-roster-console-heading = 人员名册
faction-roster-console-count-filtered = 显示 { $shown } / { $count } 份档案
faction-roster-console-search = 按姓名或职位搜索……
faction-roster-console-empty = 暂无人员档案
faction-roster-console-no-match = 未找到匹配人员
faction-roster-console-open = 打开 >
faction-roster-console-footer = 选择一条记录，查看完整档案。
faction-roster-dossier-subheading = { $job } // 人员档案
faction-roster-dossier-short-examine = 简要信息
faction-roster-dossier-statistics = 身体数据
faction-roster-dossier-not-recorded = 未记录
faction-roster-dossier-none = 暂无记录。
faction-roster-dossier-footer = 档案由本人填写，信息可能不完整。

cmu-edit-description-verb = 编辑描述
cmu-edit-description-title = 编辑描述
cmu-edit-description-hint = 更改仅在本回合有效。你保存的角色不受影响。
cmu-edit-description-short = 简短考查文本
cmu-edit-description-full = 完整角色描述
cmu-edit-description-limit = { $count }/{ $max }
cmu-edit-description-save = 保存
cmu-edit-description-cancel = 取消
faction-roster-dossier-print = PRINT FILE
faction-roster-print-name = personnel file ({$name})
faction-roster-print-content = [head=2]PERSONNEL FILE[/head]
    {"["}bold]{$name}[/bold], {$job}

    Age: {$age}
    Height: {$height}
    Weight: {$weight}
    Build: {$build}
    Skin tone: {$skin}
    Hair: {$hair}
    Eyes: {$eyes}
    Allegiance: {$allegiance}
    Origin: {$origin}
    Religion: {$religion}
    {"["}bold]Description[/bold]
    {$description}
    {"["}bold]Medical record[/bold]
    {$medical}
    {"["}bold]Criminal record[/bold]
    {$criminal}
    {"["}bold]General record[/bold]
    {$general}
