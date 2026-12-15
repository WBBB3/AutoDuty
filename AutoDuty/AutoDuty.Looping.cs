using AutoDuty.Logging;
using AutoDuty.Helpers;
using AutoDuty.IPC;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.Automation;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using System.Diagnostics;

namespace AutoDuty;

using Configurations;
using Data;
using ECommons.Automation.NeoTaskManager;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Multibox;
using System;
using System.Collections.Generic;
using static Data.Classes;
using ClassJob = Lumina.Excel.Sheets.ClassJob;
using TaskManager = ECommons.Automation.NeoTaskManager.TaskManager;

public sealed partial class AutoDuty
{
    public void Run(uint territoryType = 0, int loops = 0, bool startFromZero = true, bool bareMode = false)
    {
        if(InDungeon)
            Configuration.Meta.AutoDutyModeEnum = AutoDutyMode.Looping;

        ADLogging.Debug($"Run: territoryType={territoryType} loops={loops} bareMode={bareMode}");

        if (territoryType > 0 && !this.LevelingEnabled)
        {
            if (ContentHelper.DictionaryContent.TryGetValue(territoryType, out Content? content))
            {
                this.CurrentTerritoryContent = content;
            }
            else
            {
                ADLogging.Error($"({territoryType}) is not in our Dictionary as a compatible Duty");
                return;
            }
        }

        if (this.CurrentTerritoryContent == null)
            return;

        if (loops > 0)
            Configuration.Meta.LoopTimes = loops;

        if (bareMode)
        {
            this.bareModeSettingsActive |= SettingsActive.BareMode_Active;
            if (Configuration.Loop.Pre.Enabled)
                this.bareModeSettingsActive |= SettingsActive.PreLoop_Enabled;
            if (Configuration.Loop.Between.Enabled)
                this.bareModeSettingsActive |= SettingsActive.BetweenLoop_Enabled;
            if (Configuration.Loop.Termination.Enabled)
                this.bareModeSettingsActive |= SettingsActive.TerminationActions_Enabled;
            Configuration.Loop.Pre.Enabled     = false;
            Configuration.Loop.Between.Enabled = false;
            Configuration.Loop.Termination.Enabled = false;
        }

        ADLogging.Info($"Running AutoDuty in {this.CurrentTerritoryContent.EnglishName}, Looping {Configuration.Meta.LoopTimes} times{(bareMode ? " in BareMode (No Pre, Between or Termination Loop Actions)" : "")}");

        //MainWindow.OpenTab("Mini");
        if (Configuration.Overlay.Show)
            //MainWindow.IsOpen = false;
            this.Overlay.IsOpen = true;

        this.Stage =  Stage.Looping;
        this.States   |= PluginState.Looping;
        this.SetGeneralSettings(false);
        VNavmesh_IPCSubscriber.SetMovementAllowed(true);
        this.taskManager.Abort();
        ADLogging.Info($"Running {this.CurrentTerritoryContent.Name} {Configuration.Meta.LoopTimes} Times");
        if (!InDungeon)
        {
            this.currentLoop = 0;
            bool preEnabled = Configuration.Loop.Pre.Enabled;
            if (preEnabled)
                if (Configuration.Meta.AutoDutyModeEnum == AutoDutyMode.Playlist && Plugin.PlaylistCurrentEntry != null)
                    unsafe
                    {
                        if (Plugin.PlaylistCurrentEntry.gearset.HasValue && RaptureGearsetModule.Instance()->IsValidGearset(Plugin.PlaylistCurrentEntry.gearset.Value))
                        {
                            this.taskManager.Enqueue(() => RaptureGearsetModule.Instance()->EquipGearset(Plugin.PlaylistCurrentEntry.gearset.Value));
                            this.taskManager.Enqueue(() => PlayerHelper.IsReadyFull);
                        }
                    }

            foreach (LoopActionConfig loopAction in Configuration.Loop.Pre.Actions)
                if (preEnabled || loopAction.Locked)
                {
                    bool queue = false;
                    loopAction.Run(ref queue);
                }

            this.taskManager.Enqueue(() => ADLogging.Debug($"Queueing First Run"));
            this.Queue(this.CurrentTerritoryContent!);
        }

        this.taskManager.Enqueue(() => ADLogging.Debug($"Done Queueing-WaitDutyStarted, NavIsReady"));
        this.taskManager.Enqueue(() => Svc.DutyState.IsDutyStarted,          "Run-WaitDutyStarted", new TaskManagerConfiguration(int.MaxValue));
        this.taskManager.Enqueue(() => VNavmesh_IPCSubscriber.Nav_IsReady, "Run-WaitNavIsReady", new TaskManagerConfiguration(int.MaxValue));
        this.taskManager.Enqueue(() => ADLogging.Debug($"Start Navigation"));
        this.taskManager.Enqueue(() => this.StartNavigation(startFromZero), "Run-StartNavigation");

        if (this.currentLoop == 0)
        {
            this.currentLoop = 1;
            if (Configuration.Meta.AutoDutyModeEnum == AutoDutyMode.Playlist)
            {
                Configuration.Meta.LoopTimes = Plugin.PlaylistCurrentEntry?.count ?? Configuration.Meta.LoopTimes;
                Plugin.PlaylistCurrentEntry!.curCount = 0;
            }
        }
    }

