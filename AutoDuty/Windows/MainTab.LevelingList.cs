using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AutoDuty.Data;
using AutoDuty.Helpers;
using AutoDuty.Logging;
using AutoDuty.Managers;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.ImGuiMethods;

namespace AutoDuty.Windows;

using Configurations;
using static Data.Classes;

internal static partial class MainTab
{
    private static AddLevelingDutyWindow? addDutyWindow;

    /// <summary>「选择副本」独立窗口（惰性创建并注册到 WindowSystem）。</summary>
    internal static AddLevelingDutyWindow AddDutyWindow
    {
        get
        {
            if (addDutyWindow == null)
            {
                addDutyWindow = new AddLevelingDutyWindow();
                Plugin.windowSystem.AddWindow(addDutyWindow);
            }

            return addDutyWindow;
        }
    }

    internal static void AddLevelingDuty(uint territoryType)
    {
        List<uint> main   = [.. LevelingHelper.levelingList];
        List<uint> noSkip = [.. LevelingListData.IfNoCutsceneSkip];
        List<uint> exp    = [.. LevelingListData.Experimental];

        if (main.Contains(territoryType) || noSkip.Contains(territoryType) || exp.Contains(territoryType))
            return;

        main.Add(territoryType);
        SaveLevelingLists(main, noSkip, exp);
    }

    internal static void RemoveLevelingDuty(uint territoryType)
    {
        List<uint> main   = [.. LevelingHelper.levelingList];
        List<uint> noSkip = [.. LevelingListData.IfNoCutsceneSkip];
        List<uint> exp    = [.. LevelingListData.Experimental];

        if (!main.Remove(territoryType) && !noSkip.Remove(territoryType) && !exp.Remove(territoryType))
            return;

        SaveLevelingLists(main, noSkip, exp);
    }

    private static void SaveLevelingLists(List<uint> main, List<uint> noSkip, List<uint> exp)
    {
        if (LevelingListData.Save(main, noSkip, exp, out string? error))
        {
            LevelingHelper.ResetLevelingDuties();
            ADLogging.Info($"Leveling list saved: {main.Count} main / {noSkip.Count} no-skip / {exp.Count} experimental");
        }
        else
        {
            ADLogging.ChatError(Loc.Get("MainTab.LevelingSaveFailed", error ?? string.Empty));
        }
    }

    /// <summary>「自动切换低等级职业继续练级」的设置区：切换等级 + 允许切换的职业。</summary>
    internal static void DrawAutoSwitchJobSettings()
    {
        if (!PlayerHelper.IsReady)
            return;

        ImGui.AlignTextToFramePadding();
        ImGui.Text(Loc.Get("MainTab.AutoSwitchJobLevel"));
        ImGui.SameLine();

        ImGui.SetNextItemWidth(100 * ImGuiHelpers.GlobalScale);
        int switchLevel = Configuration.Meta.AutoSwitchJobLevel;
        if (ImGui.InputInt("##AutoSwitchJobLevelInput", ref switchLevel, 1, 5))
        {
            Configuration.Meta.AutoSwitchJobLevel = Math.Clamp(switchLevel, 1, 100);
            ConfigurationProfileV2.Save();
        }

        ImGuiEx.TextWrapped(Loc.Get("MainTab.AutoSwitchJobListHint"));

        int columns = Math.Clamp((int)(ImGui.GetContentRegionAvail().X / (150 * ImGuiHelpers.GlobalScale)), 2, 5);
        ImGui.Columns(columns, "##AutoSwitchJobColumns", false);

        foreach (Job job in LevelingHelper.AutoSwitchCombatJobs)
        {
            List<uint> selectedJobs = Configuration.Meta.AutoSwitchJobList;
            bool selected = selectedJobs.Contains((uint)job);

            string jobName = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().GetRowOrDefault((uint)job)?.Name.ToString() ?? job.ToString();
            short level = PlayerHelper.GetCurrentLevelFromSheet(job);

            if (ImGui.Checkbox($"{jobName} Lv{level}###AutoSwitchJob_{(int)job}", ref selected))
            {
                if (selected)
                {
                    if (!selectedJobs.Contains((uint)job))
                        selectedJobs.Add((uint)job);
                }
                else
                {
                    selectedJobs.Remove((uint)job);
                }

                ConfigurationProfileV2.Save();
            }

            ImGui.NextColumn();
        }

        ImGui.Columns(1);
    }

    internal sealed class AddLevelingDutyWindow : Window
    {
        private string filter = string.Empty;

        public AddLevelingDutyWindow() : base(Loc.Get("MainTab.LevelingAddDuty") + "###AddLevelingDutyWindow", ImGuiWindowFlags.NoCollapse)
        {
            this.Size           = new Vector2(460, 560);
            this.SizeCondition  = ImGuiCond.FirstUseEver;
            this.RespectCloseHotkey = false;
        }

        public override void Draw()
        {
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##AddLevelingDutySearch", Loc.Get("MainTab.LevelingAddDutySearch"), ref this.filter, 128);

            HashSet<uint> current = [.. LevelingHelper.levelingList, .. LevelingListData.IfNoCutsceneSkip, .. LevelingListData.Experimental];

            IEnumerable<Content> candidates = ContentHelper.DictionaryContent.Values
                                                             .Where(x => x.ClassJobLevelRequired >= 15)
                                                             .Where(x => !current.Contains(x.TerritoryType))
                                                             .OrderBy(x => x.ClassJobLevelRequired)
                                                             .ThenBy(x => x.ItemLevelRequired)
                                                             .ThenBy(x => x.ExVersion);

            if (!string.IsNullOrWhiteSpace(this.filter))
                candidates = candidates.Where(x => (x.Name?.Contains(this.filter, StringComparison.OrdinalIgnoreCase) ?? false) ||
                                                   (x.EnglishName?.Contains(this.filter, StringComparison.OrdinalIgnoreCase) ?? false) ||
                                                   x.TerritoryType.ToString().Contains(this.filter, StringComparison.Ordinal));

            ImGui.BeginChild("##AddLevelingDutyCandidates", new Vector2(0, -1), true);

            int shown = 0;

            foreach (Content content in candidates)
            {
                shown++;

                if (ImGui.Selectable($"L{content.ClassJobLevelRequired} (i{content.ItemLevelRequired}) ({content.TerritoryType}) {content.Name}###add{content.TerritoryType}"))
                    AddLevelingDuty(content.TerritoryType);
            }

            if (shown == 0)
                ImGui.TextDisabled(Loc.Get("MainTab.LevelingAddDutyEmpty"));

            ImGui.EndChild();
        }
    }
}
