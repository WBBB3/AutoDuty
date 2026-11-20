using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using ECommons;

namespace AutoDuty.Windows;

using Configurations;
using System.Collections.Generic;
using Achievement = Lumina.Excel.Sheets.Achievement;
using Vector2 = FFXIVClientStructs.FFXIV.Common.Math.Vector2;

public static partial class ConfigTab
{
    private static void DrawLoopsSettings()
    {
        //Start of Pre-Loop Settings
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
        bool preLoopHeader = ImGui.Selectable(Loc.Get("ConfigTab.PreLoop.Header"), PreLoopHeaderSelected, ImGuiSelectableFlags.DontClosePopups);
        ImGui.PopStyleVar();
        if (ImGui.IsItemHovered())
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (preLoopHeader)
            PreLoopHeaderSelected = !PreLoopHeaderSelected;

        if (PreLoopHeaderSelected)
        {
            bool preLoopEnabled = Configuration.Loop.Pre.Enabled;
            if (ImGui.Checkbox($"{Loc.Get("ConfigTab.PreLoop.Enable")}###PreLoopEnable", ref preLoopEnabled))
            {
                Configuration.Loop.Pre.Enabled = preLoopEnabled;
                ConfigurationProfileV2.Save();
            }

            if(ImGui.Button(Loc.Get("ConfigTab.PreLoop.ActionsCopyFromBetweenLoop")))
            {
                Configuration.Loop.Pre.Actions = Configuration.Loop.Between.Actions.JSONClone(ConfigurationMain.JsonSerializerSettings);
                Configuration.Loop.Pre.Actions.Add(new PlaylistPreLoopActionConfig());
                Configuration.Loop.Pre.Actions.RemoveAll(lac => lac is PlaylistSwitchLoopActionConfig);
                ConfigurationProfileV2.Save();
            }

            using (ImRaii.Disabled(!Configuration.Loop.Pre.Enabled))
                Configuration.Loop.Pre.Actions.OnGui("PreLoopActions", LoopActionCategory.Pre);
        }

        //Between Loop Settings
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
        bool betweenLoopHeader = ImGui.Selectable(Loc.Get("ConfigTab.BetweenLoop.Header"), BetweenLoopHeaderSelected, ImGuiSelectableFlags.DontClosePopups);
        ImGui.PopStyleVar();
        if (ImGui.IsItemHovered())
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (betweenLoopHeader)
            BetweenLoopHeaderSelected = !BetweenLoopHeaderSelected;

        if (BetweenLoopHeaderSelected)
        {
            ImGui.Columns(2, "##BetweenLoopHeaderColumns");

            bool betweenEnabled = Configuration.Loop.Between.Enabled;
            if (ImGui.Checkbox($"{Loc.Get("ConfigTab.BetweenLoop.Enable")}###BetweenLoopEnable", ref betweenEnabled))
            {
                Configuration.Loop.Between.Enabled = betweenEnabled;
                ConfigurationProfileV2.Save();
            }

            using (ImRaii.Disabled(!Configuration.Loop.Between.Enabled))
            {
                ImGui.NextColumn();

                bool executeLastLoop = Configuration.Loop.Between.ExecuteLastLoop;
                if (ImGui.Checkbox($"{Loc.Get("ConfigTab.BetweenLoop.RunOnLastLoop")}###BetweenLoopEnableLastLoop", ref executeLastLoop))
                {
                    Configuration.Loop.Between.ExecuteLastLoop = executeLastLoop;
                    ConfigurationProfileV2.Save();
                }

                ImGui.Columns(1);

                ImGui.Separator();
                Configuration.Loop.Between.Actions.OnGui("BetweenLoopActions");
                ImGui.Separator();

            }
        }

        //Loop Termination Settings
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
        bool terminationHeader = ImGui.Selectable(Loc.Get("ConfigTab.Termination.Header"), TerminationHeaderSelected, ImGuiSelectableFlags.DontClosePopups);
        ImGui.PopStyleVar();
        if (ImGui.IsItemHovered())
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (terminationHeader)
            TerminationHeaderSelected = !TerminationHeaderSelected;
        if (TerminationHeaderSelected == true)
        {
            Configuration.Loop.Termination.Draw();
        }

        ImGui.Separator();
    }
}