    internal void LoopTasks(bool queue = true, bool between = true)
    {
        this.taskManager.Enqueue(() => this.CurrentTerritoryContent != null, "Loop-WaitTillTerritory");

        bool multiboxClient = MultiboxUtility.Config is { MultiBox: true, Host: false };
        if (multiboxClient)
            queue = true;

        foreach (LoopActionConfig loopAction in Configuration.Loop.Between.Actions)
            if (between || loopAction.Locked)
                loopAction.Run(ref queue);

        if (multiboxClient)
            queue = false;

        if (MultiboxUtility.Config.MultiBox)
        {
            if (MultiboxUtility.Config.Host)
                MultiboxUtility.MultiboxBlockingNextStep = true;
            else
                this.taskManager.Enqueue(() => MultiboxUtility.MultiboxBlockingNextStep = true);
        }

        if (!queue)
        {
            this.LoopsCompleteActions();
            return;
        }

        SchedulerHelper.ScheduleAction("LoopContinueTask", () =>
                                                           {
                                                               if (Plugin.States is PluginState.None)
                                                                   return;

                                                               bool leveling = Configuration.Meta.AutoDutyModeEnum == AutoDutyMode.Looping && this.LevelingEnabled;

                                                               if (leveling && LevelingHelper.ShouldAutoSwitchJob())
                                                               {
                                                                   // 到切换等级线：先切职业，切完再选下一个本
                                                                   if (this.TryEnqueueAutoSwitchJob())
                                                                       this.taskManager.Enqueue(() => this.QueueNextLoopDuty(), "Loop-AutoSwitch-Continue");

                                                                   return;
                                                               }

                                                               this.QueueNextLoopDuty();
                                                           }, () => !MultiboxUtility.MultiboxBlockingNextStep);
    }

