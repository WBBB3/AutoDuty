using System.Collections.Generic;
using System.Linq;

using AutoDuty.Logging;

namespace AutoDuty.Helpers
{
    using Data;
    using Managers;
    using static Data.Classes;

    /// <summary>
    /// 古武 / 魂武的预设副本列表（只含 4 人本，数组顺序就是跑本顺序）。
    /// <para>列表里的 TerritoryType 对应 AutoDuty 自己的路径文件；构建时筛掉没有路径的项。</para>
    /// <para>名称走 <see cref="Loc"/>，加在 Localization/&lt;lang&gt;/MainTab.json 的 MainTab 节点下。</para>
    /// </summary>
    internal static class RelicDutyLists
    {
        internal readonly record struct Preset(string Key, string LocKey, uint[] Territories, DutyMode Mode = DutyMode.Regular, int Count = 1);

        // 古武：i80 的 2 个本
        private static readonly uint[] ZodiacI80 = [159, 167];

        // 古武：魂灵九书，一本书一条预设（书序固定，已按游戏表核对普通/困难版本）
        private static readonly uint[] ZodiacBook1 = [1037, 1042, 363];   // 火天文书·第一卷：塔姆塔拉16 / 石卫塔41 / 无限城市街50
        private static readonly uint[] ZodiacBook2 = [1038, 1330, 362];   // 水天文书·第一卷：铜铃铜山17 / 泽梅尔44 / 野营地困难50
        private static readonly uint[] ZodiacBook3 = [1036, 1331, 360];   // 风天文书·第一卷：沙斯塔夏15 / 黄金谷47 / 日影地困难50
        private static readonly uint[] ZodiacBook4 = [1041, 159, 349];    // 火天文书·第二卷：野营地32 / 放浪神50 / 铜铃铜山困难50
        private static readonly uint[] ZodiacBook5 = [1039, 167, 350];    // 水天文书·第二卷：托托拉克24 / 无限城50 / 静语庄园困难50
        private static readonly uint[] ZodiacBook6 = [1040, 349, 362];    // 风天文书·第二卷：静语庄园28 / 铜铃铜山困难50 / 野营地困难50
        private static readonly uint[] ZodiacBook7 = [1267, 350, 360];    // 火狱文书·第一卷：喀恩35 / 静语庄园困难50 / 日影地困难50
        private static readonly uint[] ZodiacBook8 = [1303, 160, 363];    // 水狱文书·第一卷：樵鸣洞38 / 天狼星50 / 无限城市街50
        private static readonly uint[] ZodiacBook9 = [1245, 167, 160];    // 土天文书·第一卷：日影地20 / 无限城50 / 天狼星50

        // 古武：黄道四任务，8 个波次 × 2 个本（按任务顺序，已核对困难版本）
        private static readonly uint[] ZodiacBraves =
        [
            1330, 362,   // 滴水之恩 1-2
            360, 1062,   // 滴水之恩 3-4
            1331, 350,   // 挑战未知的工匠 1-2
            363, 387,    // 挑战未知的工匠 3-4
            159, 349,    // 激情与梦想 1-2
            361, 367,    // 激情与梦想 3-4
            167, 160, 373,   // 慈母手中物 1-3
            365,         // 慈母手中物 4
        ];

        // 古武：i80 的 5 个讨伐（Trial 模式；顺序按要求：奇美拉、海德拉、三蛮神）
        private static readonly uint[] ZodiacTrials = [368, 369, 292, 294, 293];

        // 魂武：i275 的 12 个普通歼灭战（Trial 模式，按任务顺序）
        private static readonly uint[] AnimaTrials =
        [
            292, 294, 293,          // 伊弗利特 / 迦楼罗 / 泰坦
            1067, 281, 374, 377,    // 莫古力贤王 / 利维亚桑 / 拉姆 / 希瓦
            432, 436, 517, 576, 637 // 罗波那 / 俾斯麦 / 萨菲洛特 / 索菲娅 / 祖尔宛
        ];

        // 刷光：古武 镇魂/本我（极莫古力 96 加成、极火 32）
        private static readonly uint[] ZodiacLightTrials = [364, 295];

        // 刷光：魂武 真元灵（极女神 / 极鬼神，各 32 点）
        private static readonly uint[] AnimaLightTrials = [577, 638];

        // 魂武：觉醒 i200，10 个本
        private static readonly uint[] AnimaAwaken = [1062, 387, 367, 1063, 188, 189, 1366, 1064, 1065, 1066];

        // 魂武：真元灵 i270，3 个本
        private static readonly uint[] AnimaTrue = [519, 578, 617];

        internal static IReadOnlyList<Preset> Presets { get; } =
        [
            new("zodiac-i80",     "MainTab.RelicPresetZodiacI80",    ZodiacI80),
            new("zodiac-trials",  "MainTab.RelicPresetZodiacTrials", ZodiacTrials, DutyMode.Trial),
            new("zodiac-book-1",  "MainTab.RelicPresetBook1",        ZodiacBook1),
            new("zodiac-book-2",  "MainTab.RelicPresetBook2",        ZodiacBook2),
            new("zodiac-book-3",  "MainTab.RelicPresetBook3",        ZodiacBook3),
            new("zodiac-book-4",  "MainTab.RelicPresetBook4",        ZodiacBook4),
            new("zodiac-book-5",  "MainTab.RelicPresetBook5",        ZodiacBook5),
            new("zodiac-book-6",  "MainTab.RelicPresetBook6",        ZodiacBook6),
            new("zodiac-book-7",  "MainTab.RelicPresetBook7",        ZodiacBook7),
            new("zodiac-book-8",  "MainTab.RelicPresetBook8",        ZodiacBook8),
            new("zodiac-book-9",  "MainTab.RelicPresetBook9",        ZodiacBook9),
            new("zodiac-braves",  "MainTab.RelicPresetZodiacBraves", ZodiacBraves),
            new("anima-awaken",   "MainTab.RelicPresetAnimaAwaken",  AnimaAwaken),
            new("anima-true",     "MainTab.RelicPresetAnimaTrue",    AnimaTrue),
            new("anima-trials",   "MainTab.RelicPresetAnimaTrials",   AnimaTrials,  DutyMode.Trial),
            new("zodiac-light",   "MainTab.RelicPresetZodiacLight",   ZodiacLightTrials, DutyMode.Trial),
            new("anima-light",    "MainTab.RelicPresetAnimaLight",    AnimaLightTrials,  DutyMode.Trial),
        ];

        /// <summary>预设的显示名（按当前语言）。</summary>
        internal static string NameOf(Preset preset) => Loc.Get(preset.LocKey);

        /// <summary>把预设变成可载入的 Playlist；没有路径的副本会跳过并记日志。</summary>
        internal static Playlist Build(Preset preset)
        {
            List<PlaylistEntry> entries = [];

            foreach (uint territory in preset.Territories)
            {
                if (!ContentPathsManager.DictionaryPaths.ContainsKey(territory)
                    || !ContentHelper.DictionaryContent.ContainsKey(territory))
                {
                    ADLogging.Warning($"Relic preset '{preset.Key}': no content/path for TerritoryType {territory}, skipped");
                    continue;
                }

                entries.Add(new PlaylistEntry
                {
                    Id       = territory,
                    DutyMode = preset.Mode,
                    unsynced = true,
                    count    = preset.Count,
                });
            }

            return new Playlist { Name = NameOf(preset), Entries = entries };
        }
    }
}
