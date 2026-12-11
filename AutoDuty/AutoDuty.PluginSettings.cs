using AutoDuty.Logging;
using AutoDuty.Helpers;
using AutoDuty.IPC;
using AutoDuty.Properties;
using Dalamud.Plugin.Services;
using ECommons.DalamudServices;
using ECommons.ExcelServices;

namespace AutoDuty;

using Configurations;
using Data;
using System;
using static Data.Classes;
using ClassJob = Lumina.Excel.Sheets.ClassJob;
using TaskManager = ECommons.Automation.NeoTaskManager.TaskManager;

public sealed partial class AutoDuty
{
    private void GetGeneralSettings()
    {
        /*
        if (Configuration.AutoManageVnavAlignCamera && VNavmesh_IPCSubscriber.IsEnabled && VNavmesh_IPCSubscriber.Path_GetAlignCamera())
            _settingsActive |= SettingsActive.Vnav_Align_Camera_Off;
        */
        if (YesAlready_IPCSubscriber.IsEnabled && YesAlready_IPCSubscriber.IsPluginEnabled)
            this.settingsActive |= SettingsActive.YesAlready;

        if (PandorasBox_IPCSubscriber.IsEnabled && (PandorasBox_IPCSubscriber.GetFeatureEnabled("Auto-interact with Objects in Instances") ?? false))
            this.settingsActive |= SettingsActive.Pandora_Interact_Objects;

        ADLogging.Debug($"General Settings Active: {this.settingsActive}");
    }

    internal void SetGeneralSettings(bool on)
    {
        if (on && ConfigurationMain.Instance.multibox.MultiBox)
            return;

        if (!on)
            this.GetGeneralSettings();

        if (Configuration.DutyConfig.AutoManageVnavAlignCamera && this.settingsActive.HasFlag(SettingsActive.Vnav_Align_Camera_Off))
        {
            ADLogging.Debug($"Setting VnavAlignCamera: {on}");
            VNavmesh_IPCSubscriber.Path_SetAlignCamera(on);
        }
        if (PandorasBox_IPCSubscriber.IsEnabled && this.settingsActive.HasFlag(SettingsActive.Pandora_Interact_Objects))
        {
            ADLogging.Debug($"Setting PandorasBos Auto-interact with Objects in Instances: {on}");
            PandorasBox_IPCSubscriber.SetFeatureEnabled("Auto-interact with Objects in Instances", on);
        }
        if (YesAlready_IPCSubscriber.IsEnabled && this.settingsActive.HasFlag(SettingsActive.YesAlready))
        {
            ADLogging.Debug($"Setting YesAlready Enabled: {on}");
            YesAlready_IPCSubscriber.SetState(on);
        }

        BossMod_IPCSubscriber.SetBasicSettings(on);
    }

    internal void SetRotationPluginSettings(bool on, bool ignoreConfig = false, bool ignoreTimer = false)
    {
        // Only try to set the rotation state every few seconds
        if (on && (DateTime.Now - this.lastRotationSetTime).TotalSeconds < 5 && !ignoreTimer)
            return;

        if(on)
            this.lastRotationSetTime = DateTime.Now;

        if (!ignoreConfig && !Configuration.DutyConfig.AutoManageRotationPluginState)
            return;

        bool? EnableWrath(bool active)
        {
            if (Wrath_IPCSubscriber.IsEnabled)
            {
                bool wrathRotationReady = true;
                if (active)
                    wrathRotationReady = Wrath_IPCSubscriber.IsCurrentJobAutoRotationReady ||
                                         Configuration.DutyConfig.Wrath.AutoSetupJobs && Wrath_IPCSubscriber.SetJobAutoReady();

                if (!active || wrathRotationReady)
                {
                    ADLogging.Debug("Wrath rotation:" + active);
                    Wrath_IPCSubscriber.SetAutoMode(active);

                    return true;
                }
                return false;
            }
            return null;
        }

        bool? EnableRSR(bool active)
        {
            if (RSR_IPCSubscriber.IsEnabled)
            {
                ADLogging.Debug("RSR: " + active);
                if (active)
                    RSR_IPCSubscriber.RotationAuto();
                else
                    RSR_IPCSubscriber.RotationStop();
                return true;
            }
            return null;
        }

        bool? EnableBM(bool active, bool rotation)
        {
            if (BossMod_IPCSubscriber.IsEnabled)
            {
                if (active)
                {
                    BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat);
                    if (rotation)
                        BossMod_IPCSubscriber.SetPreset("AutoDuty", Resources.AutoDutyPreset);
                    else if (Configuration.DutyConfig.AutoManageBossModAISettings)
                        BossMod_IPCSubscriber.SetPreset("AutoDuty Passive", Resources.AutoDutyPassivePreset);
                    return true;
                }
                else if (!rotation || Configuration.DutyConfig.AutoManageBossModAISettings)
                {
                    BossMod_IPCSubscriber.DisablePresets();
                    return true;
                }
                return false;
            }
            return null;
        }

