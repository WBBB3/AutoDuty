global using AutoDuty.Managers;
global using ECommons.GameHelpers;
global using static AutoDuty.AutoDuty;
global using static AutoDuty.Data.Classes;
global using static AutoDuty.Data.Enums;
global using static AutoDuty.Data.Extensions;
using AutoDuty.External;
using AutoDuty.Logging;
using AutoDuty.Helpers;
using AutoDuty.IPC;
using AutoDuty.Updater;
using AutoDuty.Windows;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Serilog.Events;
using System.Diagnostics;
using System.Numerics;

namespace AutoDuty;

using Configurations;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.DutyState;
using Data;
using ECommons.Automation.NeoTaskManager;
using ECommons.Configuration;
using ECommons.EzIpcManager;
using ECommons.IPC.Subscribers;
using Multibox;
using Pictomancy;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static Data.Classes;
using ClassJob = Lumina.Excel.Sheets.ClassJob;
using TaskManager = ECommons.Automation.NeoTaskManager.TaskManager;

// TODO:
// Scrapped interable list, going to implement an internal list that when a interactable step end in fail, the Dataid gets add to the list and is scanned for from there on out, if found we goto it and get it, then remove from list.
// Need to expand AutoRepair to include check for level and stuff to see if you are eligible for self repair. and check for dark matter

public sealed partial class AutoDuty : IDalamudPlugin
{
    [PluginService]
    internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    internal List<PathAction>           Actions       { get;       set; } = [];
    internal List<uint>                 Interactables { get;       set; } = [];
    internal int                        currentLoop                       = 0;
    internal KeyValuePair<ushort, Job?> currentPlayerItemLevelAndClassJob = new(0, null);

    internal Content? CurrentTerritoryContent
    {
        get => Configuration.Meta.AutoDutyModeEnum switch
        {
            AutoDutyMode.Playlist when this.States.HasFlag(PluginState.Looping) || !InDungeon => (this.PlaylistCurrent.Entries.Count >= 0 && this.playlistIndex < this.PlaylistCurrent.Entries.Count && this.playlistIndex >= 0) ?
                                                                                                     this.PlaylistCurrent.Entries[this.playlistIndex].Content : null,
            AutoDutyMode.Looping or _ => field
        };
        set
        {
            this.currentPlayerItemLevelAndClassJob = PlayerHelper.IsValid ? new KeyValuePair<ushort, Job?>(InventoryHelper.CurrentItemLevel, Player.Job) : new KeyValuePair<ushort, Job?>(0, null);
            field           = value;
        }
    } = null;

    internal byte VariantPath
    {
        get => Configuration.Meta.AutoDutyModeEnum switch
        {
            AutoDutyMode.Playlist when this.States.HasFlag(PluginState.Looping) || !InDungeon => (this.PlaylistCurrent.Entries.Count >= 0 && this.playlistIndex < this.PlaylistCurrent.Entries.Count && this.playlistIndex >= 0) ?
                                                                                                     this.PlaylistCurrent.Entries[this.playlistIndex].variantPathIndex : (byte) 0,
            AutoDutyMode.Looping or _ => field
        };
        set;
    }

    internal uint currentTerritoryType = 0;
    internal int  currentPath          = -1;

    internal Playlist PlaylistCurrent
    {
        get => field;
        set
        {
            if (field != value)
            {
                field = value;

                this.playlistIndex = 0;
            }
        }
    } = new();

    internal int      playlistIndex   = 0;

    internal PlaylistEntry? PlaylistCurrentEntry => this.playlistIndex >= 0 && this.playlistIndex < this.PlaylistCurrent.Entries.Count ?
                                                        this.PlaylistCurrent.Entries[this.playlistIndex] : null;

    internal bool SupportLevelingEnabled => this.LevelingModeEnum == LevelingMode.Support;
    internal bool TrustLevelingEnabled   => this.LevelingModeEnum.IsTrustLeveling();
    internal bool LevelingEnabled        => this.LevelingModeEnum != LevelingMode.None;

    internal static   string         Name   => "AutoDuty";
    internal static   AutoDuty       Plugin { get; private set; } = null!;
    internal readonly DirectoryInfo  pathsDirectory   = null!;
    internal readonly FileInfo       assemblyFileInfo = null!;
    internal readonly FileInfo       configFile       = null!;
    internal readonly DirectoryInfo? dalamudDirectory;
    internal          DirectoryInfo? assemblyDirectoryInfo;

    internal static   ConfigurationProfileV2 Configuration => ConfigurationMain.Instance.GetCurrentConfig;
    internal readonly WindowSystem           windowSystem = new("AutoDuty");

    internal DateTime runStartTime = DateTime.UnixEpoch;
    public   string?  currentlyActivePluginConfig;

    public   int   Version { get; set; }
    internal Stage previousStage = Stage.Stopped;