    /// <summary>选下一个本并把下一圈的任务排进 TaskManager（自动练级时按当前职业等级/装等重新选）。</summary>
    private void QueueNextLoopDuty()
    {
        if (Plugin.States is PluginState.None)
            return;

        if (Configuration.Meta.AutoDutyModeEnum == AutoDutyMode.Looping && this.LevelingEnabled)
        {
            ADLogging.Info("Leveling Enabled");
            Content? duty = LevelingHelper.SelectHighestLevelingRelevantDuty(this.LevelingModeEnum);
            if (duty != null)
            {
                if (this.LevelingModeEnum == LevelingMode.Support && Configuration.Meta.PreferTrustOverSupportLeveling && duty.ClassJobLevelRequired > 70)
                {
                    this.levelingModeEnum           = LevelingMode.Trust_Solo;
                    Configuration.Meta.dutyModeEnum = DutyMode.Trust;

                    Content? dutyTrust = LevelingHelper.SelectHighestLevelingRelevantDuty(this.LevelingModeEnum);

                    if (duty != dutyTrust)
                    {
                        ADLogging.Info("Trust can't run highest support duty");

                        this.levelingModeEnum           = LevelingMode.Support;
                        Configuration.Meta.dutyModeEnum = DutyMode.Support;
                    }
                }

                ADLogging.Info($"Next Leveling Duty: {duty.Name} with {Configuration.Meta.dutyModeEnum} {this.levelingModeEnum}");
                this.CurrentTerritoryContent = duty;
                ContentPathsManager.DictionaryPaths[duty.TerritoryType].SelectPath(out this.currentPath);
            }
            else
            {
                this.currentLoop = Configuration.Meta.LoopTimes;
                this.LoopsCompleteActions();
                return;
            }
        }

        this.taskManager.Enqueue(() => ADLogging.Debug($"Registering New Loop"));

        this.Queue(this.CurrentTerritoryContent!);
        this.taskManager.Enqueue(() => ADLogging.Debug($"Incrementing LoopCount, Setting Action Var, Wait for CorrectTerritory, PlayerIsValid, DutyStarted, and NavIsReady"));
        this.taskManager.Enqueue(() =>
                                 {
                                     if (Configuration.Meta.AutoDutyModeEnum == AutoDutyMode.Playlist)
                                     {
                                         this.currentLoop             = this.PlaylistCurrentEntry?.curCount ?? this.currentLoop + 1;
                                         Configuration.Meta.LoopTimes = this.PlaylistCurrentEntry?.count    ?? Configuration.Meta.LoopTimes;
                                     }
                                     else
                                     {
                                         this.currentLoop ++;
                                     }
                                 }, "Loop-IncrementCurrentLoop");
        this.taskManager.Enqueue(() => this.action = Loc.Get("Runtime.Status.Looping", this.CurrentTerritoryContent?.Name, this.currentLoop, Configuration.Meta.LoopTimes), "Loop-SetAction");
        this.taskManager.Enqueue(() => Svc.ClientState.TerritoryType == this.CurrentTerritoryContent?.TerritoryType, "Loop-WaitCorrectTerritory",
                                 new TaskManagerConfiguration(int.MaxValue));
        this.taskManager.Enqueue(() => PlayerHelper.IsValid,                 "Loop-WaitPlayerValid", new TaskManagerConfiguration(int.MaxValue));
        this.taskManager.Enqueue(() => Svc.DutyState.IsDutyStarted,          "Loop-WaitDutyStarted", new TaskManagerConfiguration(int.MaxValue));
        this.taskManager.Enqueue(() => VNavmesh_IPCSubscriber.Nav_IsReady, "Loop-WaitNavReady", new TaskManagerConfiguration(int.MaxValue));
        this.taskManager.Enqueue(() => ADLogging.Debug($"StartNavigation"));
        this.taskManager.Enqueue(() => this.StartNavigation(true), "Loop-StartNavigation");
    }

