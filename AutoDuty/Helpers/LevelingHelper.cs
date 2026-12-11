using ECommons;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using AutoDuty.Logging;

namespace AutoDuty.Helpers
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Data;
    using IPC;
    using static Data.Classes;

    internal static class LevelingHelper
    {
        private static Content[] levelingDuties = [];

        public static void ResetLevelingDuties() =>
            levelingDuties = [];

        // 清单本体已外置：内嵌默认 Data/leveling.json + 配置目录 leveling.json 用户覆盖（见 LevelingListData）
        public static IReadOnlyList<uint> levelingList             => LevelingListData.Main;
        public static IReadOnlyList<uint> levelingListExperimental => LevelingListData.Experimental;

        internal static Content[] LevelingDuties
        {
            get
            {
                if (levelingDuties.Length <= 0)
                {
                    IEnumerable<uint> ids = levelingList;

                    // 装了 SkipCutscene / Skippy 时跳过 L50~61 那批补充副本（原版行为）
                    if (!(IPCSubscriber_Common.IsReady("SkipCutscene") || Skippy_IPCSubscriber.MSQSkipEnabled()))
                        ids = ids.Concat(LevelingListData.IfNoCutsceneSkip);

                    if (Configuration.DutyConfig.LevelingListExperimentalEntries)
                        ids = ids.Concat(levelingListExperimental);

                    levelingDuties = [.. ids.Select(id => ContentHelper.DictionaryContent.GetValueOrDefault(id)).Where(c => c != null).Cast<Content>().OrderBy(x => x.ClassJobLevelRequired).ThenBy(x => x.ItemLevelRequired).ThenBy(x => x.ExVersion).ThenBy(x => x.DawnIndex)];
                }
                return levelingDuties;
            }
        }

        internal static Content? SelectHighestLevelingRelevantDuty(LevelingMode mode)
        {
            Content? curContent = null;
            short lvl = PlayerHelper.GetCurrentLevelFromSheet();
            ADLogging.Debug($"Leveling Mode: Searching for highest relevant leveling duty, Player Level: {lvl}");
            CombatRole combatRole = Player.Job.GetCombatRole();

            bool trust = mode.IsTrustLeveling();
            if (trust)
            {
                if (TrustHelper.Members.All(tm => !tm.Value.LevelIsSet))
                {
                    ADLogging.Debug($"Leveling Mode: All trust members levels are not set, returning");
                    return null;
                }

                TrustMember?[] memberTest = new TrustMember?[3];

                switch (mode)
                {
                    case LevelingMode.Trust_Group:
                    {
                        foreach ((TrustMemberName _, TrustMember member) in TrustHelper.Members)
                        {
                            if (member.Level < lvl && member.Level < member.LevelCap && member.LevelIsSet && memberTest.CanSelectMember(member, combatRole))
                                lvl = (short)member.Level;
                            ADLogging.Debug($"Leveling Mode: Checking {member.Name} level which is {member.Level}, lowest level is now {lvl}");
                        }

                        break;
                    }
                    case LevelingMode.Trust_Solo:
                    {
                        int memberIndex = 0;
                        foreach ((TrustMemberName _, TrustMember member) in TrustHelper.Members.OrderByDescending(tm => tm.Value.Level))
                        {
                            if (member.LevelIsSet && memberTest.CanSelectMember(member, combatRole)) 
                                memberTest[memberIndex++] = member;
                            ADLogging.Debug($"Leveling Mode: Checking {member.Name} level which is {member.Level}");

                            if (memberIndex >= 3)
                            {
                                short newLvl = (short)(memberTest[2]?.Level ?? 0);

                                if (newLvl < lvl)
                                    lvl = newLvl;
                                break;
                            }
                        }

                        if (memberIndex < 3)
                        {
                            ADLogging.Debug($"Leveling Mode: Not enough trust members available for solo leveling, returning");
                            return null;
                        }

                        break;
                    }
                    default:
                        throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
                }
            }

            if ((lvl < 15 && !trust) || (trust && lvl < 71) || combatRole == CombatRole.NonCombat || lvl >= 100)
            {
                ADLogging.Debug($"Leveling Mode: Lowest level is out of range (support<15 and trust<71) at {lvl} or we are not on a combat role {combatRole} or we (support) or we and all trust members are capped, returning");
                return null;
            }

            LevelingDuties.Each(x => ADLogging.Debug($"Leveling Mode: Duties: {x.Name} CanRun: {x.CanRun(lvl)}{(trust ? $" | CanTrustRun : {x.CanTrustRun()}" : "")}"));
            curContent = LevelingDuties.LastOrDefault(x => x.CanRun(lvl, trust ? DutyMode.Trust : DutyMode.None));

            ADLogging.Debug($"Leveling Mode: We found {curContent?.Name ?? "no duty"} to run");

            if (trust && curContent != null)
                if (!TrustHelper.SetLevelingTrustMembers(curContent, mode))
                {
                    ADLogging.Debug($"Leveling Mode: We were unable to set our LevelingTrustMembers");
                    curContent = null;
                }

            return curContent;
        }
    }
}
