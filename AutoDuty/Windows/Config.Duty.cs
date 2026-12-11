using AutoDuty.Helpers;
using AutoDuty.IPC;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AutoDuty.Windows;

using Configurations;
using Data;
using ECommons.IPC.Subscribers.RotationSolverReborn;
using Properties;
using System;
using System.Linq;
using Achievement = Lumina.Excel.Sheets.Achievement;
using Vector2 = FFXIVClientStructs.FFXIV.Common.Math.Vector2;

public static partial class ConfigTab
{
    private static void DrawDutySettings()
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
        bool dutyConfigHeader = ImGui.Selectable(Loc.Get("ConfigTab.Duty.Header"), DutyConfigHeaderSelected, ImGuiSelectableFlags.DontClosePopups);
        ImGui.PopStyleVar();
        if (ImGui.IsItemHovered())
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (dutyConfigHeader)
            DutyConfigHeaderSelected = !DutyConfigHeaderSelected;

        if (DutyConfigHeaderSelected == true)
        {
            bool exitDuty = Configuration.DutyConfig.AutoExitDuty;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.AutoLeaveDuty"), ref exitDuty))
            {
                Configuration.DutyConfig.AutoExitDuty = exitDuty;
                ConfigurationProfileV2.Save();
            }
            ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.AutoLeaveDutyHelp"));

            bool onlyExitWhenDutyDone = Configuration.DutyConfig.OnlyExitWhenDutyDone;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.BlockLeavingDuty"), ref onlyExitWhenDutyDone))
            {
                Configuration.DutyConfig.OnlyExitWhenDutyDone = onlyExitWhenDutyDone;
                ConfigurationProfileV2.Save();
            }

            bool manageRotations = Configuration.DutyConfig.AutoManageRotationPluginState;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.AutoManageRotation"), ref manageRotations))
            {
                Configuration.DutyConfig.AutoManageRotationPluginState = manageRotations;
                ConfigurationProfileV2.Save();
            }

            ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.AutoManageRotationHelp"));

            using (ImRaii.Disabled(!Configuration.DutyConfig.AutoManageRotationPluginState))
            {
                ImGui.SameLine(0, 5);
                ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X / 3 * 2);
                if (ImGui.BeginCombo("##RotationPluginSelection", Loc.DisplayText(Configuration.DutyConfig.RotationPlugin.ToCustomString())))
                {
                    foreach (RotationPlugin rotationPlugin in Enum.GetValues(typeof(RotationPlugin)).Cast<RotationPlugin>().Reverse())
                        using (rotationPlugin.HasFlag(RotationPlugin.All) ? (IDisposable?) null : ImGuiHelper.RequiresPlugin(rotationPlugin switch
                               {
                                   RotationPlugin.BossMod => ExternalPlugin.BossMod,
                                   RotationPlugin.RotationSolverReborn => ExternalPlugin.RotationSolverReborn,
                                   RotationPlugin.WrathCombo => ExternalPlugin.WrathCombo,
                                   _ => throw new ArgumentOutOfRangeException()
                               }, "RotationPluginSelection", inline: true))
                        {
                            if (ImGui.Selectable($"{Loc.DisplayText(rotationPlugin.ToCustomString())}###{rotationPlugin}", Configuration.DutyConfig.RotationPlugin == rotationPlugin, ImGuiSelectableFlags.AllowItemOverlap))
                            {
                                Configuration.DutyConfig.RotationPlugin = rotationPlugin;
                                ConfigurationProfileV2.Save();
                            }
                        }

                    ImGui.EndCombo();
                }
            }

