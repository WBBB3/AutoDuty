using AutoDuty.Helpers;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using ECommons;
using ECommons.ImGuiMethods;

namespace AutoDuty.Windows;
using Configurations;
using Data;
using global::AutoDuty.Managers;
using System;
using System.Collections.Generic;
using System.Linq;
using static Data.Classes;
using static System.Net.Mime.MediaTypeNames;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

internal static partial class MainTab
{
    private static void DrawSearchBar()
    {
        // Set the maximum search to 10 characters
        const int inputMaxLength = 10;

        // Calculate the X width of the maximum amount of search characters
        float inputMaxWidth = ImGui.CalcTextSize("W").X * inputMaxLength;

        // Set the width of the search box to the calculated width
        ImGui.SetNextItemWidth(inputMaxWidth);

        ImGui.InputTextWithHint("##search", Loc.Get("MainTab.SearchDuties"), ref SearchText, inputMaxLength);

        // Apply filtering based on the search text
        if (SearchText.Length > 0)
            // Trim and convert to lowercase for case-insensitive search
            SearchText = SearchText.Trim().ToLower();
    }

    private static void DrawPathSelection()
    {
        if (Plugin.CurrentTerritoryContent == null || !PlayerHelper.IsReady)
            return;

        using ImRaii.DisabledDisposable? d = ImRaii.Disabled(InDungeon && Plugin is { Stage: > 0 });

        if (ContentPathsManager.DictionaryPaths.TryGetValue(Plugin.CurrentTerritoryContent.TerritoryType, out ContentPathsManager.ContentPathContainer? container))
        {
            List<ContentPathsManager.DutyPath> curPaths = container.Paths;
            if (curPaths.Count > 1)
            {
                int                              curPath       = Math.Clamp(Plugin.currentPath, 0, curPaths.Count - 1);

                Dictionary<string, JobWithRole>? pathSelection    = null;
                JobWithRole                      curJob = Player.Job.JobToJobWithRole();
                using (ImRaii.Disabled(curPath <= 0                                                                                           ||
                                       !Configuration.Meta.PathSelectionsByPath.ContainsKey(Plugin.CurrentTerritoryContent.TerritoryType) ||
                                       !(pathSelection = Configuration.Meta.PathSelectionsByPath[Plugin.CurrentTerritoryContent.TerritoryType])!.Any(kvp => kvp.Value.HasJob(Player.Job))))
                {
                    if (ImGui.Button(Loc.Get("MainTab.ClearSavedPath")))
                    {
                        foreach (KeyValuePair<string, JobWithRole> keyValuePair in pathSelection!)
                            pathSelection[keyValuePair.Key] &= ~curJob;

                        PathSelectionHelper.RebuildDefaultPaths(Plugin.CurrentTerritoryContent.TerritoryType);
                        ConfigurationProfileV2.Save();
                        if (!InDungeon)
                            container.SelectPath(out Plugin.currentPath);
                    }
                }

                ImGui.SameLine();
                ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X);
                if (ImGui.BeginCombo("##SelectedPath", curPaths[curPath].Name))
                {
                    foreach ((ContentPathsManager.DutyPath Value, int Index) path in curPaths.Select((value, index) => (Value: value, Index: index)))
                    {
                        if (ImGui.Selectable(path.Value.Name))
                        {
                            curPath = path.Index;
                            PathSelectionHelper.AddPathSelectionEntry(Plugin.CurrentTerritoryContent!.TerritoryType);
                            Dictionary<string, JobWithRole> pathJobs = Configuration.Meta.PathSelectionsByPath[Plugin.CurrentTerritoryContent.TerritoryType]!;
                            pathJobs.TryAdd(path.Value.FileName, JobWithRole.None);

                            foreach (string jobsKey in pathJobs.Keys)
                                pathJobs[jobsKey] &= ~curJob;

                            pathJobs[path.Value.FileName] |= curJob;

                            PathSelectionHelper.RebuildDefaultPaths(Plugin.CurrentTerritoryContent.TerritoryType);

                            ConfigurationProfileV2.Save();
                            Plugin.currentPath = curPath;
                            Plugin.LoadPath();
                        }
                        if (ImGui.IsItemHovered() && !path.Value.PathFile.Meta.Notes.All(x => x.IsNullOrEmpty()))
                            ImGui.SetTooltip(string.Join("\n", path.Value.PathFile.Meta.Notes));
                    }
                    ImGui.EndCombo();
                }
                ImGui.PopItemWidth();

                if (ImGui.IsItemHovered() && !curPaths[curPath].PathFile.Meta.Notes.All(x => x.IsNullOrEmpty()))
                    ImGui.SetTooltip(string.Join("\n", curPaths[curPath].PathFile.Meta.Notes));

            }
        }
    }

    private static void DrawTerminationNotice()
    {
        if (Configuration.Loop.Termination.Enabled &&
            (Configuration.Loop.Termination.StopLevel      ||
             Configuration.Loop.Termination.StopNoRestedXP ||
             Configuration.Loop.Termination.StopItemQty    ||
             Configuration.Loop.Termination.TerminationBLUSpellsEnabled))
            ImGui.TextColoredWrapped(EzColor.Cyan, Loc.Get("MainTab.TerminationNotice"));
    }

    private static void LoadPlaylist(Playlist playlist)
    {
        playlist.AdjustToCurrentChar();
        Plugin.PlaylistCurrent = playlist;
        playlistName           = playlist.Name;
    }

}
