using AutoDuty.Logging;
using AutoDuty.Helpers;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using System.Numerics;

namespace AutoDuty;

using Configurations;
using Dalamud.Bindings.ImGui;
using Data;
using ECommons.Automation.NeoTaskManager;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using static Data.Classes;
using ClassJob = Lumina.Excel.Sheets.ClassJob;
using TaskManager = ECommons.Automation.NeoTaskManager.TaskManager;

public sealed partial class AutoDuty
{
    internal string GetCommandHelp() =>
        string.Join("\n", this.commands.Select(tuple => Loc.Get("Runtime.CommandHelp", string.Join(" / ", tuple.keywords), Loc.DisplayText(tuple.description))));

    internal void RefreshCommandHelp()
    {
        if (this.commandInfo != null)
            this.commandInfo.HelpMessage = this.GetCommandHelp();
    }

    /// <summary>把当前生效的练级清单写到日志页，方便对照 leveling.json 排查。</summary>
    private void PrintLevelingList()
    {
        ADLogging.ChatInfo(Loc.Get("Runtime.Commands.LevelingFile", LevelingListData.UserFilePath));

        static void Dump(string section, IEnumerable<uint> ids)
        {
            ADLogging.Info($"Leveling list [{section}]");

            foreach (uint id in ids)
            {
                Content? content = ContentHelper.DictionaryContent.GetValueOrDefault(id);
                ADLogging.Info(content == null
                                   ? $"  {id} -> (not in Content sheet)"
                                   : $"  {id} -> {content.Name} (Lv{content.ClassJobLevelRequired})");
            }
        }

        Dump("main",             LevelingHelper.levelingList);
        Dump("ifNoCutsceneSkip", LevelingListData.IfNoCutsceneSkip);
        Dump("experimental",     LevelingHelper.levelingListExperimental);

        ADLogging.ChatInfo(Loc.Get("Runtime.Commands.LevelingListed", LevelingHelper.levelingList.Count));
    }

