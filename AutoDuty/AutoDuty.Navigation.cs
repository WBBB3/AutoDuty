using AutoDuty.Logging;
using AutoDuty.Helpers;
using AutoDuty.IPC;
using AutoDuty.Properties;
using AutoDuty.Windows;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.Automation;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using System.Numerics;

namespace AutoDuty;

using Configurations;
using Dalamud.Game.ClientState.Objects.Enums;
using Data;
using ECommons.Automation.NeoTaskManager;
using FFXIVClientStructs.FFXIV.Client.UI.Arrays;
using Multibox;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static Data.Classes;
using ClassJob = Lumina.Excel.Sheets.ClassJob;
using TaskManager = ECommons.Automation.NeoTaskManager.TaskManager;

public sealed partial class AutoDuty
{
    private void StageReadingPath()
    {
        if (!PlayerHelper.IsValid || !EzThrottler.Check("PathFindFailure") || this.indexer == -1 || this.indexer >= this.Actions.Count)
            return;

        this.action = $"{(this.Actions.Count >= this.indexer ? Plugin.Actions[this.indexer].ToCustomString() : "")}";

        this.pathAction = this.Actions[this.indexer];
        this.navigationRecoveryDestination = null;
        this.navigationRecovery = null;

        if (MultiboxUtility.MultiboxBlockingNextStep)
        {
            if (PartyHelper.PartyInCombat() && (Plugin.DutyData?.StopForCombat ?? true))
            {
                if (Configuration is { DutyConfig: { AutoManageRotationPluginState: true, UsingAlternativeRotationPlugin: false } })
                    this.SetRotationPluginSettings(true);
                VNavmesh_IPCSubscriber.Path_Stop();

                if (this.pathAction.Name.Equals("Boss") && this.pathAction.Position != Vector3.Zero && ObjectHelper.BelowDistanceToPlayer(this.pathAction.Position, 50, 10))
                {
                    if (ObjectHelper.GetBossObject(25) != null)
                    {
                        if (MultiboxUtility.Config.Host)
                            MultiboxUtility.MultiboxBlockingNextStep = false;
                        this.Stage = Stage.Action;
                        return;
                    }
                }
                this.Stage = Stage.Waiting_For_Combat;
            }
            return;
        }

        if (!PlayerHelper.IsReady                          &&
            !Svc.Condition[ConditionFlag.CarryingItem]     &&
            !Svc.Condition[ConditionFlag.CarryingObject]   &&
            this.pathAction.Name is not ("SelectString" or "SelectYesno" or "SelectJournalResult"))
            return;

        ADLogging.Debug($"Starting Action {this.pathAction.ToCustomString()}");

        bool unsync = QueueHelper.ShouldBeUnSynced();

        if (this.pathAction.Tag.HasFlag(ActionTag.Unsynced) && !unsync)
        {
            ADLogging.Debug($"Skipping path entry {this.Actions[this.indexer].Name} because we are synced");
            this.indexer++;
            return;
        }

        if (this.pathAction.Tag.HasFlag(ActionTag.W2W) && !Configuration.DutyConfig.IsW2W(unsync: unsync))
        {
            ADLogging.Debug($"Skipping path entry {this.Actions[this.indexer].Name} because we are not W2W-ing");
            this.indexer++;
            return;
        }

        if (this.pathAction.Tag.HasFlag(ActionTag.Synced) && unsync)
        {
            ADLogging.Debug($"Skipping path entry {this.Actions[this.indexer].Name} because we are unsynced");
            this.indexer++;
            return;
        }

        if (this.pathAction.Tag.HasFlag(ActionTag.Comment))
        {
            ADLogging.Debug($"Skipping path entry {this.Actions[this.indexer].Name} because it is a comment");
            this.indexer++;
            return;
        }

        if (this.pathAction.Tag.HasFlag(ActionTag.Revival))
        {
            ADLogging.Debug($"Skipping path entry {this.Actions[this.indexer].Name} because it is a Revival Tag");
            this.indexer++;
            return;
        }

        if ((this.skipTreasureCoffer || !Configuration.DutyConfig.LootTreasure || Configuration.DutyConfig.LootBossTreasureOnly) && this.pathAction.Tag.HasFlag(ActionTag.Treasure))
        {
            ADLogging.Debug($"Skipping path entry {this.Actions[this.indexer].Name} because we are either in revival mode, LootTreasure is off or BossOnly");
            this.indexer++;
            return;
        }

        if (this.pathAction.Conditions.Any(pac => !pac.IsFulfilled()))
        {
            ADLogging.Debug($"Skipping path entry {this.pathAction.Name} because one of the conditions is not fulfilled");
            this.indexer++;
            return;
        }

        this.DutyData?.StayCloseToTank = !(this.pathAction.Name.Equals("Boss") || this.pathAction.Flags.HasFlag(PathActionFlags.NoPartyCoherency));

        if(MultiboxUtility.Config.Host)
            MultiboxUtility.MultiboxBlockingNextStep = false;

        if (this.pathAction.Position == Vector3.Zero)
        {
            this.Stage = Stage.Action;
            return;
        }

        if (VNavmesh_IPCSubscriber.SimpleMove_PathfindInProgress || VNavmesh_IPCSubscriber.Path_IsRunning)
            VNavmesh_IPCSubscriber.Path_Stop();

        Chat.ExecuteCommand("/automove off");
        StuckHelper.ResetMovement();
        VNavmesh_IPCSubscriber.Path_SetTolerance(0.25f);
        if (this.pathAction is { Name: "MoveTo", Arguments.Count: > 0 } && bool.TryParse(this.pathAction.Arguments[0], out bool useMesh) && !useMesh)
            VNavmesh_IPCSubscriber.Path_MoveTo([this.pathAction.Position], false);
        else
            VNavmesh_IPCSubscriber.SimpleMove_PathfindAndMoveTo(this.pathAction.Position, false);

        this.Stage = Stage.Moving;
    }