    /// <summary>
    /// 当前职业到达切换等级线：排队把套装切到等级最低的可选职业。
    /// 返回 false 表示没有可切的职业（已经停止循环）。
    /// </summary>
    private unsafe bool TryEnqueueAutoSwitchJob()
    {
        Job? targetJob = LevelingHelper.FindAutoSwitchTargetJob();

        if (targetJob == null)
        {
            ADLogging.Warning("自动切换职业：没有可切换的低等级职业，停止自动练级");
            this.currentLoop = Configuration.Meta.LoopTimes;
            this.LoopsCompleteActions();
            return false;
        }

        Job target = targetJob.Value;

        if (!LevelingHelper.TryGetGearsetForJob(target, out int gearsetId, out short targetItemLevel))
        {
            ADLogging.Warning($"自动切换职业：{target} 没有可用套装，停止自动练级");
            this.currentLoop = Configuration.Meta.LoopTimes;
            this.LoopsCompleteActions();
            return false;
        }

        ADLogging.Info($"自动切换职业：{Player.Job} (Lv{PlayerHelper.GetCurrentLevelFromSheet(Player.Job)}) -> {target} (Lv{PlayerHelper.GetCurrentLevelFromSheet(target)})，切换等级线 {LevelingHelper.AutoSwitchJobLevel}");

        // 目标职业低于 71 级（或装备不够 370）时 Trust 练级选不出本，先把练级模式切回 Support
        if (this.LevelingModeEnum.IsTrustLeveling() && (PlayerHelper.GetCurrentLevelFromSheet(target) < 71 || targetItemLevel < 370))
        {
            this.levelingModeEnum           = LevelingMode.Support;
            Configuration.Meta.dutyModeEnum = DutyMode.Support;
            ADLogging.Info("自动切换职业：目标职业不满足 Trust 条件，练级模式切回 Support");
        }

        int  attempts    = 0;
        long lastAttempt = 0;

        this.taskManager.Enqueue(() =>
        {
            RaptureGearsetModule* module = RaptureGearsetModule.Instance();

            if (module == null || !module->IsValidGearset(gearsetId))
            {
                ADLogging.Warning($"自动切换职业：套装 {gearsetId} 不可用");
                return true;
            }

            if (Player.Job == target)
                return PlayerHelper.IsReadyFull;

            long now = Environment.TickCount64;

            if (now - lastAttempt < 1000)
                return false;

            if (attempts++ >= 30)
            {
                ADLogging.Warning($"自动切换职业：{target} 切换超时，沿用当前职业继续");
                return true;
            }

            lastAttempt = now;
            module->EquipGearset(gearsetId);
            return false;
        }, "AutoSwitchJob-Equip", new TaskManagerConfiguration(int.MaxValue));

        return true;
    }

    private void LoopsCompleteActions()
    {
        this.SetGeneralSettings(false);

        this.taskManager.Enqueue(() => PlayerHelper.IsReadyFull);

        bool terminationEnabled = Configuration.Loop.Termination.Enabled;

        foreach (LoopActionConfig loopAction in Configuration.Loop.Termination.Actions)
            if (terminationEnabled || loopAction.Locked)
            {
                bool queue = false;
                loopAction.Run(ref queue);
            }

        if (terminationEnabled)
            switch (Configuration.Loop.Termination.TerminationMethodEnum)
            {
                case TerminationMode.Kill_PC:
                {
                    this.taskManager.Enqueue(() => ADLogging.Debug($"Killing PC"));
                    if (!Configuration.Loop.Termination.TerminationKeepActive)
                    {
                        Configuration.Loop.Termination.TerminationMethodEnum = TerminationMode.Do_Nothing;
                        ConfigurationProfileV2.Save();
                    }

                    this.taskManager.Enqueue(() =>
                                             {
                                                 if (OperatingSystem.IsWindows())
                                                 {
                                                     ProcessStartInfo startinfo = new("shutdown.exe", "-s -t 20");
                                                     Process.Start(startinfo);
                                                 }
                                                 else if (OperatingSystem.IsLinux())
                                                 {
                                                     //Educated guess
                                                     ProcessStartInfo startinfo = new("shutdown", "-t 20");
                                                     Process.Start(startinfo);
                                                 }
                                                 else if (OperatingSystem.IsMacOS())
                                                 {
                                                     //hell if I know
                                                 }
                                             }, "Enqueuing SystemShutdown");
                    this.taskManager.Enqueue(() => Chat.ExecuteCommand($"/xlkill"), "Killing the game");
                    break;
                }
                case TerminationMode.Kill_Client:
                {
                    this.taskManager.Enqueue(() => ADLogging.Debug($"Killing Client"));
                    if (!Configuration.Loop.Termination.TerminationKeepActive)
                    {
                        Configuration.Loop.Termination.TerminationMethodEnum = TerminationMode.Do_Nothing;
                        ConfigurationProfileV2.Save();
                    }

                    this.taskManager.Enqueue(() => Chat.ExecuteCommand($"/xlkill"), "Killing the game");
                    break;
                }
                case TerminationMode.Logout:
                {
                    this.taskManager.Enqueue(() => ADLogging.Debug($"Logging Out"));
                    if (!Configuration.Loop.Termination.TerminationKeepActive)
                    {
                        Configuration.Loop.Termination.TerminationMethodEnum = TerminationMode.Do_Nothing;
                        ConfigurationProfileV2.Save();
                    }

                    this.taskManager.Enqueue(() => PlayerHelper.IsReady);
                    this.taskManager.EnqueueDelay(2000);
                    this.taskManager.Enqueue(() => Chat.ExecuteCommand($"/logout"));
                    this.taskManager.Enqueue(() => AddonHelper.ClickSelectYesno());
                    break;
                }
                case TerminationMode.Start_AR_Multi_Mode:
                    this.taskManager.Enqueue(() => ADLogging.Debug($"Starting AR Multi Mode"));
                    this.taskManager.Enqueue(() => Chat.ExecuteCommand($"/ays multi e"));
                    break;
                case TerminationMode.Start_AR_Night_Mode:
                    this.taskManager.Enqueue(() => ADLogging.Debug($"Starting AR Night Mode"));
                    this.taskManager.Enqueue(() => Chat.ExecuteCommand($"/ays night e"));
                    break;
                case TerminationMode.Do_Nothing:
                default:
                    break;
            }

        ADLogging.Debug($"Removing Looping, Setting CurrentLoop to 0, and Setting Stage to Stopped");

        this.States   &= ~PluginState.Looping;
        this.currentLoop =  0;
        this.taskManager.Enqueue(() => SchedulerHelper.ScheduleAction("SetStageStopped", () => this.Stage = Stage.Stopped, 1));
    }

