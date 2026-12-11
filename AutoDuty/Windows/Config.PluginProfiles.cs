using AutoDuty.Helpers;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using ECommons.ImGuiMethods;

namespace AutoDuty.Windows;

using Configurations;
using System;
using System.Collections.Generic;
using Achievement = Lumina.Excel.Sheets.Achievement;
using Vector2 = FFXIVClientStructs.FFXIV.Common.Math.Vector2;

public static partial class ConfigTab
{
    private static void DrawPluginProfilesSettings()
    {
        if (ConfigurationMain.Instance.profileByPluginName.Count == 0)
            return;

        ImGui.Separator();
        ImGui.Spacing();
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));

        ImGui.SetItemAllowOverlap();
        if (ImGui.Selectable(Loc.Get("ConfigTab.PluginConfig.Header"), PluginConfigHeaderSelected, ImGuiSelectableFlags.DontClosePopups))
            PluginConfigHeaderSelected = !PluginConfigHeaderSelected;

        ImGui.PopStyleVar();
        if (ImGui.IsItemHovered())
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

        if (PluginConfigHeaderSelected)
        {
            if (!ImGui.BeginChild("##PluginConfig", new Vector2(0, 100), flags: ImGuiWindowFlags.NoBackground))
                return;

            ImGui.Columns(3, "PluginConfig_Columns");
            string? pluginToRemove = null;

            foreach ((string plugin, Guid profileGuid) in ConfigurationMain.Instance.profileByPluginName)
            {
                ImGui.Text(plugin);
                ImGui.NextColumn();

                using (ImRaii.ComboDisposable configCombo = ImRaii.Combo($"##Config{plugin}Combo", ConfigurationMain.Instance.GetProfileByGuid(profileGuid)?.Name ?? "Invalid profile"))
                {
                    if (configCombo)
                        foreach (Guid key in ConfigurationMain.Instance.ConfigGuids)
                        {
                            ConfigurationMain.ProfileData? profile = ConfigurationMain.Instance.GetProfileByGuid(key);

                            if (profile == null)
                                continue;

                            ImGui.SetItemAllowOverlap();
                            if (ImGui.Selectable($"###{key}ConfigSelectable", key == ConfigurationMain.Instance.ActiveProfileGuid))
                            {
                                ConfigurationMain.Instance.profileByPluginName[plugin] = key;
                                break;
                            }

                            ImGui.SameLine(0);
                            ImGui.Text(profile.Name);
                        }
                }

                ImGui.NextColumn();
                using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
                using (ImRaii.PushColor(ImGuiCol.Button, ImGuiHelper.AccentRed with { W = 0.15f.Scale() }))
                using (ImRaii.PushColor(ImGuiCol.Text, ImGuiHelper.AccentRed))
                using (ImRaii.PushFont(UiBuilder.IconFont))
                {
                    if (ImGui.Button($"{FontAwesomeIcon.TrashAlt.ToIconString()}###deleteprofileplugin{plugin}", new Vector2(28f.Scale(), 0)))
                        pluginToRemove = plugin;
                }

                ImGui.NextColumn();

            }

            if(pluginToRemove != null)
                ConfigurationMain.Instance.profileByPluginName.Remove(pluginToRemove);

            ImGui.Columns(1);
            ImGui.EndChild();
        }
    }
}
