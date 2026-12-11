using AutoDuty.Helpers;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using ECommons.DalamudServices;
using ECommons.ImGuiMethods;

namespace AutoDuty.Windows;

using Configurations;
using Data;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;
using Multibox;
using NightmareUI.Censoring;
using System;
using System.Linq;
using Achievement = Lumina.Excel.Sheets.Achievement;
using Vector2 = FFXIVClientStructs.FFXIV.Common.Math.Vector2;

public static partial class ConfigTab
{
    private static void DrawMultiboxSettings()
    {
        ImGui.Spacing();
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));

        ImGui.SetItemAllowOverlap();
        if (ImGui.Selectable(Loc.Get("ConfigTab.Multiboxing.Header"), MultiboxHeaderSelected, ImGuiSelectableFlags.DontClosePopups))
            MultiboxHeaderSelected = !MultiboxHeaderSelected;

        ImGui.PopStyleVar();
        if (ImGui.IsItemHovered())
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

        if (MultiboxHeaderSelected)
        {
            ImGui.TextColored(GradientColor.Get(ImGuiHelper.ExperimentalColor, ImGuiHelper.ExperimentalColor2, 500), Loc.Get("ConfigTab.Multiboxing.ExperimentalWarning"));

            ImGuiEx.TextWrapped(Loc.Get("ConfigTab.Multiboxing.Step1"));
            ImGuiEx.TextWrapped(Loc.Get("ConfigTab.Multiboxing.Step2"));
            ImGuiEx.TextWrapped(Loc.Get("ConfigTab.Multiboxing.Step3"));
            ImGui.Separator();

            uint text     = ImGui.GetColorU32(ImGuiCol.Text);
            uint disabled = ImGui.GetColorU32(ImGuiCol.TextDisabled);

            TransportType transportType = MultiboxUtility.Config.TransportType;
            using (ImRaii.PushColor(ImGuiCol.Text, transportType == TransportType.NamedPipe ? text : disabled))
            {
                ImGui.TextWrapped(Loc.Get("ConfigTab.Multiboxing.NamedPipes"));
                ImGuiEx.TextWrapped(Loc.Get("ConfigTab.Multiboxing.Step4Pipes"));
                ImGuiEx.TextWrapped(Loc.Get("ConfigTab.Multiboxing.Step5Pipes"));
            }
            ImGui.Separator();
            using (ImRaii.PushColor(ImGuiCol.Text, transportType == TransportType.Tcp ? text : disabled))
            {
                ImGui.TextWrapped(Loc.Get("ConfigTab.Multiboxing.TCP"));
                ImGuiEx.TextWrapped(Loc.Get("ConfigTab.Multiboxing.Step4TCP"));
                ImGuiEx.TextWrapped(Loc.Get("ConfigTab.Multiboxing.Step5TCP"));
                if(OperatingSystem.IsWindows())
                    ImGui.TextWrapped(Loc.Get("ConfigTab.Multiboxing.UACWarning"));
            }

            ImGui.Separator();
            ImGuiEx.TextWrapped(Loc.Get("ConfigTab.Multiboxing.Step6"));
            ImGuiEx.TextWrapped(Loc.Get("ConfigTab.Multiboxing.Step7"));
            ImGuiEx.TextWrapped(Loc.Get("ConfigTab.Multiboxing.Step8"));

            bool multiBox = MultiboxUtility.Config.MultiBox;
            if (ImGui.Checkbox(Loc.Get("Runtime.UI.MultiBox") + "###MultiBox", ref multiBox))
            {
                MultiboxUtility.Config.MultiBox = multiBox;
                ConfigurationProfileV2.Save();
            }

            using(ImRaii.Disabled(MultiboxUtility.Config.MultiBox))
            {
                ImGui.Indent();
                if(ImGuiEx.EnumCombo(Loc.Get("ConfigTab.Multiboxing.TransportType"), ref transportType,
                                     Enum.GetValues<TransportType>().ToDictionary(value => value, value => Loc.DisplayText(value.ToString()))))
                {
                    MultiboxUtility.Config.TransportType = transportType;
                    ConfigurationProfileV2.Save();
                }

                ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Multiboxing.TransportTypeHelp"));

                switch (transportType)
                {
                    case TransportType.NamedPipe:
                    {
                        string pipeName = MultiboxUtility.Config.PipeName;
                        if(ImGui.InputText(Loc.Get("ConfigTab.Multiboxing.PipeName"), ref pipeName))
                        {
                            MultiboxUtility.Config.PipeName = pipeName;
                            ConfigurationProfileV2.Save();
                        }

                        ImGui.SameLine();
                        if (ImGui.Button($"{Loc.Get("ConfigTab.Multiboxing.Reset")}##MultiboxResetPipeName"))
                        {
                            MultiboxUtility.Config.PipeName = "AutoDutyPipe";
                               ConfigurationProfileV2.Save();
                        }

                        if (!MultiboxUtility.Config.Host)
                        {
                            string serverName = MultiboxUtility.Config.ServerName;
                            if (ImGui.InputText(Loc.Get("ConfigTab.Multiboxing.ServerName"), ref serverName))
                            {
                                MultiboxUtility.Config.ServerName = serverName;
                                ConfigurationProfileV2.Save();
                            }

                            ImGui.SameLine();
                            if (ImGui.Button($"{Loc.Get("ConfigTab.Multiboxing.Reset")}##MultiboxResetServerName"))
                            {
                                MultiboxUtility.Config.ServerName = ".";
                                ConfigurationProfileV2.Save();
                            }
                        }

                        break;
                    }
                    case TransportType.Tcp:
                    {
                        if (!MultiboxUtility.Config.Host)
                        {
                            string serverAddress = MultiboxUtility.Config.ServerAddress;
                            if (ImGui.InputText(Loc.Get("ConfigTab.Multiboxing.ServerAddress"), ref serverAddress))
                            {
                                MultiboxUtility.Config.ServerAddress = serverAddress;
                                ConfigurationProfileV2.Save();
                            }

                            ImGui.SameLine();
                            if (ImGui.Button($"{Loc.Get("ConfigTab.Multiboxing.Reset")}##MultiboxResetServerAddress"))
                            {
                                MultiboxUtility.Config.ServerAddress = "127.0.0.1";
                                ConfigurationProfileV2.Save();
                            }
                        }

                        int serverPort = MultiboxUtility.Config.ServerPort;
                        if (ImGui.InputInt(Loc.Get("ConfigTab.Multiboxing.ServerPort"), ref serverPort))
                        {
                            MultiboxUtility.Config.ServerPort = serverPort;
                            ConfigurationProfileV2.Save();
                        }

                        ImGui.SameLine();
                        if (ImGui.Button($"{Loc.Get("ConfigTab.Multiboxing.Reset")}##MultiboxResetServerPort"))
                        {
                            MultiboxUtility.Config.ServerPort = 1716;
                            ConfigurationProfileV2.Save();
                        }

                        break;
                    }
                    default:
                        throw new ArgumentOutOfRangeException();
                }

                bool host = MultiboxUtility.Config.Host;
                if (ImGui.Checkbox($"{Loc.Get("ConfigTab.Multiboxing.Host")}##MultiboxHost", ref host))
                {
                    MultiboxUtility.Config.Host = host;
                    ConfigurationProfileV2.Save();
                }

                ImGui.Unindent();
            }

            bool synchronizePath = MultiboxUtility.Config.SynchronizePath;
            if (ImGui.Checkbox($"{Loc.Get("ConfigTab.Multiboxing.SynchronizePaths")}##MultiboxSynchronizePaths", ref synchronizePath))
            {
                MultiboxUtility.Config.SynchronizePath = synchronizePath;
                ConfigurationProfileV2.Save();
            }

            ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Multiboxing.SynchronizePathsHelp"));

            if (MultiboxUtility.Config.MultiBox)
            {
                ImGui.Indent();
                ImGuiEx.Text(string.Format(Loc.Get("ConfigTab.Multiboxing.Blocking"), MultiboxUtility.stepBlock));

                if (MultiboxUtility.Config.Host)
                {
                    unsafe
                    {
                        ImGui.Separator();

                        if (ImGui.Checkbox(Loc.Get("ConfigTab.Multiboxing.ScrambleNames"), ref Censor.Config.Enabled))
                            ConfigurationProfileV2.Save();

                        ImGui.Columns(5);

                        ImGuiEx.Text(Loc.Get("ConfigTab.Multiboxing.Name"));
                        ImGui.NextColumn();
                        ImGuiEx.Text(Loc.Get("ConfigTab.Multiboxing.InParty"));
                        ImGui.NextColumn();
                        ImGuiEx.Text(Loc.Get("ConfigTab.Multiboxing.Job"));
                        ImGui.NextColumn();
                        ImGuiEx.Text(Loc.Get("ConfigTab.Multiboxing.BlockingStatus"));
                        ImGui.NextColumn();
                        ImGuiEx.Text(Loc.Get("ConfigTab.Multiboxing.LastHeard"));
                        ImGui.Separator();
                        ImGui.NextColumn();

                        InfoProxyPartyMember* partyMembers = InfoProxyPartyMember.Instance();

                        foreach ((int i, ulong _, string _, ushort _) in MultiboxUtility.Server.ConnectedClients)
                        {
                            MultiboxUtility.Server.ClientInfo? info = MultiboxUtility.Server.clients[i];

                            if(info != null)
                            {
                                ImGuiEx.Text(Censor.Character(info.CName));
                                ImGui.NextColumn();
                                bool inParty = PartyHelper.IsPartyMember(info.CID);
                                ImGuiEx.Text(inParty ? ImGuiHelper.StateGoodColor : ImGuiHelper.StateBadColor, inParty ? Loc.Get("ConfigTab.Multiboxing.InPartyYes") : Loc.Get("ConfigTab.Multiboxing.InPartyNo"));
                                ImGui.NextColumn();
                                if(partyMembers != null)
                                {
                                    InfoProxyCommonList.CharacterData* data = partyMembers->GetEntryByContentId(info.CID);
                                    if(data != null)
                                    {
                                        Job job = (Job) data->Job;
                                        ImGuiEx.Text(job.GetCombatRole() switch
                                        {
                                            CombatRole.Tank => ImGuiHelper.RoleTankColor,
                                            CombatRole.Healer => ImGuiHelper.RoleHealerColor,
                                            CombatRole.DPS => ImGuiHelper.RoleDPSColor,
                                            _ => ImGuiHelper.StateBadColor
                                        }, Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().GetRowOrDefault((uint)job)?.Name.ToString() ?? job.ToCustomString());
                                    }
                                }

                                ImGui.NextColumn();
                                ImGuiEx.Text(MultiboxUtility.Server.stepConfirms[i].ToString());
                                ImGui.NextColumn();
                                double totalSeconds = DateTime.Now.Subtract(MultiboxUtility.Server.keepAlives[i]).TotalSeconds;
                                ImGuiEx.Text(totalSeconds < 10 ? ImGuiHelper.StateGoodColor : ImGuiHelper.StateBadColor, Loc.Get("Runtime.UI.SecondsAgo", totalSeconds));
                                ImGui.NextColumn();
                            }
                            else
                            {
                                ImGui.Text(string.Format(Loc.Get("ConfigTab.Multiboxing.NoInfo"), i));
                                for (int j = 0; j < 5; j++)
                                    ImGui.NextColumn();
                            }
                        }
                        ImGui.Columns(1);

                        using(ImRaii.Disabled(!InDungeon))
                        {
                            if(ImGui.Button($"{Loc.Get("ConfigTab.Multiboxing.ResynchronizeStep")}##MultiboxSynchronizeStep"))
                            {
                                if (MultiboxUtility.stepBlock)
                                {
                                    Plugin.indexer--;
                                    MultiboxUtility.stepBlock = false;
                                }

                                MultiboxUtility.Server.SendStepStart();
                            }
                        }
                        ImGui.Separator();
                    }
                }

                ImGui.Unindent();
            }
        }

    }
}