    private void StageMoving()
    {
        if (!PlayerHelper.IsValid || this.indexer == -1 || this.indexer >= this.Actions.Count)
            return;

        Vector3 position = Player.Position;
        if (this.navigationLastPosition is not { } lastPosition ||
            MathF.Abs(position.Y - lastPosition.Y) > 0.05f ||
            Vector3.DistanceSquared(position, lastPosition) > 9f ||
            PlayerHelper.IsJumping || !PlayerHelper.IsReady)
            this.navigationPositionStableSince = Environment.TickCount64;
        this.navigationLastPosition = position;

        this.action = $"{Plugin.Actions[this.indexer].ToCustomString()}";

        if (EzThrottler.Throttle("BossChecker", 25) && this.pathAction.Name.Equals("Boss") && this.pathAction.Position != Vector3.Zero && ObjectHelper.BelowDistanceToPlayer(this.pathAction.Position, 50, 10))
        {
            if (ObjectHelper.GetBossObject(25) != null)
            {
                VNavmesh_IPCSubscriber.Path_Stop();
                this.Stage = Stage.Action;
                return;
            }
        }

        if (PartyHelper.PartyInCombat() && (Plugin.DutyData?.StopForCombat ?? true))
        {
            if (Configuration is { DutyConfig: { AutoManageRotationPluginState: true, UsingAlternativeRotationPlugin: false } })
                this.SetRotationPluginSettings(true);
            VNavmesh_IPCSubscriber.Path_Stop();
            this.Stage = Stage.Waiting_For_Combat;
            return;
        }

        if (PlayerHelper.IsJumping || !PlayerHelper.IsReady ||
            Environment.TickCount64 - this.navigationPositionStableSince < 500)
        {
            StuckHelper.ResetMovement();
            return;
        }

        if (this.navigationRecovery != null)
        {
            StuckHelper.ResetMovement();
            this.navigationRecovery.Update();
            if (!this.navigationRecovery.IsComplete)
                return;
            var recoveryPath = this.navigationRecovery.Path;
            string recoveryFailure = this.navigationRecovery.FailureReason;
            Vector3 recoveryStart = this.navigationRecovery.StartPosition;
            bool recoveryDrop = this.navigationRecovery.IsDrop;
            bool recoveryFallback = this.navigationRecovery.IsFallbackDrop;
            this.navigationRecovery = null;
            if (recoveryPath is { Count: > 0 } &&
                Vector3.Distance(Player.Position, recoveryStart) <= 1.5f)
            {
                this.navigationRecoveryDestination = recoveryPath[^1];
                VNavmesh_IPCSubscriber.Path_SetTolerance(0.25f);
                VNavmesh_IPCSubscriber.Path_MoveTo(recoveryPath, false);
                ADLogging.Warning($"Recovering incomplete route on collision-checked {(recoveryDrop ? (recoveryFallback ? "drop (fallback)" : "drop") : "ground")}: index={this.indexer}, points={recoveryPath.Count}, target={this.pathAction.Position}");
            }
            else
            {
                ADLogging.Warning($"No collision-checked ground route found: index={this.indexer}, target={this.pathAction.Position}, reason={recoveryFailure}");
                this.Stage = Stage.Reading_Path;
            }
            return;
        }

        unsafe
        {
            if (ActionManager.Instance()->CastActionId == 6)
                return;

            if (!PlayerHelper.IsCasting && StuckHelper.IsStuck(out byte stuckCount))
            {
                VNavmesh_IPCSubscriber.Path_Stop();
                if (Configuration.DutyConfig.Stuck.StuckReturn && stuckCount >= Configuration.DutyConfig.Stuck.StuckReturnX)
                {
                    ADLogging.Debug($"Using Stuck Return Action");
                    if (ActionManager.Instance()->GetActionStatus(ActionType.Action, 6) == 0)
                    {
                        BossMod_IPCSubscriber.SetMovement(false);
                        this.SetRotationPluginSettings(false, false, true);
                        ActionManager.Instance()->UseAction(ActionType.Action, 6); // Chat.ExecuteCommand("/return");
                        SchedulerHelper.ScheduleAction("StuckHelperReturnInsurance", () =>
                                                                                     {
                                                                                         VNavmesh_IPCSubscriber.Path_Stop();
                                                                                         ActionManager.Instance()->UseAction(ActionType.Action, 6); //Chat.ExecuteCommand("/return");
                                                                                     }, () => ActionManager.Instance()->CastActionId != 6 &&
                                                                                              ActionManager.Instance()->GetActionStatus(ActionType.Action, 6) == 0 && PlayerHelper.IsReady, false);

                        SchedulerHelper.ScheduleAction("StuckHelperReturn", () =>
                                                                            {
                                                                                VNavmesh_IPCSubscriber.Path_Stop();
                                                                                Plugin.Stage           = Stage.Revived;
                                                                                DeathHelper.DeathState = PlayerLifeState.Revived;

                                                                                SchedulerHelper.ScheduleAction("StuckHelperUnschedule", () => SchedulerHelper.DescheduleAction("StuckHelperReturnInsurance"),
                                                                                                               () => DeathHelper.DeathState == PlayerLifeState.Alive);
                                                                            }, () => ActionManager.Instance()->CastActionId != 6 && PlayerHelper.IsReady);
                        return;
                    }
                    else
                    {
                        ADLogging.Debug("Return action not available");
                        if (InDungeon)
                        {
                            // 副本里活着时 Return 本来就用不了；vnavmesh 此时又可能一直“running”（还有 1 个到不了的路点），
                            // 不会走下面的 incomplete-route 重试，必须在这里把卡住当作路线失败，
                            // 让地面/下落恢复有机会接手，并把重试耗尽后变成明确的暂停报错。
                            this.HandleStuckIncompleteRoute();
                            return;
                        }
                    }
                }
                else if (Configuration.DutyConfig.Stuck.RebuildNavmeshOnStuck && stuckCount >= Configuration.DutyConfig.Stuck.RebuildNavmeshAfterStuckXTimes)
                {
                    VNavmesh_IPCSubscriber.GetNav_Rebuild();
                }

                this.Stage = Stage.Idle;
                this.Stage = Stage.Reading_Path;
                return;
            }
        }

        float arrivalTolerance = this.pathAction.Name.EqualsIgnoreCase("Interactable") ? 2f : 1f;
        if (this.navigationRecoveryDestination is { } recoveryDestination &&
            ObjectHelper.GetDistanceToPlayer(recoveryDestination) <= 0.5f)
        {
            VNavmesh_IPCSubscriber.Path_Stop();
            ADLogging.Info($"Ground route rejoined navmesh: index={this.indexer}, target={this.pathAction.Position}");
            this.Stage = Stage.Reading_Path;
            return;
        }
        bool reachedDestination = ObjectHelper.GetDistanceToPlayer(this.pathAction.Position) <= arrivalTolerance;
        if (!reachedDestination && !VNavmesh_IPCSubscriber.SimpleMove_PathfindInProgress &&
            !VNavmesh_IPCSubscriber.Path_IsRunning && VNavmesh_IPCSubscriber.Path_NumWaypoints == 0 &&
            EzThrottler.Throttle("RetryIncompleteRoute", 1000))
        {
            this.HandleIncompleteRoute();
            return;
        }

        if (reachedDestination &&
            EzThrottler.Throttle("AdvanceStep" + this.indexer, 100))
        {
            if (this.pathAction.Name.IsNullOrEmpty() || this.pathAction.Name.Equals("MoveTo") || this.pathAction.Name.Equals("TreasureCoffer") || this.pathAction.Name.Equals("Revival"))
            {
                this.Stage = Stage.Reading_Path;
                if (this.pathAction.ConditionsUntil.Count == 0 || this.pathAction.ConditionsUntil.All(c => c.IsFulfilled()))
                    this.indexer++;
            }
            else
            {
                VNavmesh_IPCSubscriber.Path_Stop();
                this.Stage = Stage.Action;
            }

            return;
        }
    }

