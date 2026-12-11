using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AutoDuty.Data;
using AutoDuty.Helpers;
using AutoDuty.Logging;
using AutoDuty.Managers;
using Dalamud.Bindings.ImGui;

namespace AutoDuty.Windows;

using static Data.Classes;

internal static partial class MainTab
{
    private static string LevelingAddFilter = string.Empty;

    /// <summary>练级列表上方的 + 按钮弹出的「选择副本」窗口。</summary>
    private static void DrawAddLevelingDutyPopup()
    {
        if (!ImGui.BeginPopup("##AddLevelingDutyPopup"))
            return;

        ImGui.SetNextItemWidth(320);
        ImGui.InputTextWithHint("##AddLevelingDutySearch", Loc.Get("MainTab.LevelingAddDutySearch"), ref LevelingAddFilter, 128);

        HashSet<uint> current = [.. LevelingHelper.levelingList, .. LevelingListData.IfNoCutsceneSkip, .. LevelingListData.Experimental];

        IEnumerable<Content> candidates = ContentHelper.DictionaryContent.Values
                                                         .Where(x => x.ClassJobLevelRequired >= 15)
                                                         .Where(x => !current.Contains(x.TerritoryType))
                                                         .OrderBy(x => x.ClassJobLevelRequired)
                                                         .ThenBy(x => x.ItemLevelRequired)
                                                         .ThenBy(x => x.ExVersion);

        if (!string.IsNullOrWhiteSpace(LevelingAddFilter))
            candidates = candidates.Where(x => (x.Name?.Contains(LevelingAddFilter, StringComparison.OrdinalIgnoreCase) ?? false) ||
                                               (x.EnglishName?.Contains(LevelingAddFilter, StringComparison.OrdinalIgnoreCase) ?? false) ||
                                               x.TerritoryType.ToString().Contains(LevelingAddFilter, StringComparison.Ordinal));

        int shown = 0;

        ImGui.BeginChild("##AddLevelingDutyCandidates", new Vector2(340, 380), true);

        foreach (Content content in candidates)
        {
            shown++;

            if (ImGui.Selectable($"L{content.ClassJobLevelRequired} (i{content.ItemLevelRequired}) ({content.TerritoryType}) {content.Name}###add{content.TerritoryType}"))
            {
                AddLevelingDuty(content.TerritoryType);
                ImGui.CloseCurrentPopup();
                break;
            }
        }

        if (shown == 0)
            ImGui.TextDisabled(Loc.Get("MainTab.LevelingAddDutyEmpty"));

        ImGui.EndChild();
        ImGui.EndPopup();
    }

    private static void AddLevelingDuty(uint territoryType)
    {
        List<uint> main   = [.. LevelingHelper.levelingList];
        List<uint> noSkip = [.. LevelingListData.IfNoCutsceneSkip];
        List<uint> exp    = [.. LevelingListData.Experimental];

        if (main.Contains(territoryType) || noSkip.Contains(territoryType) || exp.Contains(territoryType))
            return;

        main.Add(territoryType);
        SaveLevelingLists(main, noSkip, exp);
    }

    private static void RemoveLevelingDuty(uint territoryType)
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
}