    internal Stage Stage
    {
        get;
        set
        {
            switch (value)
            {
                case Stage.Stopped:
                    this.StopAndResetAll();
                    break;
                case Stage.Paused:
                    ADLogging.Warning($"Navigation pause requested: stage={field}, index={this.indexer}, task={this.taskManager.CurrentTask?.Name ?? "none"}\n{new StackTrace(1, false)}");
                    this.previousStage = this.Stage;
                    if (VNavmesh_IPCSubscriber.Path_NumWaypoints > 0)
                        VNavmesh_IPCSubscriber.Path_Stop();
                    FollowHelper.SetFollow(null);
                    this.taskManager.StepMode =  true;
                    this.States               |= PluginState.Paused;
                    break;
                case Stage.Action:
                    this.ActionInvoke();
                    break;
                case Stage.Condition:
                    this.action = Loc.Get("Runtime.Actions.Condition");
                    SchedulerHelper.ScheduleAction("ConditionChangeStageReadingPath", () => field = Stage.Reading_Path,
                                                   () => !Svc.Condition[ConditionFlag.BetweenAreas] && !Svc.Condition[ConditionFlag.BetweenAreas51] && !Svc.Condition[ConditionFlag.Jumping61]);
                    break;
                case Stage.Waiting_For_Combat:
                    BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat);
                    break;
                case Stage.Reading_Path:
                    if (field is not Stage.Waiting_For_Combat and not Stage.Revived and not Stage.Looping and not Stage.Idle)
                        MultiboxUtility.MultiboxBlockingNextStep = true;
                    break;
                case Stage.Idle:
                    if (VNavmesh_IPCSubscriber.Path_NumWaypoints > 0)
                        VNavmesh_IPCSubscriber.Path_Stop();
                    break;
                case Stage.Looping:
                    if(this.runStartTime.Equals(DateTime.UnixEpoch))
                        this.runStartTime = DateTime.UtcNow;
                    goto case Stage.Moving;
                case Stage.Moving:
                case Stage.Dead:
                case Stage.Revived:
                case Stage.Interactable:
                default:
                    break;
            }

            if (field == Stage.Paused && value is not (Stage.Paused or Stage.Stopped))
            {
                // 手动「继续」时给当前路点一次全新的重试预算；否则导航重试计数还停在暂停时的值，
                // 下一帧就会再次满额暂停，看起来像“点继续立刻又报 Route destination not reached”。
                this.navigationRetryIndex = -1;
                this.navigationRetryCount = 0;
                this.navigationStuckRetryIndex = -1;
            }

            if (value is not Stage.Paused)
            {
                this.taskManager.StepMode =  false;
                this.States               &= ~PluginState.Paused;
            }

            if (value is Stage.Stopped or Stage.Paused && !this.runStartTime.Equals(DateTime.UnixEpoch))
            {
                ConfigurationMain.Instance.stats.timeSpent += DateTime.UtcNow.Subtract(this.runStartTime);
                this.runStartTime                          =  DateTime.UnixEpoch;
                ConfigurationProfileV2.Save();
            }

            ADLogging.Debug($"Stage from {field.ToCustomString()} to {value.ToCustomString()}");
            field = value;
        }
    } = Stage.Stopped;

    internal LevelingMode LevelingModeEnum
    {
        get => this.levelingModeEnum;
        set
        {
            if (value != LevelingMode.None)
            {
                ADLogging.Debug($"Setting Leveling mode to {value}");
                Content? duty = LevelingHelper.SelectHighestLevelingRelevantDuty(value);

                if (duty != null)
                {
                    this.levelingModeEnum     = value;
                    MainTab.DutySelected      = ContentPathsManager.DictionaryPaths[duty.TerritoryType];
                    this.CurrentTerritoryContent = duty;
                    MainTab.DutySelected.SelectPath(out this.currentPath);
                    ADLogging.Debug($"Leveling Mode: Setting duty to {duty.Name}");
                }
                else
                {
                    MainTab.DutySelected         = null;
                    this.mainListClicked         = false;
                    this.CurrentTerritoryContent = null;
                    this.levelingModeEnum        = LevelingMode.None;
                    ADLogging.Debug($"Leveling Mode: No appropriate leveling duty found");
                }
            }
            else
            {
                MainTab.DutySelected         = null;
                this.mainListClicked         = false;
                this.CurrentTerritoryContent = null;
                this.levelingModeEnum           = LevelingMode.None;
            }
        }
    }

    internal PluginState States
    {
        get;
        set
        {
            field = value;

            if (Configuration.DutyConfig.DisableRenderWhileActive)
                if(field == PluginState.None)
                    RenderDisableManager.RemoveRequest();
                else
                    RenderDisableManager.PlaceRequest();

        }
    } = PluginState.None;

    internal int  indexer         = -1;
    private int navigationRetryIndex = -1;
    private int navigationRetryCount;
    private int navigationStuckRetryIndex = -1;
    private Vector3? navigationRecoveryDestination;
    private GroundPathRecovery? navigationRecovery;
    private Vector3? navigationLastPosition;
    private long navigationPositionStableSince;
    internal bool mainListClicked = false;

    internal static IGameObject? ClosestObject =>
        Svc.Objects.Where(o => o.IsTargetable && o.ObjectKind.EqualsAny(ObjectKind.EventObj, ObjectKind.BattleNpc)).
            OrderBy(ObjectHelper.GetDistanceToPlayer).TryGetFirst(out IGameObject gameObject) ? gameObject : null;
    internal readonly OverrideCamera           overrideCamera = null!;
    internal          MainWindow               MainWindow { get; init; } = null!;
    internal          CrucibleBoardWindow      CrucibleBoardWindow { get; init; } = null!;
    internal          Overlay                  Overlay    { get; init; } = null!;
    internal static   bool                     InDungeon  => ContentHelper.DictionaryContent.ContainsKey(Svc.ClientState.TerritoryType);

    internal          bool                     skipTreasureCoffer = false;
    internal          string                   action             = "";
    internal          string                   pathFile           = "";
    internal readonly TaskManager              taskManager        = null!;
    internal          Job                      jobLastKnown;
    internal          DutyState                dutyState         = DutyState.None;
    internal          PathAction               pathAction        = new();
    internal readonly List<Classes.LogMessage> dalamudLogEntries = [];
    private           LevelingMode             levelingModeEnum  = LevelingMode.None;
    private const     string                   CommandName       = "/autoduty";
    private readonly  DirectoryInfo            configDirectory   = null!;
    public readonly   ActionsManager           actions           = null!;
    private readonly  SquadronManager          squadronManager   = null!;
    private readonly  VariantManager           variantManager    = null!;
    private readonly  CrucibleManager          crucibleManager   = null!;
    private readonly  OverrideAFK              overrideAfk       = null!;
    private readonly  IPCProvider              ipcProvider       = null!;

    private           IGameObject?                  treasureCofferGameObject;
    //private readonly TinyMessageBus _messageBusSend = new("AutoDutyBroadcaster");
    //private readonly TinyMessageBus _messageBusReceive = new("AutoDutyBroadcaster");
    private         bool           recentlyWatchedCutscene = false;
    private         bool           lootTreasure;
    private         SettingsActive settingsActive         = SettingsActive.None;
    private         SettingsActive bareModeSettingsActive = SettingsActive.None;
    private         DateTime       lastRotationSetTime    = DateTime.MinValue;
    public readonly bool           isDev;

    private readonly (string[] keywords, string description, Action<string[]> action)[] commands = null!;
    private readonly CommandInfo? commandInfo;

    public DutyDataTemporary? DutyData { get; set; } = new();

    public AutoDuty()
    {
        try
        {
            Plugin = this;

            IPCBase.DefaultWrapper = SafeWrapper.IPCException;
            ECommonsMain.Init(PluginInterface, Plugin, Module.DalamudReflector, Module.ObjectFunctions);
            PctService.Initialize(PluginInterface);

            this.isDev = PluginInterface.IsDev;

            //EzConfig.Init<ConfigurationMain>();
            EzConfig.DefaultSerializationFactory = new ConfigurationMain.AutoDutySerializationFactory();

            //Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

            this.configDirectory      = PluginInterface.ConfigDirectory;
            this.configFile            = PluginInterface.ConfigFile;
            this.dalamudDirectory      = this.configFile.Directory?.Parent;
            this.pathsDirectory        = new DirectoryInfo(this.configDirectory.FullName + "/paths");
            this.assemblyFileInfo      = PluginInterface.AssemblyLocation;
            this.assemblyDirectoryInfo = this.assemblyFileInfo.Directory;

            this.Version =
                ((PluginInterface.IsDev     ? new Version(0,0,0, 402) :
                  PluginInterface.IsTesting ? PluginInterface.Manifest.TestingAssemblyVersion ?? PluginInterface.Manifest.AssemblyVersion : PluginInterface.Manifest.AssemblyVersion)!).Revision;

            if (!this.configDirectory.Exists)
                this.configDirectory.Create();
            if (!this.pathsDirectory.Exists)
                this.pathsDirectory.Create();

            this.taskManager = new TaskManager(new TaskManagerConfiguration()
                                               {
                                                   AbortOnTimeout  = false,
                                                   TimeoutSilently = true,
                                                   TimeLimitMS = 10_000,
                                                   ShowDebug = true
                                               });

            TrustHelper.PopulateTrustMembers();
            ContentHelper.PopulateDuties();
            RepairNPCHelper.PopulateRepairNPCs();
            FileHelper.Init();

            ConfigurationMain.Initialization();

            Patcher.Patch(startup: true);

            LocalizationManager.Initialize();

            this.overrideAfk     = new OverrideAFK();
            this.ipcProvider     = new IPCProvider();
            this.squadronManager = new SquadronManager(this.taskManager);
            this.variantManager  = new VariantManager(this.taskManager);
            this.crucibleManager = new CrucibleManager(this.taskManager);
            this.actions         = new ActionsManager(Plugin, this.taskManager);
            this.overrideCamera   = new OverrideCamera();
            this.Overlay          = new Overlay();
            this.MainWindow       = new MainWindow();
            this.windowSystem.AddWindow(this.MainWindow);
            this.windowSystem.AddWindow(this.Overlay);
            this.CrucibleBoardWindow = new CrucibleBoardWindow();
            this.windowSystem.AddWindow(this.CrucibleBoardWindow);

            if (Svc.ClientState.IsLoggedIn)
                this.ClientStateOnLogin();

            ActiveHelper.InvokeAllHelpers();

            this.commands = this.CreateCommands();

            Svc.Commands.AddHandler("/ad", new CommandInfo(this.OnCommand));
            this.commandInfo = new CommandInfo(this.OnCommand)
                               {
                                   HelpMessage = this.GetCommandHelp()
                               };
            Svc.Commands.AddHandler(CommandName, this.commandInfo);

            PluginInterface.UiBuilder.Draw         += this.DrawUI;
            PluginInterface.UiBuilder.OpenConfigUi += this.OpenConfigUI;
            PluginInterface.UiBuilder.OpenMainUi   += this.OpenMainUI;

            Svc.Framework.Update             += this.Framework_Update;
            Svc.Framework.Update             += SchedulerHelper.ScheduleInvoker;
            Svc.ClientState.TerritoryChanged += this.ClientState_TerritoryChanged;
            Svc.ClientState.Login            += this.ClientStateOnLogin;
            Svc.Condition.ConditionChange    += this.Condition_ConditionChange;
            Svc.DutyState.DutyStarted        += this.DutyState_DutyStarted;
            Svc.DutyState.DutyWiped          += this.DutyState_DutyWiped;
            Svc.DutyState.DutyRecommenced    += this.DutyState_DutyRecommenced;
            Svc.DutyState.DutyCompleted      += this.DutyState_DutyCompleted;
            Svc.Log.MinimumLogLevel          =  LogEventLevel.Debug;
            PluginInterface.UiBuilder.Draw   += this.UiBuilderOnDraw;
        }
        catch (Exception e)
        {
            ADLogging.Info($"Failed loading plugin\n{e}");
        }
    }

    private void ClientStateOnLogin()
    {
        if (this.Stage != Stage.Stopped || AutoRetainerMultiModeHelper.State == ActionState.Running)
            return;

        ConfigurationMain.Instance.SetProfileToDefault();

        SchedulerHelper.ScheduleAction("LoginConfig", () =>
                                                      {
                                                          if(!ConfigurationMain.Instance.charByCID.ContainsKey(Player.CID))
                                                              ConfigurationMain.Instance.charByCID.Add(Player.CID, new ConfigurationMain.CharData
                                                                                                                   {
                                                                                                                       CID   = Player.CID,
                                                                                                                       Name  = Player.Name,
                                                                                                                       World = Player.HomeWorldName
                                                                                                                   });

                                                          if (Configuration.Overlay.Show &&
                                                              (!Configuration.Overlay.HideWhenStopped || this.States.HasFlag(PluginState.Looping) ||
                                                               this.States.HasFlag(PluginState.Navigating)))
                                                              SchedulerHelper.ScheduleAction("ShowOverlay", () => this.Overlay.IsOpen = true, () => PlayerHelper.IsReady);

                                                          if (Configuration.Meta.ShowMainWindowOnStartup)
                                                              SchedulerHelper.ScheduleAction("ShowMainWindowOnStartup", this.OpenMainUI, () => PlayerHelper.IsReady);
                                                      }, () => ConfigurationMain.Instance.Initialized);

    }

    private void UiBuilderOnDraw()
    {
        if (PlayerHelper.IsValid)
        {
            using PctDrawList? drawList = PctService.Draw();

            if (drawList != null)
            {
                BuildTab.DrawHelper(drawList);

                if (Configuration.DutyConfig.PathDrawEnabled && this.CurrentTerritoryContent?.TerritoryType == Svc.ClientState.TerritoryType && this.Actions.Count != 0 &&
                    (this.indexer < 0 || this.indexer >= this.Actions.Count || !this.Actions[this.indexer].Name.Equals("Boss") || this.Stage != Stage.Action))
                {
                    Vector3 lastPos         = Player.Position;
                    float   stepCountFactor = (1f / Configuration.DutyConfig.PathDrawStepCount);

                    for (int index = Math.Clamp(this.indexer, 0, this.Actions.Count-1); index < this.Actions.Count; index++)
                    {
                        PathAction curAction = this.Actions[index];
                        if (curAction.Position.LengthSquared() > 1)
                        {
                            float alpha = MathF.Max(0f, 1f - (index - this.indexer) * stepCountFactor);

                            if (alpha > 0)
                            {
                                uint mainColor = ImGui.GetColorU32(new Vector4(1f, 0.2f, 0f, alpha));
                                drawList.AddCircle(curAction.Position, 3, mainColor, 0, 3);

                                if (index > 0)
                                    drawList.AddLine(lastPos, curAction.Position, 0f, ImGui.GetColorU32(new Vector4(0.8f, 0.8f, 0.8f, alpha)));
                                if (index == this.indexer)
                                    drawList.AddLine(Player.Position, curAction.Position, 0, 0x00FFFFFF);

                                drawList.AddText(curAction.Position, ImGui.GetColorU32(new Vector4(alpha + 0.25f)), index.ToString(), 2f);

                                if (curAction.Name.Equals("KillInRange") && int.TryParse(curAction.Arguments[0], out int radius) && radius > 0)
                                {
                                    uint colorU32 = ImGui.GetColorU32(new Vector4(0.4f, 0.2f, 0f, alpha*0.1f));
                                    drawList.AddCircleFilled(curAction.Position, radius, colorU32, mainColor, p: new PctDxParams()
                                                                                                                 {
                                                                                                                     ProjectionHeight = 5f,
                                                                                                                 });
                                }
                            }
                            lastPos = curAction.Position;
                        }
                    }
                }
            }
        }
    }

    private DateTime lastDutyStart = DateTime.MinValue;

    private void DutyState_DutyStarted(IDutyStateEventArgs args)
    {
        this.dutyState         = DutyState.DutyStarted;
        this.lastDutyStart     = DateTime.UtcNow;
        DeathHelper.deathCount = 0;

        if (ContentHelper.DictionaryContent.TryGetValue(Player.Territory.RowId, out Content? content) && content.DutyModes.HasFlag(DutyMode.Regular))
        {
            if(ConfigurationMain.Instance.dutyCountResetDate <= DateTime.UtcNow)
                ConfigurationMain.Instance.dutyCountSinceReset.Clear();

            if (ConfigurationMain.Instance.dutyCountSinceReset.TryAdd(Player.CID, 0))
            {
                ConfigurationMain.Instance.dutyCountResetDate = TimeHelper.GetNextDateTimeForHour(8);
                ADLogging.Debug($"[DutyCount] Added {Player.CID} and set date to {TimeHelper.GetNextDateTimeForHour(8)}");
            }

            ConfigurationMain.Instance.dutyCountSinceReset[Player.CID]++;
        }
    }

    private void DutyState_DutyWiped(IDutyStateEventArgs       args) => this.dutyState = DutyState.DutyWiped;
    private void DutyState_DutyRecommenced(IDutyStateEventArgs args) => this.dutyState = DutyState.DutyRecommenced;
    private void DutyState_DutyCompleted(IDutyStateEventArgs args)
    {
        ADLogging.Warning("Duty Done");
        this.dutyState = DutyState.DutyComplete;
        if(this.States is not (PluginState.None or PluginState.Paused))
        {
            TimeSpan timeSpan = DateTime.UtcNow.Subtract(this.lastDutyStart);

            ConfigurationMain.StatData stats = ConfigurationMain.Instance.stats;

            stats.dutyRecords.Add(new DutyDataRecord(DateTime.UtcNow, timeSpan, Player.Territory.RowId, Player.CID, InventoryHelper.CurrentItemLevel, Player.Job, DeathHelper.deathCount));
            stats.dungeonsRun++;
            ConfigurationProfileV2.Save();
            StatsTab.refilter = true;
        }

        this.CheckFinishing();
    }

    internal void ExitDuty() => this.actions.ExitDuty(new PathAction());

    internal void LoadPath()
    {
        try
        {
            if (this.CurrentTerritoryContent == null || (this.CurrentTerritoryContent != null && this.CurrentTerritoryContent.TerritoryType != Svc.ClientState.TerritoryType))
            {
                if (ContentHelper.DictionaryContent.TryGetValue(Svc.ClientState.TerritoryType, out Content? content))
                {
                    this.CurrentTerritoryContent = content;
                }
                else
                {
                    this.Actions.Clear();
                    this.pathFile = "";
                    return;
                }
            }

            if (!MultiboxUtility.Config.MultiBox || !MultiboxUtility.Config.SynchronizePath || MultiboxUtility.Config.Host)
            {
                this.Actions.Clear();
                if (!ContentPathsManager.DictionaryPaths.TryGetValue(Svc.ClientState.TerritoryType, out ContentPathsManager.ContentPathContainer? container))
                {
                    this.pathFile = $"{this.pathsDirectory.FullName}{Path.DirectorySeparatorChar}({Svc.ClientState.TerritoryType}) {this.CurrentTerritoryContent?.EnglishName?.Replace(":", "")}.json";
                    return;
                }

                if (this.States.HasFlag(PluginState.Looping) && Configuration.Meta.AutoDutyModeEnum == AutoDutyMode.Playlist)
                {
                    string? s = this.PlaylistCurrentEntry?.Path ?? null;
                    if (s != null)
                        this.currentPath = container.Paths.IndexOf(dp => dp.FileName.Equals(s, StringComparison.InvariantCultureIgnoreCase));
                }

                ContentPathsManager.DutyPath? path = this.currentPath < 0 ?
                                                         container.SelectPath(out this.currentPath) :
                                                         container.Paths[this.currentPath > -1 ? this.currentPath : 0];

                this.pathFile = path?.FilePath ?? "";
                if (path?.Actions != null)
                {
                    this.Actions = [..path.Actions];

                    // 龙巢神殿一王后的陡坡未连入导航网格，仅在这段已知过渡中使用直线移动。
                    if (container.ID == 1065)
                    {
                        Vector3 landing = new(216.35f, 10.59f, -158.95f);
                        int descentIndex = this.Actions.FindIndex(a => a.Position == landing && a.Name is "MoveTo" or "StopForCombat");
                        if (descentIndex >= 0 &&
                            !this.Actions.Any(a => a.Position == landing && a.Name == "MoveTo" &&
                                                   a.Arguments.Count > 0 && bool.TryParse(a.Arguments[0], out bool useMesh) && !useMesh))
                        {
                            this.Actions.InsertRange(descentIndex,
                            [
                                new PathAction { Name = "MoveTo", Position = new Vector3(279.75f, 92f, -173f) },
                                new PathAction { Name = "MoveTo", Position = landing, Arguments = ["false"] }
                            ]);
                        }
                    }
                }

                if(MultiboxUtility.Config.MultiBox && MultiboxUtility.Config.SynchronizePath && MultiboxUtility.Config.Host)
                    MultiboxUtility.Server.SendPath();
            }

            //ADLogging.Info($"Loading Path: {CurrentPath} {ListBoxPOSText.Count}");
        }
        catch (Exception e)
        {
            ADLogging.Error(e.ToString());
            //throw;
        }
    }

    private void TrustLeveling()
    {
        if (this.TrustLevelingEnabled && TrustHelper.Members.Any(tm => tm.Value.Level < tm.Value.LevelCap))
        {
            this.taskManager.Enqueue(() => ADLogging.Debug($"Trust Leveling Enabled"),                     "TrustLeveling-Debug");
            this.taskManager.Enqueue(() => TrustHelper.ClearCachedLevels(this.CurrentTerritoryContent!), "TrustLeveling-ClearCachedLevels");
            this.taskManager.Enqueue(() => TrustHelper.GetLevels(this.CurrentTerritoryContent),          "TrustLeveling-GetLevels");
            this.taskManager.EnqueueDelay(50);
            this.taskManager.Enqueue(() => TrustHelper.State != ActionState.Running, "TrustLeveling-RecheckingTrustLevels");
        }
    }

    private void ClientState_TerritoryChanged(uint t)
    {
        if (MultiboxUtility.Config.MultiBox)
        {
            bool isDuty = ContentHelper.DictionaryContent.ContainsKey(t);
            if (!MultiboxUtility.Config.Host)
            {
                if (isDuty)
                {
                    this.Run(t, 1);
                }
            } else
            {
                if(!isDuty)
                    MultiboxUtility.Server.ExitDuty();
            }
        }

        if (this.Stage is Stage.Stopped or Stage.Paused)
            return;

        ADLogging.Debug($"ClientState_TerritoryChanged: t={t}");

        this.currentTerritoryType = t;
        this.mainListClicked      = false;

        this.DutyData = null;

        if (t == 0)
            return;

        this.currentPath = -1;

        this.LoadPath();

        if (!this.States.HasFlag(PluginState.Looping) || GCTurninHelper.State == ActionState.Running || RepairHelper.State == ActionState.Running || GotoHelper.State == ActionState.Running || GotoInnHelper.State == ActionState.Running || GotoBarracksHelper.State == ActionState.Running || GotoHousingHelper.State == ActionState.Running || this.CurrentTerritoryContent == null)
        {
            ADLogging.Debug("We Changed Territories but are doing after loop actions or not running at all or in a Territory not supported by AutoDuty");
            return;
        }

        if (Configuration is { Overlay: { Show: true, HideWhenStopped: true }} && !this.States.HasFlag(PluginState.Looping))
        {
            this.Overlay.IsOpen = false;
            this.MainWindow.IsOpen = true;
        }

        this.action = "";

        if (t != this.CurrentTerritoryContent.TerritoryType)
        {
            if (this.currentLoop < Configuration.Meta.LoopTimes || Configuration.Meta.AutoDutyModeEnum == AutoDutyMode.Playlist)
            {
                this.taskManager.Abort();
                this.taskManager.Enqueue(() => ADLogging.Debug($"Loop {this.currentLoop} of {Configuration.Meta.LoopTimes}"), "Loop-Debug");
                this.taskManager.Enqueue(() => { this.Stage  =  Stage.Looping; },                                           "Loop-SetStage=99");
                this.taskManager.Enqueue(() => { this.States &= ~PluginState.Navigating; },                                 "Loop-RemoveNavigationState");
                this.taskManager.Enqueue(() => PlayerHelper.IsReady,                                                        "Loop-WaitPlayerReady", new TaskManagerConfiguration(int.MaxValue));

                this.TrustLeveling();

                this.taskManager.Enqueue(() =>
                                         {
                                             if (Configuration.Loop.Termination.ShouldStop)
                                             {
                                                 this.taskManager.Enqueue(() => ADLogging.Info($"Loop Stop Condition Encountered, Stopping Loop"));
                                                 this.LoopTasks(false, Configuration is { Loop.Between: { Enabled: true, ExecuteLastLoop: true }});
                                             }
                                             else
                                             {
                                                 this.LoopTasks(between: Configuration.Loop.Between.Enabled);
                                             }
                                         }, "Loop-CheckStopLoop");

            }
            else
            {
                this.taskManager.Enqueue(() => ADLogging.Debug($"Loops Done"), "Loop-Debug");
                this.taskManager.Enqueue(() => { this.States &= ~PluginState.Navigating; }, "Loop-RemoveNavigationState");
                this.taskManager.Enqueue(() => PlayerHelper.IsReady, "Loop-WaitPlayerReady", new TaskManagerConfiguration(timeLimitMS: int.MaxValue));
                this.taskManager.Enqueue(() => ADLogging.Debug($"Loop {this.currentLoop} == {Configuration.Meta.LoopTimes} we are done Looping, Invoking Loop Actions"), "Loop-Debug");
                this.taskManager.Enqueue(() => this.LoopTasks(false, Configuration is { Loop.Between: { Enabled: true, ExecuteLastLoop: true }}), "Loop-LoopCompleteActions");
            }
        }
    }

    private unsafe void Condition_ConditionChange(ConditionFlag flag, bool value)
    {
        if (this.Stage == Stage.Stopped)
            return;

        if (flag == ConditionFlag.Unconscious)
        {
            switch (value)
            {
                case true when this.Stage != Stage.Dead || DeathHelper.DeathState != PlayerLifeState.Dead:
                    ADLogging.Debug($"We Died, Setting Stage to Dead");
                    DeathHelper.DeathState = PlayerLifeState.Dead;
                    this.Stage             = Stage.Dead;
                    break;
                case false when this.Stage != Stage.Revived || DeathHelper.DeathState != PlayerLifeState.Revived:
                    ADLogging.Debug($"We Revived, Setting Stage to Revived");
                    this.Stage             = Stage.Revived;
                    DeathHelper.DeathState = PlayerLifeState.Revived;
                    break;
            }

            return;
        }
        //ADLogging.Debug($"{flag} : {value}");
        if (this.Stage is not (Stage.Dead or Stage.Revived or Stage.Action or Stage.Paused or Stage.Condition) && !this.recentlyWatchedCutscene && !Conditions.Instance()->WatchingCutscene &&
            (flag is not (ConditionFlag.WatchingCutscene or ConditionFlag.WatchingCutscene78 or ConditionFlag.OccupiedInCutSceneEvent) and (ConditionFlag.BetweenAreas or ConditionFlag.BetweenAreas51 or ConditionFlag.Jumping61) ||
             (flag is ConditionFlag.SufferingStatusAffliction63 && PlayerHelper.HasStatus(1268))) &&
            value && this.States.HasFlag(PluginState.Navigating))
        {
            // 上游在 Jumping61（CONDITION_GIMMICK_JUMP，喷泉/跳台）也会推进路线；紫水宫路线正是
            // MoveTo(喷泉底) → WaitFor IsReady ×2 → MoveTo(上层)，没有这次推进，人已经被喷到上层，
            // 还会一直往下面的喷泉点走。CN 分支之前把这里改成只认 BetweenAreas，会复现这个问题。
            // 用 Stage.Condition 的防重入保证同一次喷泉/转场只推进一次。
            this.indexer++;
            ADLogging.Info($"Condition_ConditionChange: flag={flag}, index={this.indexer}");
            VNavmesh_IPCSubscriber.Path_Stop();
            this.Stage = Stage.Condition;
        }
        if (Conditions.Instance()->WatchingCutscene || flag is ConditionFlag.WatchingCutscene or ConditionFlag.WatchingCutscene78 or ConditionFlag.OccupiedInCutSceneEvent)
        {
            this.recentlyWatchedCutscene = true;
            SchedulerHelper.ScheduleAction("RecentlyWatchedCutsceneTimer", () => this.recentlyWatchedCutscene = false, 5000);
        }
    }

    private unsafe void ActionInvoke()
    {
        if (this.pathAction == null)
            return;

        if (!this.taskManager.IsBusy && !this.pathAction.Name.IsNullOrEmpty())
        {
            this.actions.InvokeAction(this.pathAction);
            this.pathAction = new PathAction();
        }
    }

    private void GetJobAndLevelingCheck()
    {
        Job curJob = Player.Job;
        if (curJob != this.jobLastKnown)
            if (this.LevelingEnabled)
            {
                ADLogging.Info($"{(Configuration.Meta.DutyModeEnum == DutyMode.Support || Configuration.Meta.DutyModeEnum == DutyMode.Trust) && (Configuration.Meta.DutyModeEnum == DutyMode.Support || this.SupportLevelingEnabled) && (Configuration.Meta.DutyModeEnum != DutyMode.Trust || this.TrustLevelingEnabled)} ({Configuration.Meta.DutyModeEnum == DutyMode.Support} || {Configuration.Meta.DutyModeEnum == DutyMode.Trust}) && ({Configuration.Meta.DutyModeEnum == DutyMode.Support} || {this.SupportLevelingEnabled}) && ({Configuration.Meta.DutyModeEnum != DutyMode.Trust} || {this.TrustLevelingEnabled})");
                Content? duty = LevelingHelper.SelectHighestLevelingRelevantDuty(this.LevelingModeEnum);
                if (duty != null)
                {
                    Plugin.CurrentTerritoryContent = duty;
                    this.mainListClicked           = true;
                    ContentPathsManager.DictionaryPaths[Plugin.CurrentTerritoryContent.TerritoryType].SelectPath(out this.currentPath);
                }
                else
                {
                    Plugin.CurrentTerritoryContent = null;
                    this.currentPath               = -1;
                }
            }

        this.jobLastKnown = curJob;
    }

    private void CheckRetainerWindow()
    {
        if (AutoRetainerHelper.State == ActionState.Running || AutoRetainer_IPCSubscriber.IsBusy() || this.Stage == Stage.Paused)
            return;

        if (Svc.Condition[ConditionFlag.OccupiedSummoningBell])
            AutoRetainerHelper.Instance.CloseAddons();
    }

    private void InteractablesCheck()
    {
        if (this.Interactables.Count == 0) return;

        IEnumerable<IGameObject> list = Svc.Objects.Where(x => this.Interactables.Contains(x.BaseId));

        if (!list.Any()) return;

        int index = this.Actions.Select((value, index) => (Value: value, Index: index))
                        .First(x => this.Interactables.Contains(x.Value.Arguments.Any(y => y.Any(z => z == ' ')) ? uint.Parse(x.Value.Arguments[0].Split(" ")[0]) : uint.Parse(x.Value.Arguments[0]))).Index;

        if (index > this.indexer)
        {
            this.indexer = index;
            this.Stage      = Stage.Reading_Path;
        }
    }

    private void PreStageChecks()
    {
        this.CheckRetainerWindow();

        this.InteractablesCheck();

        if (EzThrottler.Throttle("OverrideAFK") && this.States.HasFlag(PluginState.Navigating) && PlayerHelper.IsValid)
            this.overrideAfk.ResetTimers();

        if (!Player.Available)
            return;

        if (!InDungeon && this.CurrentTerritoryContent != null)
            this.GetJobAndLevelingCheck();

        if (!PlayerHelper.IsValid || !BossMod_IPCSubscriber.IsEnabled || !VNavmesh_IPCSubscriber.IsEnabled)
            return;

        if (!RSR_IPCSubscriber.IsEnabled && !BossMod_IPCSubscriber.IsEnabled && !Configuration.DutyConfig.UsingAlternativeRotationPlugin)
            return;

        if (this.currentTerritoryType == 0 && Svc.ClientState.TerritoryType != 0 && InDungeon) this.ClientState_TerritoryChanged(Svc.ClientState.TerritoryType);

        if (this.States.HasFlag(PluginState.Navigating) && Configuration.DutyConfig.LootTreasure && (!Configuration.DutyConfig.LootBossTreasureOnly || (this.pathAction?.Name == "Boss" && this.Stage == Stage.Action)) &&
            (this.treasureCofferGameObject = ObjectHelper.GetObjectsByObjectKind(ObjectKind.Treasure)?.FirstOrDefault(x =>
                                                                                                                      {
                                                                                                                          unsafe
                                                                                                                          {
                                                                                                                              return !((Treasure*)x.Struct())->Flags.HasFlag(Treasure.TreasureFlags.Opened) &&
                                                                                                                                     ObjectHelper.GetDistanceToPlayer(x) < 2;
                                                                                                                          }
                                                                                                                      })) != null)
        {
            BossMod_IPCSubscriber.SetRange(30f);
            ObjectHelper.InteractWithObject(this.treasureCofferGameObject, false);
        }

        if (this.indexer >= this.Actions.Count && this.Actions.Count > 0 && this.States.HasFlag(PluginState.Navigating))
            this.DoneNavigating();

        if (this.Stage > Stage.Condition && !this.States.HasFlag(PluginState.Other))
            this.action = this.Stage.ToCustomString();
    }

    public void Framework_Update(IFramework framework)
    {
        if (this.Stage == Stage.Stopped)
            return;

        this.PreStageChecks();

        if (this.Stage == Stage.Stopped)
            return;

        this.DutyData?.FrameworkUpdate(framework);

        this.crucibleManager.Update();

        if (this.Stage is Stage.Moving or Stage.Action && this.pathAction.ConditionsWhile.Count != 0 && EzThrottler.Throttle("ConditionsWhile" + this.indexer, 100) && !this.pathAction.ConditionsWhile.All(c => c.IsFulfilled()))
        {
            if (VNavmesh_IPCSubscriber.Path_IsRunning)
                VNavmesh_IPCSubscriber.Path_Stop();

            this.taskManager.Abort();

            this.Stage = Stage.Reading_Path;
            this.indexer++;
            return;
        }

        switch (this.Stage)
        {
            case Stage.Reading_Path:
                this.StageReadingPath();
                break;
            case Stage.Moving:
                this.StageMoving();
                break;
            case Stage.Action:
                this.StageAction();
                break;
            case Stage.Waiting_For_Combat:
                this.StageWaitingForCombat();
                break;
            case Stage.Stopped:
            case Stage.Looping:
            case Stage.Condition:
            case Stage.Paused:
            case Stage.Dead:
            case Stage.Revived:
            case Stage.Interactable:
            case Stage.Idle:
            default:
                break;
        }
    }

    public class DutyDataTemporary : IDisposable
    {
        public event IFramework.OnUpdateDelegate FrameworkUpdateInDuty = _ => { };

        public bool StayCloseToTank
        {
            get;
            set
            {
                BossMod_IPCSubscriber.StayCloseToTank(value);
                field = value;
            }
        } = true;

        public bool          StopForCombat { get; set; } = true;
        public IBattleChara? bossObject;

        public void FrameworkUpdate(IFramework framework) =>
            this.FrameworkUpdateInDuty(framework);

        public void Dispose()
        {
            this.FrameworkUpdateInDuty = _ => { };
            GC.SuppressFinalize(this);
        }
    }

    private void StopAndResetAll()
    {
        ConfigOverrideHelper.Pop();

        if (this.currentlyActivePluginConfig != null)
        {
            ConfigurationMain.Instance.ActivatePluginProfile(this.currentlyActivePluginConfig, false);
            this.currentlyActivePluginConfig = null;
        }

        if (this.bareModeSettingsActive != SettingsActive.None)
        {
            Configuration.Loop.Pre.Enabled     = this.bareModeSettingsActive.HasFlag(SettingsActive.PreLoop_Enabled);
            Configuration.Loop.Between.Enabled = this.bareModeSettingsActive.HasFlag(SettingsActive.BetweenLoop_Enabled);
            Configuration.Loop.Termination.Enabled = this.bareModeSettingsActive.HasFlag(SettingsActive.TerminationActions_Enabled);
            this.bareModeSettingsActive                   = SettingsActive.None;
        }

        this.States = PluginState.None;

        if (this.taskManager != null)
        {
            this.taskManager.StepMode = false;
            this.taskManager.Abort();
        }

        this.mainListClicked = false;

        this.DutyData = null;

        if (!InDungeon)
            this.currentLoop = 0;
        if (Configuration.DutyConfig.AutoManageBossModAISettings)
            BossMod_IPCSubscriber.DisablePresets();

        this.actions?.Rotation(true, false);

        this.SetGeneralSettings(true);
        if (Configuration.DutyConfig is { AutoManageRotationPluginState: true, UsingAlternativeRotationPlugin: false })
            this.SetRotationPluginSettings(false);
        if (this.indexer > 0 && !this.mainListClicked)
            this.indexer = -1;
        if (Configuration.Overlay is { Show: true, HideWhenStopped: true })
            this.Overlay.IsOpen = false;
        if (VNavmesh_IPCSubscriber.IsEnabled && VNavmesh_IPCSubscriber.Path_GetTolerance > 0.25F)
            VNavmesh_IPCSubscriber.Path_SetTolerance(0.25f);
        FollowHelper.SetFollow(null);

        if (VNavmesh_IPCSubscriber.IsEnabled && VNavmesh_IPCSubscriber.Path_IsRunning)
            VNavmesh_IPCSubscriber.Path_Stop();

        if (MapHelper.State == ActionState.Running)
            MapHelper.StopMoveToMapMarker();

        if (DeathHelper.DeathState == PlayerLifeState.Revived)
            DeathHelper.Stop();

        foreach (IActiveHelper helper in ActiveHelper.activeHelpers)
            helper.StopIfRunning();

        Wrath_IPCSubscriber.Release();
        this.action = "";
    }

    public void Dispose()
    {
        GitHubHelper.Dispose();
        this.StopAndResetAll();
        MultiboxUtility.Config?.MultiBox =  false;
        Svc.Framework.Update             -= this.Framework_Update;
        Svc.Framework.Update             -= SchedulerHelper.ScheduleInvoker;
        InstanceContentCrucible.Dispose();
        FileHelper.FILESYSTEM_WATCHER?.Dispose();
        FileHelper.fileWatcher?.Dispose();
        this.windowSystem?.RemoveAllWindows();
        ECommonsMain.Dispose();
        this.MainWindow?.Dispose();
        this.overrideCamera?.Dispose();
        Svc.ClientState.TerritoryChanged -= this.ClientState_TerritoryChanged;
        Svc.Condition.ConditionChange    -= this.Condition_ConditionChange;
        PctService.Dispose();
        PluginInterface.UiBuilder.Draw   -= this.UiBuilderOnDraw;
        Svc.Commands.RemoveHandler(CommandName);
    }

    private void DrawUI() => this.windowSystem.Draw();

    public void OpenConfigUI()
    {
        if (this.MainWindow != null)
        {
            this.MainWindow.IsOpen = true;
            MainWindow.OpenTab("Config");
        }
    }

    public void OpenMainUI() =>
        this.MainWindow?.IsOpen = true;
}