    /// <summary>
    /// StuckHelper 检测到角色卡住、但 vnavmesh 仍报告“在跑且有路点”时，不会进入上面的 incomplete-route 重试分支。
    /// 副本里 Return 又不可用，这里把卡住当作当前路点失败：每个路点第一次先重置重试计数，让 GroundPathRecovery
    /// （含长落差直接下落）有机会接手；后续卡住走 2/3 次重试，超过 3 次按原有逻辑暂停并写 ERR。
    /// </summary>
    private void HandleStuckIncompleteRoute()
    {
        if (this.navigationStuckRetryIndex != this.indexer)
        {
            this.navigationStuckRetryIndex = this.indexer;
            this.navigationRetryIndex = this.indexer;
            this.navigationRetryCount = 0;
        }
        this.HandleIncompleteRoute();
    }

    /// <summary>当前路点没到达：首次触发地面/下落恢复，之后重试，超过 3 次暂停。</summary>
    private void HandleIncompleteRoute()
    {
        if (this.navigationRetryIndex != this.indexer)
        {
            this.navigationRetryIndex = this.indexer;
            this.navigationRetryCount = 0;
        }
        if (++this.navigationRetryCount > 3)
        {
            ADLogging.Error($"Route destination not reached: index={this.indexer}, player={Player.Position}, target={this.pathAction.Position}. Navigation paused without advancing the route.");
            this.Stage = Stage.Paused;
            return;
        }
        if (this.navigationRetryCount == 1 && PlayerHelper.IsReady &&
            this.pathAction.Name is "MoveTo" or "Boss" or "StopForCombat" or "Wait")
        {
            this.navigationRecovery = GroundPathRecovery.FindPath(Player.Position, this.pathAction.Position);
            ADLogging.Warning($"Checking ground route recovery: index={this.indexer}, target={this.pathAction.Position}");
            return;
        }
        ADLogging.Warning($"Retrying incomplete route: index={this.indexer}, attempt={this.navigationRetryCount}, target={this.pathAction.Position}");
        this.Stage = Stage.Reading_Path;
    }

