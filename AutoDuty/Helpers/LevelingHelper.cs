using ECommons;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using AutoDuty.Logging;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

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

        // ---- 自动切换低等级职业继续练级 ----

        /// <summary>勾选框里列出的职业：全部战斗职业，不含青魔 / 驯兽师。</summary>
        internal static readonly Job[] AutoSwitchCombatJobs =
        [
            Job.PLD, Job.MNK, Job.WAR, Job.DRG, Job.BRD, Job.WHM, Job.BLM,
            Job.SMN, Job.SCH, Job.NIN, Job.MCH, Job.DRK, Job.AST, Job.SAM,
            Job.RDM, Job.GNB, Job.DNC, Job.RPR, Job.SGE, Job.VPR, Job.PCT,
        ];

        /// <summary>「达到此等级后切换」的等级线，限制在 1~100。</summary>
        internal static int AutoSwitchJobLevel => Math.Clamp(Configuration.Meta.AutoSwitchJobLevel, 1, 100);

        /// <summary>这个职业是否允许被切换过去：勾选列表为空 = 全部战斗职业（不含青魔 / 驯兽师）。</summary>
        internal static bool IsAutoSwitchJobAllowed(Job job)
        {
            if (Array.IndexOf(AutoSwitchCombatJobs, job) < 0)
                return false;

            List<uint> selected = Configuration.Meta.AutoSwitchJobList;
            return selected.Count == 0 || selected.Contains((uint)job);
        }

        /// <summary>当前职业是否已经达到切换等级线。</summary>
        internal static bool ShouldAutoSwitchJob() =>
            Configuration.Meta.AutoSwitchLowLevelJob &&
            PlayerHelper.GetCurrentLevelFromSheet(Player.Job) >= AutoSwitchJobLevel;

        /// <summary>挑一个「未到切换线、等级最低」的可选战斗职业；没有返回 null。</summary>
        internal static Job? FindAutoSwitchTargetJob()
        {
            Job?  best      = null;
            short bestLevel = short.MaxValue;

            foreach (Job job in AutoSwitchCombatJobs)
            {
                if (job == Player.Job || !IsAutoSwitchJobAllowed(job))
                    continue;

                short level = PlayerHelper.GetCurrentLevelFromSheet(job);

                // 等级 0 = 没开这个职业；< 15 连 Support 练级都进不去；>= 切换线的不再练
                if (level < 15 || level >= AutoSwitchJobLevel)
                    continue;

                if (level >= bestLevel)
                    continue;

                if (!TryGetGearsetForJob(job, out _, out _))
                    continue;

                best      = job;
                bestLevel = level;
            }

            return best;
        }

        /// <summary>找某个职业的套装条目（装备套装才会切职业）。</summary>
        internal static unsafe bool TryGetGearsetForJob(Job job, out int gearsetId, out short itemLevel)
        {
            gearsetId = -1;
            itemLevel = 0;

            RaptureGearsetModule* module = RaptureGearsetModule.Instance();
            if (module == null)
                return false;

            foreach (RaptureGearsetModule.GearsetEntry entry in module->Entries)
            {
                if (entry.ClassJob != (byte)job || !module->IsValidGearset(entry.Id))
                    continue;

                gearsetId = entry.Id;
                itemLevel = entry.ItemLevel;
                return true;
            }

            return false;
        }
    }
}
