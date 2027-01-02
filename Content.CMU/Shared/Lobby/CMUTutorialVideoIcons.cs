namespace Content.Shared.CMU14.Lobby;

/// <summary>Picks the tactical map icon of the job that a tutorial video is about.</summary>
public static class CMUTutorialVideoIcons
{
    /// <summary>The first icon with a word in the title wins, so longer names come before those they contain.</summary>
    private static readonly (string Icon, string[] Words)[] Icons =
    [
        ("ce", ["总工程师", "chief engineer"]),
        ("mt", ["维护技师", "maintenance tech"]),
        ("ot", ["军械技师", "军械", "ordnance"]),
        ("engi", ["工程", "工兵", "engineer", "combat tech"]),
        ("field_doctor", ["战地医生", "field doctor"]),
        ("doctor", ["医生", "手术", "doctor", "surgery"]),
        ("nurse", ["护士", "nurse"]),
        ("researcher", ["研究员", "researcher"]),
        ("medic", ["医疗", "急救", "medic", "corpsman"]),
        ("smartgunner", ["智能枪", "重机枪", "机枪手", "smartgun", "smart gun"]),
        ("spec", ["武器专家", "专家", "specialist"]),
        ("rto", ["无线电", "通讯兵", "radio"]),
        ("tl", ["火力小队长", "火力组长", "fireteam leader"]),
        ("leader", ["队长", "班长", "squad leader"]),
        ("xo", ["副指挥官", "executive officer"]),
        ("co", ["指挥官", "舰长", "commanding officer"]),
        ("so", ["参谋", "staff officer"]),
        ("io", ["情报", "intel"]),
        ("dcc", ["机组主管", "crew chief"]),
        ("gp", ["炮艇", "gunship"]),
        ("pilot", ["飞行", "空投艇", "运输机", "pilot", "dropship"]),
        ("warden", ["看守", "warden"]),
        ("mp", ["宪兵", "military police"]),
        ("cargo", ["货仓", "军需", "后勤", "cargo", "requisition"]),
        ("cl", ["联络官", "liaison"]),
        ("synth", ["合成人", "synth"]),
        ("surv", ["幸存者", "殖民者", "survivor"]),
        ("predator_young", ["铁血", "yautja", "predator"]),
        ("xenoqueen", ["女王", "皇后", "queen"]),
        ("larva", ["幼虫", "larva"]),
        ("parasite", ["抱脸", "寄生体", "facehugger", "parasite"]),
        ("lesser_drone", ["次级雄蜂", "小型虫", "lesser drone"]),
        ("drone", ["雄蜂", "工蜂", "drone"]),
        ("hivelord", ["巢主", "hivelord"]),
        ("burrower", ["掘地者", "burrower"]),
        ("carrier", ["搬运者", "carrier"]),
        ("runner", ["奔跑者", "runner"]),
        ("lurker", ["潜伏者", "lurker"]),
        ("ravager", ["蹂躏者", "ravager"]),
        ("sentinel", ["哨卫", "sentinel"]),
        ("spitter", ["喷吐者", "spitter"]),
        ("boiler", ["沸腾者", "boiler"]),
        ("praetorian", ["禁卫", "praetorian"]),
        ("defender", ["防御者", "defender"]),
        ("warrior", ["战士", "warrior"]),
        ("crusher", ["碾压者", "crusher"]),
        ("xeno", ["异形", "xeno"]),
        ("private", ["步枪手", "陆战队员", "新兵", "新手", "入门", "rifleman", "marine", "beginner"]),
    ];

    public static IEnumerable<string> Known
    {
        get
        {
            foreach (var (icon, _) in Icons)
                yield return icon;
        }
    }

    /// <returns>The state in map_blips.rsi, or null if the title names no job.</returns>
    public static string? Guess(string title)
    {
        foreach (var (icon, words) in Icons)
        {
            foreach (var word in words)
            {
                if (title.Contains(word, StringComparison.OrdinalIgnoreCase))
                    return icon;
            }
        }

        return null;
    }
}