    private unsafe void OnCommand(string command, string args)
    {
        Match        match   = RegexHelper.ArgumentParserRegex().Match(args.ToLower());
        List<string> matches = [];

        while (match.Success)
        {
            matches.Add(match.Groups[match.Groups[1].Length > 0 ? 1 : 0].Value);
            match = match.NextMatch();
        }

        string[] argsArray = matches.Count > 0 ? [..matches] : [string.Empty];
        string check = argsArray[0];

        ADLogging.Debug("command with: " + args);

        switch (argsArray[0])
        {
            case "":
                this.OpenMainUI();
                break;
            case "moveto":
                string[] argss = args.Replace("moveto ", "").Split("|");
                string[] vs    = argss[1].Split(", ");
                Vector3      v3    = new(float.Parse(vs[0]), float.Parse(vs[1]), float.Parse(vs[2]));

                GotoHelper.Invoke(Convert.ToUInt32(argss[0]), [v3], argss.Length > 2 ? float.Parse(argss[2]) : 0.25f, argss.Length > 3 ? float.Parse(argss[3]) : 0.25f);
                break;
            case "spew":
                IGameObject? spewObj = null;
                spewObj = argsArray.Length == 2 ?
                              ObjectHelper.GetObjectByDataId(uint.TryParse(argsArray[1], out uint dataId) ? dataId : 0) :
                              ObjectHelper.GetObjectByName(Svc.Targets.Target?.Name.TextValue ?? "");

                if (spewObj == null)
                    return;

                GameObject* gObj = spewObj.Struct();

                static void PrintInfo(Func<string> info)
                {
                    try
                    {
                        ADLogging.Info(info());
                    }
                    catch (Exception ex)
                    {
                        ADLogging.Info($": {ex}");
                    }
                }

                PrintInfo(() => $"Spewing Object Information for: {gObj->NameString}");
                PrintInfo(() => $"Spewing Object Information for: {gObj->GetName()}");
                //DrawObject: {gObj->DrawObject}\n
                //LayoutInstance: { gObj->LayoutInstance}\n
                //EventHandler: { gObj->EventHandler}\n
                //LuaActor: {gObj->LuaActor}\n
                PrintInfo(() => $"DefaultPosition: {gObj->DefaultPosition}");
                PrintInfo(() => $"DefaultRotation: {gObj->DefaultRotation}");
                PrintInfo(() => $"EventState: {gObj->EventState}");
                PrintInfo(() => $"EntityId {gObj->EntityId}");
                PrintInfo(() => $"LayoutId: {gObj->LayoutId}");
                PrintInfo(() => $"BaseId {gObj->BaseId}");
                PrintInfo(() => $"OwnerId: {gObj->OwnerId}");
                PrintInfo(() => $"ObjectIndex: {gObj->ObjectIndex}");
                PrintInfo(() => $"ObjectKind {gObj->ObjectKind}");
                PrintInfo(() => $"SubKind: {gObj->SubKind}");
                PrintInfo(() => $"Sex: {gObj->Sex}");
                PrintInfo(() => $"CurrentDistance (YalmDistanceFromPlayerX): {gObj->CurrentDistance}");
                PrintInfo(() => $"TargetStatus: {gObj->NextTargetStatus}");
                PrintInfo(() => $"NextDistance (YalmDistanceFromPlayerZ): {gObj->NextDistance}");
                PrintInfo(() => $"TargetableStatus: {gObj->TargetableStatus}");
                PrintInfo(() => $"Position: {gObj->Position}");
                PrintInfo(() => $"Rotation: {gObj->Rotation}");
                PrintInfo(() => $"Scale: {gObj->Scale}");
                PrintInfo(() => $"Height: {gObj->Height}");
                PrintInfo(() => $"VfxScale: {gObj->VfxScale}");
                PrintInfo(() => $"HitboxRadius: {gObj->HitboxRadius}");
                PrintInfo(() => $"DrawOffset: {gObj->DrawOffset}");
                PrintInfo(() => $"EventId: {gObj->EventId.Id}");
                PrintInfo(() => $"FateId: {gObj->FateId}");
                PrintInfo(() => $"NamePlateIconId: {gObj->NamePlateIconId}");
                PrintInfo(() => $"RenderFlags: {gObj->RenderFlags}");
                PrintInfo(() => $"GetGameObjectId().ObjectId: {gObj->GetGameObjectId().ObjectId}");
                PrintInfo(() => $"GetGameObjectId().Type: {gObj->GetGameObjectId().Type}");
                PrintInfo(() => $"GetObjectKind: {gObj->GetObjectKind()}");
                PrintInfo(() => $"GetIsTargetable: {gObj->GetIsTargetable()}");
                PrintInfo(() => $"GetName: {gObj->GetName()}");
                PrintInfo(() => $"GetRadius: {gObj->GetRadius()}");
                PrintInfo(() => $"GetHeight: {gObj->GetHeight()}");
                PrintInfo(() => $"GetDrawObject: {*gObj->GetDrawObject()}");
                PrintInfo(() => $"GetNameId: {gObj->GetNameId()}");
                PrintInfo(() => $"IsDead: {gObj->IsDead()}");
                PrintInfo(() => $"IsNotMounted: {gObj->IsNotMounted()}");
                PrintInfo(() => $"IsCharacter: {gObj->IsCharacter()}");
                PrintInfo(() => $"IsReadyToDraw: {gObj->IsReadyToDraw()}");
                break;
            default:
                (string[] keywords, string __, Action<string[]> action) cmd = this.commands.OrderBy(cmd => cmd.keywords.Min(key => ImGuiHelper.ComputeLevenshteinDistance(key, check))).First();
                ADLogging.Debug("Executing " + string.Join(", ", cmd.keywords));
                cmd.action(argsArray);
                break;
        }
    }

