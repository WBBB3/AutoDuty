using AutoDuty.Logging;
using AutoDuty.Helpers;
using AutoDuty.IPC;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using ECommons.ImGuiMethods;

namespace AutoDuty.Windows;
using Configurations;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Data;
using ECommons.PartyFunctions;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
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
    internal static ContentPathsManager.ContentPathContainer? DutySelected;
    internal static readonly (string Normal, string GameFont) Digits = ("0123456789", "");

    private static          int    CurrentStepIndex = -1;
    private static readonly string PathsURL         = "https://github.com/erdelf/AutoDuty/tree/master/AutoDuty/Paths";

    // New search text field for filtering duties
    private static string SearchText    = string.Empty;
    public static string playlistName = string.Empty;

    internal static void Draw()
    {
        MainWindow.CurrentTabName = "Main";

        DutyMode     dutyMode     = Configuration.Meta.DutyModeEnum;
        LevelingMode levelingMode = Plugin.LevelingModeEnum;

        if (InDungeon)
        {
            if (Plugin.CurrentTerritoryContent == null || Plugin.CurrentTerritoryContent.TerritoryType != Svc.ClientState.TerritoryType)
            {
                Plugin.LoadPath();
            }
            else
            {
                ImGui.AlignTextToFramePadding();
                float progress = VNavmesh_IPCSubscriber.IsEnabled ? VNavmesh_IPCSubscriber.Nav_BuildProgress : 0;
                if (progress >= 0)
                {
                    ImGui.Text(Loc.Get("MainTab.MeshLoading", Plugin.CurrentTerritoryContent.Name));
                    ImGui.SameLine();
                    ImGui.ProgressBar(progress, new Vector2(200, 0));
                }
                else
                {
                    ImGui.Text(Loc.Get("MainTab.MeshLoadedPath", Plugin.CurrentTerritoryContent.Name, ContentPathsManager.DictionaryPaths.ContainsKey(Plugin.CurrentTerritoryContent.TerritoryType) ? Loc.Get("MainTab.Loaded") : Loc.Get("MainTab.None")));
                }

                ImGui.Separator();
                ImGui.Spacing();

                if (dutyMode == DutyMode.Trust && Plugin.CurrentTerritoryContent != null)
                {
                    ImGui.Columns(3);
                    using (ImRaii.Disabled())
                        DrawTrustMembers(Plugin.CurrentTerritoryContent);
                    ImGui.Columns(1);
                    ImGui.Spacing();
                }

                if (Plugin.CurrentTerritoryContent?.DutyModes.HasFlag(DutyMode.Crucible) == true)
                {
                    DrawCrucible(true);
                    ImGui.Separator();
                    ImGui.Spacing();
                }

                DrawPathSelection();
                if (!Plugin.States.HasFlag(PluginState.Looping) && !Plugin.Overlay.IsOpen)
                    MainWindow.GotoAndActions();
                using (ImRaii.Disabled(!VNavmesh_IPCSubscriber.IsEnabled || !InDungeon || !VNavmesh_IPCSubscriber.Nav_IsReady || !BossMod_IPCSubscriber.IsEnabled))
                {
                    using (ImRaii.Disabled(!InDungeon || !ContentPathsManager.DictionaryPaths.ContainsKey(Plugin.CurrentTerritoryContent.TerritoryType)))
                    {
                        if (Plugin.Stage == 0)
                        {
                            if (ImGui.Button(Loc.Get("MainTab.Start")))
                            {
                                Plugin.LoadPath();
                                CurrentStepIndex = -1;
                                if (Plugin.mainListClicked)
                                    Plugin.Run(Svc.ClientState.TerritoryType, 0, !Plugin.mainListClicked);
                                else
                                    Plugin.Run(Svc.ClientState.TerritoryType);
                            }
                        }
                        else
                        {
                            MainWindow.StopResumePause();
                        }

                        ImGui.SameLine(0, 15);
                    }
                    ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(Loc.Get("MainTab.Times")).X * 1.1f.Scale());
                    MainWindow.LoopsConfig();
                    ImGui.PopItemWidth();

                    if(dutyMode == DutyMode.Variant)
                    {
                        using ImRaii.ItemWidthDisposable _ = ImRaii.ItemWidth(150 * ImGuiHelpers.GlobalScale);
                        ImGui.AlignTextToFramePadding();
                        ImGui.Text(Loc.Get("MainTab.CurrentVariantPath"));
                        using ImRaii.DisabledDisposable __ = ImRaii.Disabled(Configuration.Meta.AutoDutyModeEnum == AutoDutyMode.Playlist);
                        ImGui.SameLine();
                        byte variantPath = Plugin.VariantPath;
                        ImGui.InputByte($"###Path", ref variantPath, 1);
                        Plugin.VariantPath = variantPath;
                    }

                    DrawTerminationNotice();

                    if (!ImGui.BeginListBox("##MainList", new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetContentRegionAvail().Y))) return;

                    if ((VNavmesh_IPCSubscriber.IsEnabled || Configuration.DutyConfig.UsingAlternativeMovementPlugin) &&
                        (BossMod_IPCSubscriber.IsEnabled  || Configuration.DutyConfig.UsingAlternativeBossPlugin)     &&
                        (RSR_IPCSubscriber.IsEnabled      || BossMod_IPCSubscriber.IsEnabled || Configuration.DutyConfig.UsingAlternativeRotationPlugin))
                    {
                        foreach ((PathAction Value, int Index) item in Plugin.Actions.Select((Value, Index) => (Value, Index))) item.Value.DrawCustomText(item.Index, () => ItemClicked(item));
                        //var text = item.Value.Name.StartsWith("<--", StringComparison.InvariantCultureIgnoreCase) ? item.Value.Note : $"{item.Value.ToCustomString()}";
                        ////////////////////////////////////////////////////////////////
                        if (CurrentStepIndex != Plugin.indexer && CurrentStepIndex > -1 && Plugin.Stage > 0)
                        {
                            float lineHeight = ImGui.GetTextLineHeightWithSpacing();
                            CurrentStepIndex = Plugin.indexer;
                            if (CurrentStepIndex > 1)
                                ImGui.SetScrollY((CurrentStepIndex - 1) * lineHeight);
                        }
                        else if (CurrentStepIndex == -1 && Plugin.Stage > 0)
                        {
                            CurrentStepIndex = 0;
                            ImGui.SetScrollY(CurrentStepIndex);
                        }

                        if (InDungeon && Plugin is { Actions.Count: < 1 } && !ContentPathsManager.DictionaryPaths.ContainsKey(Plugin.CurrentTerritoryContent.TerritoryType))
                            ImGui.TextColored(new Vector4(0, 255, 0, 1),
                                              Loc.Get("MainTab.NoPathFound", TerritoryName.GetTerritoryName(Plugin.CurrentTerritoryContent.TerritoryType).Split('|')[1].Trim(), Plugin.CurrentTerritoryContent.TerritoryType.ToString(), Plugin.pathsDirectory.FullName.Replace('\\', '/'), PathsURL));
                    }
                    else
                    {
                        if (!VNavmesh_IPCSubscriber.IsEnabled && !Configuration.DutyConfig.UsingAlternativeMovementPlugin)
                            ImGui.TextColored(new Vector4(255, 0, 0, 1), Loc.Get("MainTab.RequiresVNavmesh"));
                        if (!BossMod_IPCSubscriber.IsEnabled && !Configuration.DutyConfig.UsingAlternativeBossPlugin)
                            ImGui.TextColored(new Vector4(255, 0, 0, 1), Loc.Get("MainTab.RequiresBossMod"));
                        if (!Wrath_IPCSubscriber.IsEnabled && !RSR_IPCSubscriber.IsEnabled && !BossMod_IPCSubscriber.IsEnabled && !Configuration.DutyConfig.UsingAlternativeRotationPlugin)
                            ImGui.TextColored(new Vector4(255, 0, 0, 1), Loc.Get("MainTab.RequiresRotation"));
                    }
                    ImGui.EndListBox();
                }
            }
        }
        else
        {
            if (!Plugin.States.HasFlag(PluginState.Looping) && !Plugin.Overlay.IsOpen)
                MainWindow.GotoAndActions();

            using (ImRaii.Disabled(Plugin.States.HasFlag(PluginState.Looping)))
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(ImGuiHelper.StateGoodColor, Loc.Get("MainTab.SelectMode"));
                ImGui.SameLine(0);
                ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X);
                if (ImGui.BeginCombo("##AutoDutyModeEnum", Loc.Get($"MainTab.Modes.{Configuration.Meta.AutoDutyModeEnum}")))
                {
                    foreach (AutoDutyMode mode in Enum.GetValues(typeof(AutoDutyMode)))
                        if (ImGui.Selectable(Loc.Get($"MainTab.Modes.{mode}"), Configuration.Meta.AutoDutyModeEnum == mode))
                        {
                            Configuration.Meta.AutoDutyModeEnum = mode;
                            ConfigurationProfileV2.Save();
                        }

                    if (ImGui.Selectable(Loc.Get("MainTab.Modes.NoviceHall")))
                    {
                        Configuration.Meta.AutoDutyModeEnum = AutoDutyMode.Playlist;
                        LoadPlaylist(NoviceHelper.CreatePlaylist());
                    }
                    ImGui.EndCombo();
                }
                ImGui.PopItemWidth();
            }

            using (ImRaii.Disabled(Plugin.CurrentTerritoryContent == null))
            {
                if (!Plugin.States.HasFlag(PluginState.Looping))
                {
                    if (ImGui.Button(Loc.Get("MainTab.Run")))
                    {
                        bool synced = !QueueHelper.ShouldBeUnSynced();
                        if (Configuration.Meta.DutyModeEnum == DutyMode.None)
                            MainWindow.ShowPopup(Loc.Get("MainTab.Error"), Loc.Get("MainTab.ErrorSelectVersion"));
                        else if (Svc.Party.PartyId > 0 && Configuration.Meta.DutyModeEnum is DutyMode.Support or DutyMode.Squadron or DutyMode.Trust)
                            MainWindow.ShowPopup(Loc.Get("MainTab.Error"), Loc.Get("MainTab.ErrorNotInParty"));
                        else if (Configuration is { Meta.DutyModeEnum: DutyMode.Regular, DutyConfig.OverridePartyValidation: false } && synced && UniversalParty.Length < 4)
                            MainWindow.ShowPopup(Loc.Get("MainTab.Error"), Loc.Get("MainTab.ErrorGroupOf4"));
                        else if (Configuration is { Meta.DutyModeEnum: DutyMode.Regular, DutyConfig.OverridePartyValidation: false } && synced && !ObjectHelper.PartyValidation())
                            MainWindow.ShowPopup(Loc.Get("MainTab.Error"), Loc.Get("MainTab.ErrorPartyMakeup"));
                        else if (Configuration.Meta is { DutyModeEnum: DutyMode.Crucible } && CrucibleTeam.For(Configuration.Meta.Crucible.TeamMode).Count < 3)
                            MainWindow.ShowPopup(Loc.Get("MainTab.Error"), Loc.Get("MainTab.Crucible.MinimumTeamCount"));
                        else if (ContentPathsManager.DictionaryPaths.ContainsKey(Plugin.CurrentTerritoryContent?.TerritoryType ?? 0))
                            Plugin.Run();
                        else
                            MainWindow.ShowPopup(Loc.Get("MainTab.Error"), Loc.Get("MainTab.ErrorNoPath", Plugin.CurrentTerritoryContent?.TerritoryType.ToString() ?? "", Plugin.CurrentTerritoryContent?.Name ?? ""));
                    }
                }
                else
                {
                    MainWindow.StopResumePause();
                }
            }

            using (ImRaii.Disabled(Plugin.States.HasFlag(PluginState.Looping)))
            {
                switch (Configuration.Meta.AutoDutyModeEnum)
                {
                    case AutoDutyMode.Looping:
                    {
                        using (ImRaii.Disabled(Plugin.CurrentTerritoryContent == null))
                        {
                            ImGui.SameLine(0, 15);
                            ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(Loc.Get("MainTab.Times")).X * 1.1f.Scale());
                            MainWindow.LoopsConfig();
                            ImGui.PopItemWidth();
                        }

                        ImGui.AlignTextToFramePadding();
                        ImGui.TextColored(Configuration.Meta.DutyModeEnum == DutyMode.None ? ImGuiHelper.StateBadColor : ImGuiHelper.StateGoodColor, Loc.Get("MainTab.SelectDutyMode"));
                        ImGui.SameLine(0);
                        ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X);
                        if (ImGui.BeginCombo("##DutyModeEnum", Loc.Get($"MainTab.DutyModes.{Configuration.Meta.DutyModeEnum}"), ImGuiComboFlags.HeightLargest))
                        {
                            foreach (DutyMode mode in Enum.GetValues(typeof(DutyMode)))
                                //if(mode is not DutyMode.NoviceHall)
                                if (ImGui.Selectable(Loc.Get($"MainTab.DutyModes.{mode}"), Configuration.Meta.DutyModeEnum == mode))
                                {
                                    Configuration.Meta.DutyModeEnum = mode;
                                    ConfigurationProfileV2.Save();
                                }

                            ImGui.EndCombo();
                        }
                        ImGui.PopItemWidth();

                        if (Configuration.Meta.DutyModeEnum != DutyMode.None)
                        {
                            if (Configuration.Meta.DutyModeEnum is DutyMode.Support or DutyMode.Trust)
                            {
                                ImGui.AlignTextToFramePadding();
                                ImGui.TextColored(Plugin.LevelingModeEnum == LevelingMode.None ? ImGuiHelper.StateBadColor : ImGuiHelper.StateGoodColor, Loc.Get("MainTab.SelectLevelingMode"));
                                ImGui.SameLine(0);

                                ImGuiComponents.HelpMarker(Loc.Get("MainTab.LevelingModeHelp", Configuration.Meta.DutyModeEnum != DutyMode.Trust ?
                                                                                                   string.Empty : Loc.Get("MainTab.LevelingModeHelpTrust")));
                                ImGui.SameLine(0);
                                ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X);
                                if (ImGui.BeginCombo("##LevelingModeEnum", Plugin.LevelingModeEnum switch
                                    {
                                        LevelingMode.None => Loc.Get("MainTab.LevelingModes.None"),
                                        _ => Loc.Get("MainTab.LevelingModes."+Plugin.LevelingModeEnum)
                                    }))
                                {
                                    if (ImGui.Selectable(Loc.Get("MainTab.LevelingModes.None"), Plugin.LevelingModeEnum == LevelingMode.None))
                                    {
                                        Plugin.LevelingModeEnum = LevelingMode.None;
                                           ConfigurationProfileV2.Save();
                                    }

                                    LevelingMode autoLevelMode = (Configuration.Meta.DutyModeEnum == DutyMode.Support ? LevelingMode.Support : LevelingMode.Trust_Group);
                                    if (ImGui.Selectable(Loc.Get("MainTab.LevelingModes."+autoLevelMode)+"##LevelingModeComboAuto", Plugin.LevelingModeEnum == autoLevelMode))
                                    {
                                        Plugin.LevelingModeEnum = autoLevelMode;
                                        ConfigurationProfileV2.Save();

                                        Configuration.Loop.Pre.Actions.RunConfig<AutoEquipLoopActionConfig>();
                                    }

                                    if (Configuration.Meta.DutyModeEnum == DutyMode.Trust)
                                        if (ImGui.Selectable(Loc.Get("MainTab.LevelingModes." + "Trust_Solo") + "##LevelingModeComboTrustGroup", Plugin.LevelingModeEnum == LevelingMode.Trust_Solo))
                                        {
                                            Plugin.LevelingModeEnum = LevelingMode.Trust_Solo;
                                            ConfigurationProfileV2.Save();

                                            Configuration.Loop.Pre.Actions.RunConfig<AutoEquipLoopActionConfig>();
                                        }

                                    ImGui.EndCombo();
                                }

                                ImGui.PopItemWidth();
                            }

                            if (Configuration.Meta.DutyModeEnum == DutyMode.Support && levelingMode == LevelingMode.Support)
                            {
                                bool preferTrust = Configuration.Meta.PreferTrustOverSupportLeveling;
                                if (ImGui.Checkbox(Loc.Get("MainTab.PreferTrust"), ref preferTrust))
                                {
                                    Configuration.Meta.PreferTrustOverSupportLeveling = preferTrust;
                                    ConfigurationProfileV2.Save();
                                }
                            }

                            if (Plugin.LevelingEnabled)
                            {
                                bool experimentalEntries = Configuration.DutyConfig.LevelingListExperimentalEntries;
                                if (ImGui.Checkbox(Loc.Get("Runtime.UI.Experimental") + "###Include Testing/Unstable Dungeons", ref experimentalEntries))
                                {
                                    Configuration.DutyConfig.LevelingListExperimentalEntries = experimentalEntries;
                                   ConfigurationProfileV2.Save();
                                }

                                ImGuiEx.HelpMarker(Loc.Get("Runtime.UI.ExperimentalHelp"));

                                // 自动切换低等级职业继续练级
                                bool autoSwitchJob = Configuration.Meta.AutoSwitchLowLevelJob;
                                if (ImGui.Checkbox(Loc.Get("MainTab.AutoSwitchJob") + "###AutoSwitchLowLevelJob", ref autoSwitchJob))
                                {
                                    Configuration.Meta.AutoSwitchLowLevelJob = autoSwitchJob;
                                    ConfigurationProfileV2.Save();
                                }

                                ImGuiComponents.HelpMarker(Loc.Get("MainTab.AutoSwitchJobHelp"));

                                if (Configuration.Meta.AutoSwitchLowLevelJob)
                                    DrawAutoSwitchJobSettings();
                            }

                            if (Configuration.Meta.DutyModeEnum == DutyMode.Squadron)
                            {
                                bool squadronLowest = Configuration.Meta.SquadronAssignLowestMembers;
                                if (ImGui.Checkbox(Loc.Get("MainTab.UseLowestMembers"), ref squadronLowest))
                                {
                                    Configuration.Meta.SquadronAssignLowestMembers = squadronLowest;
                                    ConfigurationProfileV2.Save();
                                }
                            }

                            if (Configuration.Meta.DutyModeEnum == DutyMode.Crucible && Player.Available)
                                DrawCrucible(false);

                            if (Configuration.Meta.DutyModeEnum == DutyMode.Trust && Player.Available)
                            {
                                ImGui.Separator();
                                if (DutySelected is { Content.TrustMembers.Count: > 0 })
                                {
                                    ImGuiEx.LineCentered(() => ImGuiEx.TextUnderlined(Loc.Get("MainTab.SelectTrustParty")));

                                    TrustHelper.ResetTrustIfInvalid();
                                    for (int i = 0; i < Configuration.SelectedTrustMembers.Length; i++)
                                    {
                                        TrustMemberName? member = Configuration.SelectedTrustMembers[i];

                                        if (member is null)
                                            continue;

                                        if (DutySelected.Content.TrustMembers.All(x => x.MemberName != member))
                                        {
                                            ADLogging.Debug($"Killing {member}");
                                            Configuration.SelectedTrustMembers[i] = null;
                                        }
                                    }

                                    ImGui.Columns(3);
                                    using (ImRaii.Disabled(Plugin.TrustLevelingEnabled && TrustHelper.Members.Any(tm => tm.Value.Level < tm.Value.LevelCap))) DrawTrustMembers(DutySelected.Content);

                                    //ImGui.Columns(3, null, false);
                                    if (DutySelected.Content.TrustMembers.Count == 7)
                                        ImGui.NextColumn();

                                    if (ImGui.Button(Loc.Get("MainTab.Refresh"), new Vector2(ImGui.GetContentRegionAvail().X, 0)))
                                    {
                                        if (InventoryHelper.CurrentItemLevel < 370)
                                            Plugin.LevelingModeEnum = LevelingMode.None;
                                        TrustHelper.ClearCachedLevels();

                                        SchedulerHelper.ScheduleAction("Refresh Levels - ShB", () => TrustHelper.GetLevels(ContentHelper.DictionaryContent[837u]),  () => TrustHelper.State == ActionState.None);
                                        SchedulerHelper.ScheduleAction("Refresh Levels - EW",  () => TrustHelper.GetLevels(ContentHelper.DictionaryContent[952u]),  () => TrustHelper.State == ActionState.None);
                                        SchedulerHelper.ScheduleAction("Refresh Levels - DT",  () => TrustHelper.GetLevels(ContentHelper.DictionaryContent[1167u]), () => TrustHelper.State == ActionState.None);
                                    }

                                    ImGui.NextColumn();
                                    ImGui.Columns(1);
                                }
                                else if (ImGui.Button(Loc.Get("MainTab.RefreshTrustLevels")))
                                {
                                    if (InventoryHelper.CurrentItemLevel < 370)
                                        Plugin.LevelingModeEnum = LevelingMode.None;
                                    TrustHelper.ClearCachedLevels();

                                    SchedulerHelper.ScheduleAction("Refresh Levels - ShB", () => TrustHelper.GetLevels(ContentHelper.DictionaryContent[837u]),  () => TrustHelper.State == ActionState.None);
                                    SchedulerHelper.ScheduleAction("Refresh Levels - EW",  () => TrustHelper.GetLevels(ContentHelper.DictionaryContent[952u]),  () => TrustHelper.State == ActionState.None);
                                    SchedulerHelper.ScheduleAction("Refresh Levels - DT",  () => TrustHelper.GetLevels(ContentHelper.DictionaryContent[1167u]), () => TrustHelper.State == ActionState.None);
                                }
                            }

                            DrawPathSelection();
                            ImGui.Separator();

                            DrawSearchBar();
                            ImGui.SameLine();
                            bool hideUnavailableDuties = Configuration.Meta.HideUnavailableDuties;
                            if (ImGui.Checkbox(Loc.Get("MainTab.HideUnavailable"), ref hideUnavailableDuties))
                            {
                                Configuration.Meta.HideUnavailableDuties = hideUnavailableDuties;
                                ConfigurationProfileV2.Save();
                            }

                            if (Configuration.Meta.DutyModeEnum is DutyMode.Regular or DutyMode.Trial or DutyMode.Raid)
                            {
                                bool metaUnsynced = Configuration.Meta.Unsynced;
                                if (ImGuiEx.CheckboxWrapped(Loc.Get("MainTab.Unsynced"), ref metaUnsynced))
                                {
                                    Configuration.Meta.Unsynced = metaUnsynced;
                                    ConfigurationProfileV2.Save();
                                }
                            }
                        }

                        break;
                    }
                    case AutoDutyMode.Playlist:
                        ImGui.Separator();
                        break;
                    default:
                        Configuration.Meta.AutoDutyModeEnum = AutoDutyMode.Looping;
                        break;
                }
                if (Player.Available)
                {
                    if (EzThrottler.Throttle("MainTabRemainingDungeonThrottle", 2000))
                    {
                        if (ConfigurationMain.Instance.dutyCountResetDate <= DateTime.UtcNow)
                            ConfigurationMain.Instance.dutyCountSinceReset.Clear();
                    }

                    ImGui.SameLine();
                    ImGui.Text($"|{Loc.Get("MainTab.DungeonsRemaining", Math.Max(0, 100 - ConfigurationMain.Instance.dutyCountSinceReset.GetValueOrDefault(Player.CID, 0)))}");
                    ImGuiComponents.HelpMarker(Loc.Get("MainTab.DungeonsRemainingExplanation"));
                }

                DrawTerminationNotice();

                if (Configuration.Meta.AutoDutyModeEnum == AutoDutyMode.Playlist)
                {
                    using ImRaii.DisabledDisposable _ = ImRaii.Disabled(Plugin.States != PluginState.None);

                    ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X - 180 * ImGuiHelpers.GlobalScale);
                    ImGui.SetItemAllowOverlap();
                    using (ImRaii.ComboDisposable configCombo = ImRaii.Combo("##PlaylistCombo", Plugin.PlaylistCurrent.Name))
                    {
                        if (configCombo)
                            for (int index = 0; index < ConfigurationMain.Instance.Playlists.Count; index++)
                            {
                                Playlist playlist = ConfigurationMain.Instance.Playlists[index];

                                float textX = ImGui.GetCursorPosX();
                                ImGui.SetItemAllowOverlap();
                                if (ImGui.Selectable($"###{playlist.Name}_{index}PlaylistSelectable", playlist.Name == Plugin.PlaylistCurrent.Name))
                                    LoadPlaylist(playlist);

                                ImGui.SameLine(textX);
                                ImGui.Text(playlist.Name);
                            }
                    }

                    ImGui.PopItemWidth();

                    ImGui.SameLine(0, 15f);

                    using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl || Plugin.PlaylistCurrent.Name == ConfigurationMain.PLAYLISTNAME_EPHEMERAL))
                    {
                        if (ImGuiComponents.IconButton(FontAwesomeIcon.TrashAlt))
                        {
                            ConfigurationMain.Instance.Playlists.RemoveAll(p => p.Name == Plugin.PlaylistCurrent.Name);

                            LoadPlaylist(ConfigurationMain.Instance.Playlists[0]);

                           ConfigurationProfileV2.Save();
                        }
                    }

                    if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                        ImGui.SetTooltip(Loc.Get("MainTab.Playlist.DeleteHelp"));

                    ImGui.InputText("##PlaylistNameInput", ref playlistName);
                    ImGui.SameLine();
                    using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl || playlistName == ConfigurationMain.PLAYLISTNAME_EPHEMERAL))
                    {
                        if (ImGuiComponents.IconButton(FontAwesomeIcon.Save))
                        {
                            Playlist clone = Plugin.PlaylistCurrent.JSONClone(ConfigurationMain.JsonSerializerSettings);

                            int index = ConfigurationMain.Instance.Playlists.IndexOf(playlist => playlist.Name == playlistName);
                            if (index == -1)
                            {
                                clone.Name = playlistName;
                                ConfigurationMain.Instance.Playlists.Add(clone);
                                LoadPlaylist(clone);
                            }
                            else
                            {
                                ConfigurationMain.Instance.Playlists[index] = clone;
                            }

                            ConfigurationProfileV2.Save();
                        }
                    }

                    if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                        ImGui.SetTooltip(Loc.Get("MainTab.Playlist.SaveHelp"));

                    // 古武 / 魂武的预设副本列表：载入成临时列表，按 Ctrl + 保存可存进「我的列表」
                    ImGui.Spacing();
                    ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X - 160 * ImGuiHelpers.GlobalScale);

                    using (ImRaii.ComboDisposable presetCombo = ImRaii.Combo("##RelicPresetCombo", Loc.Get("MainTab.RelicPresetLabel")))
                    {
                        if (presetCombo)
                        {
                            foreach (RelicDutyLists.Preset preset in RelicDutyLists.Presets)
                            {
                                if (ImGui.Selectable(RelicDutyLists.NameOf(preset) + "###RelicPreset_" + preset.Key))
                                {
                                    playlistName = RelicDutyLists.NameOf(preset);
                                    LoadPlaylist(RelicDutyLists.Build(preset));
                                }
                            }
                        }
                    }

                    ImGui.PopItemWidth();

                    if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                        ImGui.SetTooltip(Loc.Get("MainTab.RelicPresetHelp"));
                }

                ushort ilvl = InventoryHelper.CurrentItemLevel;
                if (!ImGui.BeginListBox("##DutyList", new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetContentRegionAvail().Y)))
                    return;

                if (VNavmesh_IPCSubscriber.IsEnabled && BossMod_IPCSubscriber.IsEnabled)
                {
                    if (PlayerHelper.IsReady)
                        switch (Configuration.Meta.AutoDutyModeEnum)
                        {
                            case AutoDutyMode.Looping:
                                if (Player.Job.GetCombatRole() == CombatRole.NonCombat)
                                {
                                    ImGuiEx.TextWrapped(new Vector4(255, 1, 0, 1), Loc.Get("MainTab.SwitchCombatJob"));
                                }
                                else if (Player.Job is not Job.BST && Configuration.Meta.DutyModeEnum is DutyMode.Crucible)
                                {
                                    ImGuiEx.TextWrapped(new Vector4(0, 1, 1, 1), Loc.Get("MainTab.CrucibleRestriction"));
                                }
                                else if (Player.Job is Job.BLU or Job.BST && Configuration.Meta.DutyModeEnum is not (DutyMode.Regular or DutyMode.Trial or DutyMode.Raid or DutyMode.Crucible))
                                {
                                    ImGuiEx.TextWrapped(new Vector4(0, 1, 1, 1), Loc.Get("MainTab.LimitedJobRestriction"));
                                }
                                else if (Plugin.LevelingModeEnum != LevelingMode.None)
                                {
                                    if (Player.Job.GetCombatRole() == CombatRole.NonCombat ||
                                        (Plugin.LevelingModeEnum.IsTrustLeveling() &&
                                         (ilvl < 370 || Plugin.currentPlayerItemLevelAndClassJob.Value != null && Plugin.currentPlayerItemLevelAndClassJob.Value != Player.Job)))
                                    {
                                        ADLogging.Debug($"You are on a non-compatible job: {Player.Job.GetCombatRole()}, or your doing trust and your iLvl({ilvl}) is below 370, or your iLvl has changed, Disabling Leveling Mode");
                                        Plugin.LevelingModeEnum = LevelingMode.None;
                                    }
                                    else if (ilvl > 0 && ilvl != Plugin.currentPlayerItemLevelAndClassJob.Key)
                                    {
                                        ADLogging.Debug($"Your iLvl has changed, Selecting new Duty.");
                                        Plugin.CurrentTerritoryContent = LevelingHelper.SelectHighestLevelingRelevantDuty(Plugin.LevelingModeEnum);
                                    }
                                    else
                                    {
                                        ImGuiEx.TextWrapped(new Vector4(0, 1, 0, 1), Loc.Get("MainTab.LevelingModeStatus", Player.Level.ToString(), ilvl.ToString()));

                                        // 练级清单编辑：+ 打开「选择副本」窗口，行首 - 移除；都写回 ConfigDirectory/leveling.json
                                        if (ImGui.SmallButton("+##AddLevelingDuty"))
                                        {
                                            AddDutyWindow.IsOpen = true;
                                            AddDutyWindow.BringToFront();
                                        }
                                        if (ImGui.IsItemHovered())
                                            ImGui.SetTooltip(Loc.Get("MainTab.LevelingAddDuty"));

                                        foreach ((Content Value, int Index) item in LevelingHelper.LevelingDuties.Select((value, index) => (Value: value, Index: index)))
                                        {
                                            if (Configuration.Meta.DutyModeEnum == DutyMode.Trust && !item.Value.DutyModes.HasFlag(DutyMode.Trust))
                                                continue;
                                            bool disabled = !item.Value.CanRun();
                                            if (!Configuration.Meta.HideUnavailableDuties || !disabled)
                                            {
                                                using (ImRaii.PushId((int)item.Value.TerritoryType))
                                                {
                                                    if (ImGui.SmallButton("-##RemoveLevelingDuty"))
                                                        RemoveLevelingDuty(item.Value.TerritoryType);
                                                    if (ImGui.IsItemHovered())
                                                        ImGui.SetTooltip(Loc.Get("MainTab.LevelingRemoveDuty"));
                                                    ImGui.SameLine();

                                                    using (ImRaii.Disabled(disabled))
                                                    {
                                                        ImGuiEx.TextWrapped(item.Value == Plugin.CurrentTerritoryContent ? new Vector4(0, 1, 1, 1) : new Vector4(1, 1, 1, 1),
                                                                            $"L{item.Value.ClassJobLevelRequired} (i{item.Value.ItemLevelRequired}): {item.Value.EnglishName}");
                                                        using (ImRaii.Enabled())
                                                        {
                                                            if (LevelingHelper.levelingListExperimental.Contains(item.Value.TerritoryType))
                                                                ImGuiEx.HelpMarker(Loc.Get("Runtime.UI.ExperimentalDuty"), symbolOverride: FontAwesomeIcon.ExclamationTriangle.ToIconString(), color: EzColor.Yellow);
                                                            if (item.Value.TerritoryType == 1048u)
                                                                ImGuiEx.HelpMarker(Loc.Get("Runtime.UI.CutsceneSkip"), symbolOverride: FontAwesomeIcon.ExclamationTriangle.ToIconString(), color: EzColor.Blue);
                                                        }
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                                else
                                {
                                    Dictionary<uint, Content> dictionary = ContentHelper.DictionaryContent.Where(x => x.Value.DutyModes.HasFlag(Configuration.Meta.DutyModeEnum)).ToDictionary();

                                    if (dictionary.Count > 0 && PlayerHelper.IsReady)
                                    {
                                        short level = PlayerHelper.GetCurrentLevelFromSheet();
                                        foreach ((uint _, Content content) in dictionary)
                                        {
                                            // Apply search filter
                                            if (!string.IsNullOrWhiteSpace(SearchText) && !(content.Name?.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ?? false))
                                                continue; // Skip duties that do not match the search text

                                            bool canRun = content.CanRun(level);
                                            using (ImRaii.Disabled(!canRun))
                                            {
                                                if (Configuration.Meta.HideUnavailableDuties && !canRun)
                                                    continue;
                                                if (ImGui.Selectable($"L{content.ClassJobLevelRequired} (i{content.ItemLevelRequired}) ({content.TerritoryType}) {content.Name}", DutySelected?.ID == content.TerritoryType))
                                                {
                                                    DutySelected                   = ContentPathsManager.DictionaryPaths[content.TerritoryType];
                                                    Plugin.CurrentTerritoryContent = content;
                                                    DutySelected.SelectPath(out Plugin.currentPath);
                                                }
                                            }
                                        }
                                    }
                                    else
                                    {
                                        if (PlayerHelper.IsReady)
                                            ImGuiEx.TextWrapped(new Vector4(0, 1, 0, 1), Loc.Get("MainTab.SelectSupportTrust"));
                                    }
                                }

                                break;
                            case AutoDutyMode.Playlist:
                                unsafe
                                {
                                    RaptureGearsetModule* gearsetModule = RaptureGearsetModule.Instance();
                                    for (int i = 0; i < Plugin.PlaylistCurrent.Entries.Count; i++)
                                    {
                                        PlaylistEntry entry = Plugin.PlaylistCurrent.Entries[i];

                                        ImGui.AlignTextToFramePadding();
                                        ImGui.SetItemAllowOverlap();
                                        if (ImGui.Selectable($"{i}:##Playlist{i+1}Entry", Plugin.playlistIndex == i, ImGuiSelectableFlags.AllowItemOverlap))
                                            Plugin.playlistIndex = i;
                                        ImGui.SameLine(0, 10);

                                        //ImGui.AlignTextToFramePadding();
                                        //ImGui.Text($"{i}:"); // {entry.dutyMode} {entry.id}");
                                        //ImGui.SameLine(0, 0);
                                        ContentPathsManager.ContentPathContainer entryContainer = ContentPathsManager.DictionaryPaths[entry.Id];
                                        Content                                  entryContent   = ContentHelper.DictionaryContent[entry.Id];

                                        ImGui.PushItemWidth(80f.Scale());
                                        if (ImGui.InputInt($"##Playlist{i}Count", ref entry.count, step: 1, stepFast: 2, @"%dx"))
                                            entry.count = Math.Max(1, entry.count);

                                        ImGui.PopItemWidth();
                                        ImGui.SameLine();
                                        ImGui.PushItemWidth(115f.Scale());
                                        if (ImGui.BeginCombo($"##Playlist{i}GearsetSelection", entry.gearset != null ? gearsetModule->GetGearset(entry.gearset.Value)->NameString : Loc.Get("MainTab.CurrentGearset")))
                                        {
                                            if (ImGui.Selectable(Loc.Get("MainTab.CurrentGearset"), entry.gearset == null))
                                                entry.gearset = null;

                                            for (int g = 0; g < gearsetModule->NumGearsets; g++)
                                            {
                                                RaptureGearsetModule.GearsetEntry* gearset = gearsetModule->GetGearset(g);
                                                if (((Job)gearset->ClassJob).GetCombatRole() == CombatRole.NonCombat)
                                                    continue;

                                                if (ImGui.Selectable(gearset->NameString, entry.gearset == gearset->Id))
                                                    entry.gearset = gearset->Id;
                                            }

                                            ImGui.EndCombo();
                                        }
                                        ImGui.PopItemWidth();
                                        ImGui.SameLine();

                                        ImGui.PushItemWidth(80f.Scale());
                                        if (ImGui.BeginCombo($"##Playlist{i}DutyModeEnum", Loc.Get($"MainTab.DutyModes.{entry.DutyMode}")))
                                        {
                                            foreach (DutyMode mode in Enum.GetValues(typeof(DutyMode)))
                                            {
                                                if (mode == DutyMode.None)
                                                    continue;

                                                using (ImRaii.PushColor(ImGuiCol.Text, ImGuiHelper.StateGoodColor, entryContent.DutyModes.HasFlag(mode)))
                                                {
                                                    if (ImGui.Selectable(Loc.Get($"MainTab.DutyModes.{mode}"), entry.DutyMode == mode))
                                                        entry.DutyMode = mode;
                                                }
                                            }

                                            ImGui.EndCombo();
                                        }

                                        ImGui.PopItemWidth();
                                        ImGui.SameLine();
                                        ImGui.PushItemWidth(150f);
                                        if (ImGui.BeginCombo($"##Playlist{i}DutySelection", $"({entry.Id}) {entryContent.Name}"))
                                        {
                                            Job?    entryJob  = null;
                                            ushort? entryIlvl = null;
                                            if(entry.gearset.HasValue)
                                            {
                                                RaptureGearsetModule.GearsetEntry* gearset = gearsetModule->GetGearset((int)entry.gearset);
                                                entryJob = (Job)gearset->ClassJob;
                                                entryIlvl = (ushort) gearset->ItemLevel;
                                            }

                                            short level = PlayerHelper.GetCurrentLevelFromSheet(entryJob);
                                            entryIlvl ??= InventoryHelper.CurrentItemLevel;
                                            DrawSearchBar();

                                            foreach (uint key in ContentPathsManager.DictionaryPaths.Keys)
                                            {
                                                Content content = ContentHelper.DictionaryContent[key];

                                                if (!string.IsNullOrWhiteSpace(SearchText) && !(content.Name?.Contains(SearchText, StringComparison.InvariantCultureIgnoreCase) ?? false))
                                                    continue;

                                                if (content.DutyModes.HasFlag(entry.DutyMode) && content.CanRun(level, entry.DutyMode, ilvl: entryIlvl))
                                                    if (ImGui.Selectable($"({key}) {content.Name}", entry.Id == key))
                                                        entry.Id = key;
                                            }

                                            ImGui.EndCombo();
                                        }

                                        if(entry.Id != entryContent.TerritoryType)
                                            continue;

                                        if (entryContainer.Paths.Count > 1)
                                        {
                                            ImGui.SameLine();
                                            if (ImGui.BeginCombo($"##Playlist{i}PathSelection", entryContainer.Paths.First(dp => dp.FileName == entry.Path).Name))
                                            {
                                                foreach (ContentPathsManager.DutyPath path in entryContainer.Paths)
                                                    if(ImGui.Selectable(path.Name, path.FileName == entry.Path))
                                                        entry.Path = path.FileName;

                                                ImGui.EndCombo();
                                            }
                                        }

                                        ImGui.PopItemWidth();
                                        ImGui.SameLine();

                                        if (entry.DutyMode is DutyMode.Regular or DutyMode.Trial or DutyMode.Raid)
                                            ImGuiEx.CheckboxWrapped(Loc.Get("Runtime.UI.Unsynced", i), ref entry.unsynced);
                                        ImGui.SameLine();
                                        using (ImRaii.Disabled(i <= 0))
                                        {
                                            if (ImGuiComponents.IconButton($"Playlist{i}Up", FontAwesomeIcon.ArrowUp))
                                            {
                                                Plugin.PlaylistCurrent.Entries.Remove(entry);
                                                Plugin.PlaylistCurrent.Entries.Insert(i - 1, entry);
                                            }
                                        }

                                        if (entry is { DutyMode: DutyMode.Variant, Id: 1315 })
                                        {
                                            ImGui.PushItemWidth(80f.Scale());
                                            ImGui.SameLine();
                                            ImGui.InputByte($"###Playlist{i}PathIndex", ref entry.variantPathIndex, 1);
                                            ImGui.PopItemWidth();
                                        }

                                        ImGui.SameLine();

                                        if (ImGuiEx.IconButtonWithText(entry.terminationConfigOpen ? FontAwesomeIcon.CaretDown : FontAwesomeIcon.CaretRight, $"T##Playlist{i}Termination"))
                                            entry.terminationConfigOpen = !entry.terminationConfigOpen;

                                        ImGui.SameLine();

                                        using(ImRaii.Disabled(Plugin.PlaylistCurrent.Entries.Count <= i+1))
                                        {
                                            if (ImGuiComponents.IconButton($"Playlist{i}Down", FontAwesomeIcon.ArrowDown))
                                            {
                                                Plugin.PlaylistCurrent.Entries.Remove(entry);
                                                Plugin.PlaylistCurrent.Entries.Insert(i+1, entry);
                                            }
                                        }

                                        ImGui.SameLine();

                                        if (ImGuiComponents.IconButton($"Playlist{i}Trash", FontAwesomeIcon.TrashAlt))
                                            Plugin.PlaylistCurrent.Entries.RemoveAt(i);

                                        if (entry.terminationConfigOpen)
                                        {
                                            ImGui.PushID($"Playlist{i}TerminationEntry_");
                                            ImGui.Indent();
                                            entry.TerminationConfig.Draw();
                                            ImGui.Unindent();
                                            ImGui.PopID();
                                        }
                                    }

                                    if (ImGuiComponents.IconButton("PlaylistAdd", FontAwesomeIcon.Plus))
                                        Plugin.PlaylistCurrent.Entries.Add(new PlaylistEntry { DutyMode = Plugin.PlaylistCurrent.Entries.Count != 0 ? Plugin.PlaylistCurrent.Entries.Last().DutyMode : DutyMode.Support });
                                    break;
                                }
                        }
                    else
                        ImGuiEx.TextWrapped(new Vector4(0, 1, 0, 1), Loc.Get("MainTab.Busy"));
                }
                else
                {
                    if (!VNavmesh_IPCSubscriber.IsEnabled)
                        ImGuiEx.TextWrapped(new Vector4(255, 0, 0, 1), Loc.Get("MainTab.RequiresVNavmeshAlt"));
                    if (!BossMod_IPCSubscriber.IsEnabled)
                        ImGuiEx.TextWrapped(new Vector4(255, 0, 0, 1), Loc.Get("MainTab.RequiresBossModAlt"));
                }
                ImGui.EndListBox();
            }
        }
    }

    private static void DrawTrustMembers(Content content)
    {
        foreach (TrustMember member in content.TrustMembers)
        {
            bool       enabled        = Configuration.SelectedTrustMembers.Where(x => x != null).Any(x => x == member.MemberName);
            CombatRole playerRole     = Player.Job.GetCombatRole();
            int        numberSelected = Configuration.SelectedTrustMembers.Count(x => x != null);

            TrustMember?[] members = [..Configuration.SelectedTrustMembers.Select(tmn => tmn != null ? TrustHelper.Members[(TrustMemberName)tmn] : null)];

            bool canSelect = members.CanSelectMember(member, playerRole) && member.Level >= content.ClassJobLevelRequired;

            using (ImRaii.Disabled(!enabled && (numberSelected == 3 || !canSelect)))
            {
                if (ImGui.Checkbox($"###{member.Index}{content.Id}", ref enabled))
                {
                    if (enabled)
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            if (Configuration.SelectedTrustMembers[i] is null)
                            {
                                Configuration.SelectedTrustMembers[i] = member.MemberName;
                                break;
                            }
                        }
                    }
                    else
                    {
                        if (Configuration.SelectedTrustMembers.Where(x => x != null).Any(x => x == member.MemberName))
                        {
                            int idx = Configuration.SelectedTrustMembers.IndexOf(x => x != null && x == member.MemberName);
                            Configuration.SelectedTrustMembers[idx] = null;
                        }
                    }

                    ConfigurationProfileV2.Save();
                }
            }

            ImGui.SameLine(0, 2);
            ImGui.SetItemAllowOverlap();
            ImGui.TextColored(member.Role switch
            {
                TrustRole.DPS => ImGuiHelper.RoleDPSColor,
                TrustRole.Healer => ImGuiHelper.RoleHealerColor,
                TrustRole.Tank => ImGuiHelper.RoleTankColor,
                TrustRole.AllRounder => ImGuiHelper.RoleAllRounderColor,
                _ => Vector4.One
            }, member.Name);
            if (member.Level > 0)
            {
                ImGui.SameLine(0, 2);
                ImGuiEx.TextV(member.Level < member.LevelCap ? ImGuiHelper.White : ImGuiHelper.MaxLevelColor, $"{member.Level.ToString().ReplaceByChar(Digits.Normal, Digits.GameFont)}");
            }

            ImGui.NextColumn();
        }
    }

    private static void ItemClicked((PathAction, int) item)
    {
        if (item.Item2 == Plugin.indexer || item.Item1.Name.StartsWith("<--", StringComparison.InvariantCultureIgnoreCase))
        {
            Plugin.indexer = -1;
            Plugin.mainListClicked = false;
        }
        else
        {
            Plugin.indexer = item.Item2;
            Plugin.mainListClicked = true;
        }
    }

    internal static void PathsUpdated() =>
        DutySelected = null;
}