    private void Queue(Content content)
    {
        ADLogging.Debug($"Queueing duty: {content.Name} with mode {Configuration.Meta.DutyModeEnum}");
        if (Configuration.Meta.DutyModeEnum == DutyMode.Variant)
        {
            this.variantManager.RegisterVariantDuty(content);
        }
        else if (Configuration.Meta.DutyModeEnum.EqualsAny(DutyMode.Regular, DutyMode.Trial, DutyMode.Raid, DutyMode.Support, DutyMode.Trust, DutyMode.NoviceHall))
        {
            this.taskManager.Enqueue(() => QueueHelper.Invoke(content, Configuration.Meta.DutyModeEnum), "Queue-Invoke");
            this.taskManager.EnqueueDelay(50);
            this.taskManager.Enqueue(() => QueueHelper.State != ActionState.Running, "Queue-WaitQueueComplete", new TaskManagerConfiguration(int.MaxValue));
        }
        else if (Configuration.Meta.DutyModeEnum == DutyMode.Squadron)
        {
            this.taskManager.Enqueue(() => GotoBarracksHelper.Invoke(), "Queue-GotoBarracksInvoke");
            this.taskManager.EnqueueDelay(50);
            this.taskManager.Enqueue(() => GotoBarracksHelper.State != ActionState.Running && GotoInnHelper.State != ActionState.Running, "Queue-WaitGotoComplete", new TaskManagerConfiguration(int.MaxValue));
            this.squadronManager.RegisterSquadron(content);
        }
        else if (Configuration.Meta.DutyModeEnum == DutyMode.Crucible)
        {
            this.taskManager.Enqueue(CrucibleManager.GotoLauda, "Queue-GotoLaudaInvoke");
            this.taskManager.EnqueueDelay(50);
            this.taskManager.Enqueue(() => GotoHelper.State != ActionState.Running, "Queue-WaitGotoComplete", new TaskManagerConfiguration(int.MaxValue));
            this.crucibleManager.RegisterCrucible(content);
        }

        this.taskManager.Enqueue(() => !PlayerHelper.IsValid, "Queue-WaitNotValid");
        this.taskManager.Enqueue(() => PlayerHelper.IsValid,  "Queue-WaitValid", new TaskManagerConfiguration(int.MaxValue));
    }

}