    private (string[] keywords, string description, Action<string[]> action)[] CreateCommands()
    {
        (string[] keywords, string description, Action<string[]> action)[] commands =
        [
            (["config", "cfg"], "opens config window / modifies config", argsArray =>
                                                                         {
                                                                             if (argsArray.Length < 2)
                                                                                 this.OpenConfigUI();
                                                                             else if (argsArray[1] == "list")
                                                                                 ConfigHelper.ListConfig();
                                                                             else
                                                                                 ConfigHelper.ModifyConfig(argsArray[1], argsArray[2..]);
                                                                         }),
            (["start"], "starts autoduty when in a Duty", _ => this.Run(Svc.ClientState.TerritoryType, 1)),
            (["stop"], "stops everything", _ => Plugin.Stage = Stage.Stopped),
            (["pause"], "pause route", _ => Plugin.Stage     = Stage.Paused),
            (["board"], "opens the Crucible board map", _ => this.CrucibleBoardWindow.Toggle()),
            (["resume"], "resume route", _ =>
                                         {
                                             if (Plugin.Stage == Stage.Paused)
                                             {
                                                 Plugin.taskManager.StepMode =  false;
                                                 Plugin.Stage                =  Plugin.previousStage;
                                                 Plugin.States               &= ~PluginState.Paused;
                                             }
                                         }),
            (["queue"], "queues duty", argsArray =>
                                       {
                                           QueueHelper.Invoke(ContentHelper.DictionaryContent
                                                                           .FirstOrDefault(x => x.Value.Name!.Equals(string.Join(" ", argsArray).Replace("queue ", string.Empty), StringComparison.InvariantCultureIgnoreCase)).Value ??
                                                              null,
                                                              Configuration.Meta.DutyModeEnum);
                                       }),
            (["level"], "leveling list: open / reload / list", argsArray =>
                                                              {
                                                                  string sub = argsArray.Length > 1 ? argsArray[1] : "list";

                                                                  switch (sub)
                                                                  {
                                                                      case "open":
                                                                          ECommons.GenericHelpers.ShellStart(LevelingListData.EnsureUserFile());
                                                                          ADLogging.ChatInfo(Loc.Get("Runtime.Commands.LevelingFile", LevelingListData.UserFilePath));
                                                                          break;
                                                                      case "reload":
                                                                      {
                                                                          (int Main, int IfNoCutsceneSkip, int Experimental) counts = LevelingListData.Reload();
                                                                          LevelingHelper.ResetLevelingDuties();
                                                                          ADLogging.ChatInfo(Loc.Get("Runtime.Commands.LevelingReloaded", counts.Main, counts.IfNoCutsceneSkip, counts.Experimental));
                                                                          break;
                                                                      }
                                                                      default:
                                                                          this.PrintLevelingList();
                                                                          break;
                                                                  }
                                                              }),
            (["overlay"], "opens overlay", argsArray =>
                                           {
                                               if (argsArray.Length == 1)
                                               {
                                                   Configuration.Overlay.Show = true;
                                                   this.Overlay.IsOpen       = true;

                                                   if (!Plugin.States.HasAnyFlag(PluginState.Looping, PluginState.Navigating))
                                                       Configuration.Overlay.HideWhenStopped = false;
                                               }
                                               else
                                               {
                                                   switch (argsArray[1].ToLower())
                                                   {
                                                       case "lock":
                                                           if (this.Overlay.Flags.HasFlag(ImGuiWindowFlags.NoMove))
                                                               this.Overlay.Flags -= ImGuiWindowFlags.NoMove;
                                                           else
                                                               this.Overlay.Flags |= ImGuiWindowFlags.NoMove;
                                                           break;
                                                       case "nobg":
                                                           if (this.Overlay.Flags.HasFlag(ImGuiWindowFlags.NoBackground))
                                                               this.Overlay.Flags -= ImGuiWindowFlags.NoBackground;
                                                           else
                                                               this.Overlay.Flags |= ImGuiWindowFlags.NoBackground;
                                                           break;
                                                   }
                                               }
                                           }),
            (["skipstep"], "skips the current step", _ =>
                                                     {
                                                         if (this.States.HasFlag(PluginState.Navigating))
                                                         {
                                                             this.indexer++;
                                                             this.Stage = Stage.Reading_Path;
                                                         }
                                                     }),
            (["movetoflag"], "moves to the flag map marker", _ => MapHelper.MoveToMapMarker()),
            (["ttfull"], "opens packs, registers cards and sells the rest", _ =>
                                                                            {
                                                                                this.taskManager.Enqueue(CofferHelper.Invoke);
                                                                                this.taskManager.Enqueue(() => CofferHelper.State == ActionState.None, new TaskManagerConfiguration(600_000));
                                                                                this.taskManager.Enqueue(TripleTriadCardUseHelper.Invoke);
                                                                                this.taskManager.EnqueueDelay(200);
                                                                                this.taskManager.Enqueue(() => TripleTriadCardUseHelper.State == ActionState.None, new TaskManagerConfiguration(600_000));
                                                                                this.taskManager.EnqueueDelay(200);
                                                                                this.taskManager.Enqueue(TripleTriadCardSellHelper.Invoke);
                                                                                this.taskManager.Enqueue(() => TripleTriadCardSellHelper.State == ActionState.None, new TaskManagerConfiguration(120_000));
                                                                            }),
            (["run"], "starts auto duty in territory type specified", argsArray =>
                                                                      {
                                                                          string failPreMessage = Loc.Get("Runtime.Commands.RunPrefix");

                                                                          string failPostMessageLev =
                                                                              Loc.Get("Runtime.Commands.RunUsageLevel");

                                                                          if (Plugin.LevelingEnabled)
                                                                          {
                                                                              if (argsArray.Length < 2)
                                                                              {
                                                                                  ADLogging.Info(Loc.Get("Runtime.Commands.RunCountLevel", failPreMessage, argsArray.Length - 1, failPostMessageLev));
                                                                                  return;
                                                                              }

                                                                              if (!int.TryParse(argsArray[1], out int loopTimesLev))
                                                                              {
                                                                                  ADLogging.Info(Loc.Get("Runtime.Commands.RunInteger", failPreMessage, argsArray[1], failPostMessageLev));
                                                                                  return;
                                                                              }

                                                                              this.Run(0, loopTimesLev);
                                                                              return;
                                                                          }

                                                                          string failPostMessage =
                                                                              Loc.Get("Runtime.Commands.RunUsage");

                                                                          if (argsArray.Length < 4)
                                                                          {
                                                                              ADLogging.Info(Loc.Get("Runtime.Commands.RunCount", failPreMessage, argsArray.Length - 1, failPostMessage));
                                                                              return;
                                                                          }

                                                                          if (!Enum.TryParse(argsArray[1], true, out DutyMode dutyMode))
                                                                          {
                                                                              ADLogging.Info(Loc.Get("Runtime.Commands.RunMode", failPreMessage, argsArray[1], failPostMessage));
                                                                              return;
                                                                          }

                                                                          if (!uint.TryParse(argsArray[2], out uint territoryType))
                                                                          {
                                                                              ADLogging.Info(Loc.Get("Runtime.Commands.RunTerritory", failPreMessage, argsArray[2], failPostMessage));
                                                                              return;
                                                                          }

                                                                          if (!int.TryParse(argsArray[3], out int loopTimes))
                                                                          {
                                                                              ADLogging.Info(Loc.Get("Runtime.Commands.RunLoops", failPreMessage, argsArray[3], failPostMessage));
                                                                              return;
                                                                          }

                                                                          if (!ContentHelper.DictionaryContent.TryGetValue(territoryType, out Content? content))
                                                                          {
                                                                              ADLogging.Info(Loc.Get("Runtime.Commands.RunUnknownDuty", failPreMessage, argsArray[2], failPostMessage));
                                                                              return;
                                                                          }

                                                                          if (!content.DutyModes.HasFlag(dutyMode))
                                                                          {
                                                                              Svc.Log
                                                                                 .Info(Loc.Get("Runtime.Commands.RunModeMismatch", failPreMessage, dutyMode, argsArray[2], failPostMessage));
                                                                              return;
                                                                          }

                                                                          if (!content.CanRun(mode: dutyMode))
                                                                          {
                                                                              string failReason = !UIState.IsInstanceContentCompleted(content.Id) ?
                                                                                                      Loc.Get("Runtime.Commands.RunLocked") :
                                                                                                      (!ContentPathsManager.DictionaryPaths.ContainsKey(content.TerritoryType) ?
                                                                                                           Loc.Get("Runtime.Commands.RunNoPath") :
                                                                                                           (PlayerHelper.GetCurrentLevelFromSheet() < content.ClassJobLevelRequired ?
                                                                                                                Loc.Get("Runtime.Commands.RunLevel", PlayerHelper.GetCurrentLevelFromSheet(), content.ClassJobLevelRequired) :
                                                                                                                (InventoryHelper.CurrentItemLevel < content.ItemLevelRequired ?
                                                                                                                     Loc.Get("Runtime.Commands.RunItemLevel", InventoryHelper.CurrentItemLevel, content.ItemLevelRequired) :
                                                                                                                     Loc.Get("Runtime.Commands.RunTrust"))));
                                                                              ADLogging.Info(Loc.Get("Runtime.Commands.RunFailed", content.Name, failReason, content.CanTrustRun()));
                                                                              return;
                                                                          }

                                                                          Configuration.Meta.DutyModeEnum = dutyMode;

                                                                          this.Run(territoryType, loopTimes, bareMode: argsArray.Length > 4 && bool.TryParse(argsArray[4], out bool parsedBool) && parsedBool);
                                                                      }),
            (["dataid"], "Logs and copies your target's dataid to clipboard", argsArray =>
                                                                              {
                                                                                  IGameObject? obj = null;
                                                                                  if (argsArray.Length == 2)
                                                                                      obj = Svc.Objects[int.TryParse(argsArray[1], out int index) ? index : -1] ?? null;
                                                                                  else
                                                                                      obj = ObjectHelper.GetObjectByName(Svc.Targets.Target?.Name.TextValue ?? "");

                                                                                  ADLogging.Info($"{obj?.BaseId}");
                                                                                  ImGui.SetClipboardText($"{obj?.BaseId}");
                                                                              }),
            (["leveling"], "Enables leveling mode (0 = disabled)", argsArray =>
                                                                   {
                                                                       if(argsArray.Length == 2)
                                                                           if(int.TryParse(argsArray[1], out int levelingMode))
                                                                           {
                                                                               this.LevelingModeEnum = (LevelingMode) levelingMode;
                                                                               return;
                                                                           }

                                                                       this.LevelingModeEnum = LevelingMode.None;
                                                                   }),
        ];
        commands = [.. commands.Concat(ActiveHelper.activeHelpers.Where(iah => iah.Commands != null).
                                                              Select<IActiveHelper, (string[], string, Action<string[]>)>(iah => (iah.Commands!, iah.CommandDescription!, iah.OnCommand)))];

        return commands;
    }
}