            if (Configuration.DutyConfig.AutoManageRotationPluginState)
            {
                if (Configuration.DutyConfig.RotationPlugin is RotationPlugin.WrathCombo or RotationPlugin.All && Wrath_IPCSubscriber.IsEnabled)
                    using (ImGuiHelper.RequiresPlugin(ExternalPlugin.WrathCombo, "WrathConfig", write: false))
                    {
                        ImGui.Indent();
                        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
                        bool wrathSettingHeader = ImGui.Selectable(Loc.Get("ConfigTab.Duty.Wrath.Header"), WrathSettingHeaderSelected, ImGuiSelectableFlags.DontClosePopups);
                        ImGui.PopStyleVar();
                        if (ImGui.IsItemHovered())
                            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                        if (wrathSettingHeader)
                            WrathSettingHeaderSelected = !WrathSettingHeaderSelected;

                        if (WrathSettingHeaderSelected)
                        {
                            bool wrath_AutoSetupJobs = Configuration.DutyConfig.Wrath.AutoSetupJobs;
                            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.Wrath.AutoSetupJobs"), ref wrath_AutoSetupJobs))
                            {
                                Configuration.DutyConfig.Wrath.AutoSetupJobs = wrath_AutoSetupJobs;
                                ConfigurationProfileV2.Save();
                            }

                            ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.Wrath.AutoSetupJobsHelp"));

                            ImGui.AlignTextToFramePadding();
                            ImGui.Text(Loc.Get("ConfigTab.Duty.Wrath.TargetingTank"));
                            ImGui.SameLine(0, 5);
                            ImGui.PushItemWidth(150 * ImGuiHelpers.GlobalScale);
                            if (ImGui.BeginCombo("##ConfigWrathTargetingTank", Loc.DisplayText(Configuration.DutyConfig.Wrath.TargetingTank.ToCustomString())))
                            {
                                foreach (WrathCombo.API.Enum.DPSRotationMode targeting in Enum.GetValues<WrathCombo.API.Enum.DPSRotationMode>())
                                {
                                    if (targeting == WrathCombo.API.Enum.DPSRotationMode.Tank_Target)
                                        continue;

                                    if (ImGui.Selectable($"{Loc.DisplayText(targeting.ToCustomString())}###{targeting}", Configuration.DutyConfig.Wrath.TargetingTank == targeting))
                                    {
                                        Configuration.DutyConfig.Wrath.TargetingTank = targeting;
                                        ConfigurationProfileV2.Save();
                                    }
                                }

                                ImGui.EndCombo();
                            }

                            ImGui.AlignTextToFramePadding();
                            ImGui.Text(Loc.Get("ConfigTab.Duty.Wrath.TargetingNonTank"));
                            ImGui.SameLine(0, 5);
                            ImGui.PushItemWidth(150 * ImGuiHelpers.GlobalScale);
                            if (ImGui.BeginCombo("##ConfigWrathTargetingNonTank", Loc.DisplayText(Configuration.DutyConfig.Wrath.TargetingNonTank.ToCustomString())))
                            {
                                foreach (WrathCombo.API.Enum.DPSRotationMode targeting in Enum.GetValues<WrathCombo.API.Enum.DPSRotationMode>())
                                    if (ImGui.Selectable($"{Loc.DisplayText(targeting.ToCustomString())}###{targeting}", Configuration.DutyConfig.Wrath.TargetingNonTank == targeting))
                                    {
                                        Configuration.DutyConfig.Wrath.TargetingNonTank = targeting;
                                        ConfigurationProfileV2.Save();
                                    }

                                ImGui.EndCombo();
                            }

                            ImGui.Separator();
                        }

                        ImGui.Unindent();
                    }

                if (Configuration.DutyConfig.RotationPlugin is RotationPlugin.RotationSolverReborn or RotationPlugin.All && RSR_IPCSubscriber.IsEnabled)
                    using (ImGuiHelper.RequiresPlugin(ExternalPlugin.RotationSolverReborn, "RSRConfig", write: false))
                    {
                        ImGui.Indent();
                        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
                        bool rsrSettingHeader = ImGui.Selectable(Loc.Get("ConfigTab.Duty.RSR.Header"), RSRSettingHeaderSelected, ImGuiSelectableFlags.DontClosePopups);
                        ImGui.PopStyleVar();
                        if (ImGui.IsItemHovered())
                            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                        if (rsrSettingHeader)
                            RSRSettingHeaderSelected = !RSRSettingHeaderSelected;

                        if (RSRSettingHeaderSelected)
                        {
                            ImGui.AlignTextToFramePadding();
                            ImGui.Text(Loc.Get("ConfigTab.Duty.RSR.EngageSettings"));
                            ImGui.SameLine(0, 5);
                            ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X * ImGuiHelpers.GlobalScale);
                            if (ImGui.BeginCombo("##ConfigRSREngage", RSR_IPCSubscriber.GetHostileTypeDescription(Configuration.DutyConfig.RSR.TargetHostileType)))
                            {
                                foreach (RotationSolverRebornIPC.TargetHostileType hostileType in Enum.GetValues<RotationSolverRebornIPC.TargetHostileType>())
                                    if (ImGui.Selectable(RSR_IPCSubscriber.GetHostileTypeDescription(hostileType), hostileType == Configuration.DutyConfig.RSR.TargetHostileType))
                                    {
                                        Configuration.DutyConfig.RSR.TargetHostileType = hostileType;
                                        ConfigurationProfileV2.Save();
                                    }

                                ImGui.EndCombo();
                            }

                            ImGui.AlignTextToFramePadding();
                            ImGui.Text(Loc.Get("ConfigTab.Duty.RSR.TargetingTank"));
                            ImGui.SameLine(0, 5);
                            ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X * ImGuiHelpers.GlobalScale);
                            if (ImGui.BeginCombo("##ConfigRSRTargetTank", Loc.DisplayText(Configuration.DutyConfig.RSR.TargetingTypeTank.ToCustomString())))
                            {
                                foreach (RotationSolverRebornIPC.TargetingType targetingType in Enum.GetValues<RotationSolverRebornIPC.TargetingType>())
                                    if (ImGui.Selectable($"{Loc.DisplayText(targetingType.ToCustomString())}###{targetingType}", targetingType == Configuration.DutyConfig.RSR.TargetingTypeTank))
                                    {
                                        Configuration.DutyConfig.RSR.TargetingTypeTank = targetingType;
                                        ConfigurationProfileV2.Save();
                                    }

                                ImGui.EndCombo();
                            }

                            ImGui.AlignTextToFramePadding();
                            ImGui.Text(Loc.Get("ConfigTab.Duty.RSR.TargetingNonTank"));
                            ImGui.SameLine(0, 5);
                            ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X * ImGuiHelpers.GlobalScale);
                            if (ImGui.BeginCombo("##ConfigRSRTargetNonTank", Loc.DisplayText(Configuration.DutyConfig.RSR.TargetingTypeNonTank.ToCustomString())))
                            {
                                foreach (RotationSolverRebornIPC.TargetingType targetingType in Enum.GetValues<RotationSolverRebornIPC.TargetingType>())
                                    if (ImGui.Selectable($"{Loc.DisplayText(targetingType.ToCustomString())}###{targetingType}", targetingType == Configuration.DutyConfig.RSR.TargetingTypeNonTank))
                                    {
                                        Configuration.DutyConfig.RSR.TargetingTypeNonTank = targetingType;
                                        ConfigurationProfileV2.Save();
                                    }

                                ImGui.EndCombo();
                            }