        bool act = on;

        bool  wrathEnabled = Configuration is { DutyConfig.RotationPlugin: RotationPlugin.WrathCombo or RotationPlugin.All, Meta.DutyModeEnum: not DutyMode.NoviceHall };
        bool? wrath        = EnableWrath(on && wrathEnabled);
        if (on && wrathEnabled && wrath.HasValue)
            act = !wrath.Value;

        bool  rsrEnabled = Configuration is { DutyConfig.RotationPlugin: RotationPlugin.RotationSolverReborn or RotationPlugin.All, Meta.DutyModeEnum: not DutyMode.NoviceHall };
        bool? rsr        = EnableRSR(act && on && rsrEnabled);
        if (on && rsrEnabled && rsr.HasValue)
            act = !rsr.Value;

        EnableBM(on, act && (Configuration.DutyConfig.RotationPlugin is RotationPlugin.BossMod or RotationPlugin.All || Configuration.Meta.DutyModeEnum is DutyMode.NoviceHall));
    }

    internal static void SetBMSettings(bool defaults = false)
    {
        ADLogging.Debug("Setting BossMod settings");

        BMRoleChecks();

        if (defaults)
        {
            Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleBased = true;
            Configuration.DutyConfig.BossMod.PositionalRoleBased          = true;
            Configuration.DutyConfig.BossMod.PositionalAvarice            = true;
        }

        BossMod_IPCSubscriber.SetMovement(true);
        BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat);
    }

    internal static void BMRoleChecks()
    {
        //RoleBased Positional
        if (PlayerHelper.IsValid && Configuration.DutyConfig.BossMod.PositionalRoleBased && Configuration.DutyConfig.BossMod.PositionalEnum != (Player.ClassJob.Value.GetJobRole() == JobRole.Melee ? Positional.Rear : Positional.Any))
        {
            Configuration.DutyConfig.BossMod.PositionalEnum = (Player.ClassJob.Value.GetJobRole() == JobRole.Melee ? Positional.Rear : Positional.Any);
            ConfigurationProfileV2.Save();
        }

        ClassJob classJob = Player.ClassJob.Value;

        //RoleBased MaxDistanceToTarget
        float maxDistanceToTarget = (classJob.GetJobRole() is JobRole.Melee or JobRole.Tank ?
                                         Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleMelee : Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleRanged);
        if (PlayerHelper.IsValid && Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleBased && Math.Abs(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat - maxDistanceToTarget) > 0.01f)
        {
            Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat = maxDistanceToTarget;
            ConfigurationProfileV2.Save();
        }

        //RoleBased MaxDistanceToTargetAoE

        float maxDistanceToTargetAoE = (classJob.GetJobRole() is JobRole.Melee or JobRole.Tank or JobRole.Ranged_Physical || (classJob.GetJobRole() == JobRole.Healer && classJob.RowId != (uint) Job.AST) ?
                                            Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleMelee : Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleRanged);
        if (PlayerHelper.IsValid && Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleBased && Math.Abs(Configuration.DutyConfig.BossMod.MaxDistanceToTargetAoEFloat - maxDistanceToTargetAoE) > 0.01f)
        {
            Configuration.DutyConfig.BossMod.MaxDistanceToTargetAoEFloat = maxDistanceToTargetAoE;
            ConfigurationProfileV2.Save();
        }
    }

}
