using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AutoDuty.Data;
using AutoDuty.Helpers;
using AutoDuty.Logging;
using AutoDuty.Managers;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace AutoDuty.Windows;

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