    private void StageAction()
    {
        if (this.indexer == -1 || this.indexer >= this.Actions.Count)
            return;

        if (Configuration is { DutyConfig: { AutoManageRotationPluginState: true, UsingAlternativeRotationPlugin: false } } && !Svc.Condition[ConditionFlag.OccupiedInCutSceneEvent])
            this.SetRotationPluginSettings(true);

        if (!this.taskManager.IsBusy && EzThrottler.Throttle("AdvanceStep" + this.indexer, 100))
        {
            this.Stage = Stage.Reading_Path;

            PathAction? curAction = this.indexer < this.Actions.Count ? this.Actions[this.indexer] : null;

            if (curAction == null || (curAction.ConditionsUntil.Count == 0 || curAction.ConditionsUntil.All(c => c.IsFulfilled())))
                this.indexer++;
        }
    }

    private void StageWaitingForCombat()
    {
        if (!EzThrottler.Throttle("CombatCheck", 250) || !PlayerHelper.IsReady || this.indexer == -1 || this.indexer >= this.Actions.Count || this.pathAction == null)
            return;

        this.action = Loc.Get("Runtime.Actions.WaitCombat");

        if (ReflectionHelper.Avarice_Reflection.PositionalChanged(out Positional positional))
            BossMod_IPCSubscriber.SetPositional(positional);

        if (this.pathAction.Name.Equals("Boss") && this.pathAction.Position != Vector3.Zero && ObjectHelper.GetDistanceToPlayer(this.pathAction.Position) < 50)
        {
            if (ObjectHelper.GetBossObject(25) != null)
            {
                VNavmesh_IPCSubscriber.Path_Stop();
                this.Stage = Stage.Action;
                return;
            }
        }

        if (PartyHelper.PartyInCombat())
        {
            if (Plugin.pathAction?.Name != "Boss")
            {
                unsafe
                {
                    IBattleChara?[] inCombatEnemies = [.. EnemyListNumberArray.Instance()->Enemies.ToArray().Where(x => x.MaxHPPercent > 0).
                                                                                                   Select(x => Svc.Objects.FirstOrDefault(y => y.EntityId == x.EntityId) as IBattleChara)];

                    if (inCombatEnemies.Length > 0 && inCombatEnemies.All(x =>
                                                                              x != null               &&
                                                                              !ObjectHelper.IsBoss(x) &&
                                                                              (ObjectHelper.GetDistanceToPlayer(x) > 25 ||
                                                                               !x.IsTargetable)))
                    {
                        if (EzThrottler.Throttle("CombatRangeCheck", 500))
                            foreach (IBattleChara? enemy in inCombatEnemies)
                            {
                                Vector3? vector3 = VNavmesh_IPCSubscriber.Query_Mesh_PointOnFloor(enemy!.Position, false, 5f);
                                if (vector3.HasValue)
                                {
                                    VNavmesh_IPCSubscriber.SimpleMove_PathfindAndMoveTo(vector3.Value, false);
                                    return;
                                }
                            }
                        else
                            return;
                    }
                    else
                    {
                        VNavmesh_IPCSubscriber.Path_Stop();
                    }
                }
            }

            if (Svc.Targets.Target == null)
            {
                //find and target closest attackable npc, if we are not targeting
                IGameObject? gos = ObjectHelper.GetObjectsByObjectKind(ObjectKind.BattleNpc)?.FirstOrDefault(o => o.GetNameplateKind() is NameplateKind.HostileEngagedSelfUndamaged or NameplateKind.HostileEngagedSelfDamaged && ObjectHelper.GetBattleDistanceToPlayer(o) <= 75);

                if (gos != null)
                    Svc.Targets.Target = gos;
            }
            if (Configuration.DutyConfig.AutoManageBossModAISettings)
            {
                if (Svc.Targets.Target != null)
                {
                    int enemyCount = ObjectFunctions.GetAttackableEnemyCountAroundPoint(Svc.Targets.Target.Position, 15);

                    if (!VNavmesh_IPCSubscriber.SimpleMove_PathfindInProgress && VNavmesh_IPCSubscriber.Path_IsRunning)
                        VNavmesh_IPCSubscriber.Path_Stop();

                    if (enemyCount > 2)
                    {
                        ADLogging.Debug($"Changing MaxDistanceToTarget to {Configuration.DutyConfig.BossMod.MaxDistanceToTargetAoEFloat}, because enemy count = {enemyCount}");
                        BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetAoEFloat);
                    }
                    else
                    {
                        ADLogging.Debug($"Changing MaxDistanceToTarget to {Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat}, because enemy count = {enemyCount}");
                        BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat);
                    }
                }
            }
            else if (!VNavmesh_IPCSubscriber.SimpleMove_PathfindInProgress && VNavmesh_IPCSubscriber.Path_IsRunning)
            {
                VNavmesh_IPCSubscriber.Path_Stop();
            }
        }
        else if (!PartyHelper.PartyInCombat() && !VNavmesh_IPCSubscriber.SimpleMove_PathfindInProgress)
        {
            BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat);

            VNavmesh_IPCSubscriber.Path_Stop();
            this.Stage = Stage.Reading_Path;
        }
    }

    public void StartNavigation(bool startFromZero = true)
    {
        ADLogging.Debug($"StartNavigation: startFromZero={startFromZero}");
        if (ContentHelper.DictionaryContent.TryGetValue(Svc.ClientState.TerritoryType, out Content? content))
        {
            this.CurrentTerritoryContent = content;
            this.pathFile                = $"{Plugin.pathsDirectory.FullName}/({Svc.ClientState.TerritoryType}) {content.EnglishName?.Replace(":", "")}.json";
            this.LoadPath();

            if (false && content.DutyModes != DutyMode.None)
            {
                ADLogging.Info("Identifying duty mode");
                if (PartyHelper.PartyMember2?.ObjectKind == ObjectKind.BattleNpc)
                    unsafe
                    {
                        Span<FFXIVClientStructs.FFXIV.Client.Game.UI.Buddy.BuddyMember> span = new(UIState.Instance()->Buddy.DutyHelperInfo.DutyHelpers, 7);

                         if (span[0].Synced == 0)
                         {
                             Configuration.Meta.dutyModeEnum = content.DutyModes.HasFlag(DutyMode.Squadron) ?
                                                              DutyMode.Squadron : DutyMode.Trust;
                         }
                         else
                         {
                             Configuration.Meta.dutyModeEnum = DutyMode.Support;
                         }
                    }
                else
                    Configuration.Meta.dutyModeEnum = content.DutyModes.GetFlags().FirstOrDefault(dm => dm is not (DutyMode.None or DutyMode.Squadron or DutyMode.Support or DutyMode.Trust));

                int level = Player.Level;
                Configuration.Meta.Unsynced = level == PlayerHelper.GetCurrentLevelFromSheet() && level - content.ClassJobLevelRequired > 3;
                ADLogging.Info("DUTYMODE: " + Configuration.Meta.dutyModeEnum + " out of " + content.DutyModes + " - " + string.Join("|",content.DutyModes.GetFlags().Select(dm => dm.ToString())));
            }
        }
        else
        {
            this.CurrentTerritoryContent = null;
            this.pathFile                = "";
            MainWindow.ShowPopup("Error", "Unable to load content for Territory");
            return;
        }
        //MainWindow.OpenTab("Mini");
        if (Configuration.Overlay.Show)
            //MainWindow.IsOpen = false;
            this.Overlay.IsOpen = true;

        this.mainListClicked =  false;
        this.Stage           =  Stage.Reading_Path;
        this.States          |= PluginState.Navigating;

        this.DutyData = new DutyDataTemporary();

        if (Configuration.DutyConfig.AutoManageVnavAlignCamera && !VNavmesh_IPCSubscriber.Path_GetAlignCamera)
            VNavmesh_IPCSubscriber.Path_SetAlignCamera(true);

        if (Configuration is { DutyConfig: { AutoManageBossModAISettings: true, BossMod.UpdatePresetsAutomatically: true }})
        {
            BossMod_IPCSubscriber.RefreshPreset("AutoDuty",         Resources.AutoDutyPreset);
            BossMod_IPCSubscriber.RefreshPreset("AutoDuty Passive", Resources.AutoDutyPassivePreset);
        }

        if (Configuration.DutyConfig.AutoManageBossModAISettings)
            SetBMSettings();
        if (Configuration is { DutyConfig: { AutoManageRotationPluginState: true, UsingAlternativeRotationPlugin: false } })
            this.SetRotationPluginSettings(true);

        if (Configuration.DutyConfig.LootTreasure)
        {
            if (PandorasBox_IPCSubscriber.IsEnabled)
                PandorasBox_IPCSubscriber.SetFeatureEnabled("Automatically Open Chests", Configuration.DutyConfig.LootMethodEnum is LootMethod.Pandora or LootMethod.All);
            this.lootTreasure = Configuration.DutyConfig.LootMethodEnum is LootMethod.AutoDuty or LootMethod.All;
        }
        else
        {
            if (PandorasBox_IPCSubscriber.IsEnabled)
                PandorasBox_IPCSubscriber.SetFeatureEnabled("Automatically Open Chests", false);
            this.lootTreasure = false;
        }
        ADLogging.Info("Starting Navigation");
        this.navigationRetryIndex = -1;
        this.navigationRetryCount = 0;
        this.navigationStuckRetryIndex = -1;
        this.navigationRecoveryDestination = null;
        this.navigationRecovery = null;
        this.navigationLastPosition = null;
        this.navigationPositionStableSince = Environment.TickCount64;
        if (startFromZero)
            this.indexer = 0;
    }

    private void DoneNavigating()
    {
        this.States &= ~PluginState.Navigating;
        this.CheckFinishing();
    }

    private void CheckFinishing()
    {
        //we finished lets exit the duty or stop
        if ((Configuration.DutyConfig.AutoExitDuty || this.currentLoop < Configuration.Meta.LoopTimes))
        {
            if (!this.Stage.EqualsAny(Stage.Stopped, Stage.Paused) &&
                (!Configuration.DutyConfig.OnlyExitWhenDutyDone || this.dutyState == DutyState.DutyComplete) &&
                !this.States.HasFlag(PluginState.Navigating))
            {
                if (ExitDutyHelper.State != ActionState.Running)
                    this.ExitDuty();
                if (Configuration is { DutyConfig: { AutoManageRotationPluginState: true, UsingAlternativeRotationPlugin: false } })
                    this.SetRotationPluginSettings(false);
                if (Configuration.DutyConfig.AutoManageBossModAISettings)
                    BossMod_IPCSubscriber.DisablePresets();
            }
        }
        else
        {
            this.Stage = Stage.Stopped;
        }
    }

}