                            ImGui.Separator();
                        }

                        ImGui.Unindent();
                    }
            }

            bool manageBossModAISettings = Configuration.DutyConfig.AutoManageBossModAISettings;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.AutoManageBMAI"), ref manageBossModAISettings))
            {
                Configuration.DutyConfig.AutoManageBossModAISettings = manageBossModAISettings;
                ConfigurationProfileV2.Save();
            }

            ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.AutoManageBMAIHelp"));

            if (Configuration.DutyConfig.AutoManageBossModAISettings)
            {
                ImGui.Indent();
                ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
                bool bmaiSettingHeader = ImGui.Selectable(Loc.Get("ConfigTab.Duty.BMAI.Header"), BMAISettingHeaderSelected, ImGuiSelectableFlags.DontClosePopups);
                ImGui.PopStyleVar();
                if (ImGui.IsItemHovered())
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                if (bmaiSettingHeader)
                    BMAISettingHeaderSelected = !BMAISettingHeaderSelected;

                if (BMAISettingHeaderSelected == true)
                {
                    if (ImGui.Button(Loc.Get("ConfigTab.Duty.BMAI.UpdatePresets")))
                    {
                        BossMod_IPCSubscriber.RefreshPreset("AutoDuty", Resources.AutoDutyPreset);
                        BossMod_IPCSubscriber.RefreshPreset("AutoDuty Passive", Resources.AutoDutyPassivePreset);
                    }

                    bool updatePresetsAutomatically = Configuration.DutyConfig.BossMod.UpdatePresetsAutomatically;
                    if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.BMAI.UpdatePresetsAuto"), ref updatePresetsAutomatically))
                    {
                        Configuration.DutyConfig.BossMod.UpdatePresetsAutomatically = updatePresetsAutomatically;
                        ConfigurationProfileV2.Save();
                    }

                    bool distanceToTargetRoleBased = Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleBased;
                    if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.BMAI.MaxDistanceRoleBased"), ref distanceToTargetRoleBased))
                    {
                        Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleBased = distanceToTargetRoleBased;
                        ConfigurationProfileV2.Save();
                    }
                    using (ImRaii.Disabled(Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleBased))
                    {
                        ImGui.PushItemWidth(195 * ImGuiHelpers.GlobalScale);
                        float distanceToTargetFloat = Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat;
                        if (ImGui.SliderFloat(Loc.Get("ConfigTab.Duty.BMAI.MaxDistance"), ref distanceToTargetFloat, 1, 30))
                        {
                            Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat = Math.Clamp(distanceToTargetFloat, 1, 30);
                            ConfigurationProfileV2.Save();
                        }

                        float distanceToTargetAoEFloat = Configuration.DutyConfig.BossMod.MaxDistanceToTargetAoEFloat;
                        if (ImGui.SliderFloat(Loc.Get("ConfigTab.Duty.BMAI.MaxDistanceAoE"), ref distanceToTargetAoEFloat, 1, 10))
                        {
                            Configuration.DutyConfig.BossMod.MaxDistanceToTargetAoEFloat = Math.Clamp(distanceToTargetAoEFloat, 1, 10);
                            ConfigurationProfileV2.Save();
                        }
                        ImGui.PopItemWidth();
                    }
                    using (ImRaii.Disabled(!Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleBased))
                    {
                        ImGui.PushItemWidth(195 * ImGuiHelpers.GlobalScale);

                        float distanceToTargetRoleMelee = Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleMelee;
                        if (ImGui.SliderFloat(Loc.Get("ConfigTab.Duty.BMAI.MaxDistanceMelee"), ref distanceToTargetRoleMelee, 1, 30))
                        {
                            Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleMelee = Math.Clamp(distanceToTargetRoleMelee, 1, 30);
                            ConfigurationProfileV2.Save();
                        }

                        float distanceToTargetRoleRanged = Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleRanged;
                        if (ImGui.SliderFloat(Loc.Get("ConfigTab.Duty.BMAI.MaxDistanceRanged"), ref distanceToTargetRoleRanged, 1, 30))
                        {
                            Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleRanged = Math.Clamp(distanceToTargetRoleRanged, 1, 30);
                            ConfigurationProfileV2.Save();
                        }
                        ImGui.PopItemWidth();
                    }

                    bool positionalRoleBased = Configuration.DutyConfig.BossMod.PositionalRoleBased;
                    if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.BMAI.PositionalRoleBased"), ref positionalRoleBased))
                    {
                        Configuration.DutyConfig.BossMod.PositionalRoleBased = positionalRoleBased;
                        BMRoleChecks();
                        ConfigurationProfileV2.Save();
                    }
                    using (ImRaii.Disabled(Configuration.DutyConfig.BossMod.PositionalRoleBased))
                    {
                        ImGui.SameLine(0, 10);
                        if (ImGui.Button(Configuration.DutyConfig.BossMod.PositionalEnum.ToLocalizedString()))
                            ImGui.OpenPopup("PositionalPopup");

                        if (ImGui.BeginPopup("PositionalPopup"))
                        {
                            foreach (Positional positional in Enum.GetValues(typeof(Positional)))
                                if (ImGui.Selectable(positional.ToLocalizedString(), Configuration.DutyConfig.BossMod.PositionalEnum == positional))
                                {
                                    Configuration.DutyConfig.BossMod.PositionalEnum = positional;
                                    ConfigurationProfileV2.Save();
                                }

                            ImGui.EndPopup();
                        }
                    }

                    if (Configuration.DutyConfig.BossMod.PositionalRoleBased)
                    {
                        using ImGuiHelper.EndUnconditionally __ = ImGuiHelper.RequiresPlugin(ExternalPlugin.Avarice, "ConfigAvarice");

                        ImGui.Indent();
                        bool avaricePositional = Configuration.DutyConfig.BossMod.PositionalAvarice;
                        if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.BMAI.PositionalAvarice"), ref avaricePositional))
                        {
                            Configuration.DutyConfig.BossMod.PositionalAvarice = avaricePositional;
                            BMRoleChecks();
                            ConfigurationProfileV2.Save();
                        }

                        ImGui.Unindent();
                    }

                    if (ImGui.Button(Loc.Get("ConfigTab.Duty.BMAI.UseDefaultSettings")))
                    {
                        Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleBased = true;
                        Configuration.DutyConfig.BossMod.PositionalRoleBased = true;
                        ConfigurationProfileV2.Save();
                    }
                    ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.BMAI.UseDefaultSettingsHelp"));

                    ImGui.Separator();
                }
                ImGui.Unindent();
            }

            bool vnavAlignCamera = Configuration.DutyConfig.AutoManageVnavAlignCamera;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.AutoManageVnavCamera"), ref vnavAlignCamera))
            {
                Configuration.DutyConfig.AutoManageVnavAlignCamera = vnavAlignCamera;
                ConfigurationProfileV2.Save();
            }

            ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.AutoManageVnavCameraHelp"));

            bool lootTreasure = Configuration.DutyConfig.LootTreasure;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.LootTreasure"), ref lootTreasure))
            {
                Configuration.DutyConfig.LootTreasure = lootTreasure;
                ConfigurationProfileV2.Save();
            }

            if (Configuration.DutyConfig.LootTreasure)
            {
                ImGui.Indent();
                ImGui.Text(Loc.Get("ConfigTab.Duty.SelectMethod"));
                ImGui.SameLine(0, 5);
                ImGui.PushItemWidth(200 * ImGuiHelpers.GlobalScale);
                if (ImGui.BeginCombo("##ConfigLootMethod", Loc.DisplayText(Configuration.DutyConfig.LootMethodEnum.ToCustomString())))
                {
                    foreach (LootMethod lootMethod in Enum.GetValues(typeof(LootMethod)))
                        using (lootMethod == LootMethod.Pandora ? ImGuiHelper.RequiresPlugin(ExternalPlugin.Pandora, $"{lootMethod}_Looting", inline: true) : (IDisposable?)null)
                        {
                            if (ImGui.Selectable($"{Loc.DisplayText(lootMethod.ToCustomString())}###{lootMethod}", Configuration.DutyConfig.LootMethodEnum == lootMethod))
                            {
                                Configuration.DutyConfig.LootMethodEnum = lootMethod;
                                ConfigurationProfileV2.Save();
                            }
                        }

                    ImGui.EndCombo();
                }

                bool lootBossTreasureOnly = Configuration.DutyConfig.LootBossTreasureOnly;
                if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.LootBossTreasureOnly"), ref lootBossTreasureOnly))
                {
                    Configuration.DutyConfig.LootBossTreasureOnly = lootBossTreasureOnly;
                    ConfigurationProfileV2.Save();
                }

                ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.LootBossTreasureOnlyHelp"));
                ImGui.PopItemWidth();
                ImGui.Unindent();
            }
            ImGui.PushItemWidth(150 * ImGuiHelpers.GlobalScale);
            int stuckMinStuckTime = Configuration.DutyConfig.Stuck.MinStuckTime;
            if (ImGui.InputInt(Loc.Get("ConfigTab.Duty.MinStuckTime"), ref stuckMinStuckTime, 10, 100))
            {
                Configuration.DutyConfig.Stuck.MinStuckTime = Math.Max(250, stuckMinStuckTime);
                ConfigurationProfileV2.Save();
            }
            ImGui.Indent();

            bool stuckOnStep = Configuration.DutyConfig.Stuck.StuckOnStep;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.ResetStuckOnStep"), ref stuckOnStep))
            {
                Configuration.DutyConfig.Stuck.StuckOnStep = stuckOnStep;
                ConfigurationProfileV2.Save();
            }

            bool rebuildNavmeshOnStuck = Configuration.DutyConfig.Stuck.RebuildNavmeshOnStuck;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.RebuildNavmeshOnStuck"), ref rebuildNavmeshOnStuck))
            {
                Configuration.DutyConfig.Stuck.RebuildNavmeshOnStuck = rebuildNavmeshOnStuck;
                ConfigurationProfileV2.Save();
            }

            if (Configuration.DutyConfig.Stuck.RebuildNavmeshOnStuck)
            {
                ImGui.SameLine();
                int rebuildX = Configuration.DutyConfig.Stuck.RebuildNavmeshAfterStuckXTimes;
                if(ImGui.InputInt(Loc.Get("ConfigTab.Duty.RebuildNavmeshTimes") + "###RebuildTimesConfig", ref rebuildX, 1))
                {
                    Configuration.DutyConfig.Stuck.RebuildNavmeshAfterStuckXTimes = (byte) Math.Clamp(rebuildX, byte.MinValue + 2, byte.MaxValue);
                    ConfigurationProfileV2.Save();
                }
            }

            bool stuckReturn = Configuration.DutyConfig.Stuck.StuckReturn;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.UseReturnWhenStuck") + "###UseReturnConfig", ref stuckReturn))
            {
                Configuration.DutyConfig.Stuck.StuckReturn = stuckReturn;
                ConfigurationProfileV2.Save();
            }

            if (Configuration.DutyConfig.Stuck.StuckReturn)
            {
                ImGui.SameLine();
                int returnX = Configuration.DutyConfig.Stuck.StuckReturnX;
                if (ImGui.InputInt(Loc.Get("ConfigTab.Duty.ReturnTimes") + "###ReturnTimesConfig", ref returnX, 1))
                {
                    Configuration.DutyConfig.Stuck.StuckReturnX = (byte)Math.Clamp(returnX, byte.MinValue + 2, byte.MaxValue);
                    ConfigurationProfileV2.Save();
                }
            }

            if (Configuration is { DutyConfig.Stuck: { RebuildNavmeshOnStuck: true, StuckReturn: true } } &&
                Configuration.DutyConfig.Stuck.RebuildNavmeshAfterStuckXTimes >= Configuration.DutyConfig.Stuck.StuckReturnX)
            {
                Configuration.DutyConfig.Stuck.StuckReturnX = Configuration.DutyConfig.Stuck.RebuildNavmeshAfterStuckXTimes + 1;
                ConfigurationProfileV2.Save();
            }

            ImGui.Unindent();

            uint waitBeforeLeaving = Configuration.DutyConfig.WaitBeforeLeaving;
            if (ImGui.InputUInt(Loc.Get("ConfigTab.Duty.WaitBeforeLeaving"), ref waitBeforeLeaving, 1, 100))
            {
                Configuration.DutyConfig.WaitBeforeLeaving = waitBeforeLeaving;
                ConfigurationProfileV2.Save();
            }

            bool pathDrawEnabled = Configuration.DutyConfig.PathDrawEnabled;
            if(ImGui.Checkbox(Loc.Get("ConfigTab.Duty.DrawPath"), ref pathDrawEnabled))
            {
                Configuration.DutyConfig.PathDrawEnabled = pathDrawEnabled;
                ConfigurationProfileV2.Save();
            }
            ImGui.PopItemWidth();
            if (Configuration.DutyConfig.PathDrawEnabled)
            {
                ImGui.Indent();
                ImGui.PushItemWidth(150 * ImGuiHelpers.GlobalScale);
                int pathDrawStepCount = Configuration.DutyConfig.PathDrawStepCount;
                if (ImGui.InputInt(Loc.Get("ConfigTab.Duty.DrawPathSteps"), ref pathDrawStepCount, 1))
                {
                    Configuration.DutyConfig.PathDrawStepCount = Math.Max(1, pathDrawStepCount);
                    ConfigurationProfileV2.Save();
                }
                ImGui.PopItemWidth();
                ImGui.Unindent();
            }

            bool disableRenderWhileActive = Configuration.DutyConfig.DisableRenderWhileActive;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.DisableRenderWhileActive"), ref disableRenderWhileActive))
            {
                Configuration.DutyConfig.DisableRenderWhileActive = disableRenderWhileActive;
                ConfigurationProfileV2.Save();
            }

            ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.DisableRenderWhileActiveHelp"));

            ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
            bool w2wSettingHeader = ImGui.Selectable(Loc.Get("ConfigTab.Duty.W2W.Header"), W2WSettingHeaderSelected, ImGuiSelectableFlags.DontClosePopups);
            ImGui.PopStyleVar();
            if (ImGui.IsItemHovered())
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (w2wSettingHeader)
                W2WSettingHeaderSelected = !W2WSettingHeaderSelected;

            if (W2WSettingHeaderSelected)
            {
                bool treatUnsyncAsW2W = Configuration.DutyConfig.TreatUnsyncAsW2W;
                if(ImGui.Checkbox(Loc.Get("ConfigTab.Duty.W2W.TreatUnsyncAsW2W"), ref treatUnsyncAsW2W))
                {
                    Configuration.DutyConfig.TreatUnsyncAsW2W = treatUnsyncAsW2W;
                    ConfigurationProfileV2.Save();
                }

                ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.W2W.TreatUnsyncAsW2WHelp"));

                ImGui.BeginListBox("##W2WConfig", new System.Numerics.Vector2(ImGui.GetContentRegionAvail().X, 300));
                JobWithRole w2WJobs = Configuration.DutyConfig.W2WJobs;
                if(JobWithRoleHelper.DrawCategory(JobWithRole.All, ref w2WJobs))
                {
                    Configuration.DutyConfig.W2WJobs = w2WJobs;
                    ConfigurationProfileV2.Save();
                }

                ImGui.EndListBox();
            }

            bool overridePartyValidation = Configuration.DutyConfig.OverridePartyValidation;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.OverridePartyValidation"), ref overridePartyValidation))
            {
                Configuration.DutyConfig.OverridePartyValidation = overridePartyValidation;
                ConfigurationProfileV2.Save();
            }
            ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.OverridePartyValidationHelp"));

            ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
            bool advModeHeader = ImGui.Selectable(Loc.Get("ConfigTab.Duty.Advanced.Header"), AdvancedModeHeaderSelected, ImGuiSelectableFlags.DontClosePopups);
            ImGui.PopStyleVar();
            if (ImGui.IsItemHovered())
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (advModeHeader)
                AdvancedModeHeaderSelected = !AdvancedModeHeaderSelected;

            if (AdvancedModeHeaderSelected == true)
            {
                bool usingAlternativeRotationPlugin = Configuration.DutyConfig.UsingAlternativeRotationPlugin;
                if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.Advanced.UsingAltRotation"), ref usingAlternativeRotationPlugin))
                {
                    Configuration.DutyConfig.UsingAlternativeRotationPlugin = usingAlternativeRotationPlugin;
                    ConfigurationProfileV2.Save();
                }
                ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.Advanced.UsingAltRotationHelp"));

                bool usingAlternativeMovementPlugin = Configuration.DutyConfig.UsingAlternativeMovementPlugin;
                if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.Advanced.UsingAltMovement"), ref usingAlternativeMovementPlugin))
                {
                    Configuration.DutyConfig.UsingAlternativeMovementPlugin = usingAlternativeMovementPlugin;
                    ConfigurationProfileV2.Save();
                }
                ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.Advanced.UsingAltMovementHelp"));

                bool usingAlternativeBossPlugin = Configuration.DutyConfig.UsingAlternativeBossPlugin;
                if (ImGui.Checkbox(Loc.Get("ConfigTab.Duty.Advanced.UsingAltBoss"), ref usingAlternativeBossPlugin))
                {
                    Configuration.DutyConfig.UsingAlternativeBossPlugin = usingAlternativeBossPlugin;
                    ConfigurationProfileV2.Save();
                }
                ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Duty.Advanced.UsingAltBossHelp"));
            }
        }

    }
}
