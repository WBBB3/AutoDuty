using AutoDuty.Logging;
using AutoDuty.Helpers;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ImGuiMethods;

namespace AutoDuty.Windows;
using Configurations;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Data;
using global::AutoDuty.Managers;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using static Data.Classes;
using static System.Net.Mime.MediaTypeNames;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

internal static partial class MainTab
{
    private static void DrawCrucible(bool inDungeon)
    {
        ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible = Configuration.Meta.Crucible;

        ImGui.Separator();

        if (!inDungeon)
        {
            ImGuiEx.LineCentered(() => ImGuiEx.TextUnderlined(Loc.Get("MainTab.Crucible.Team")));

            foreach (CrucibleTeamMode mode in Enum.GetValues<CrucibleTeamMode>())
            {
                if (mode != CrucibleTeamMode.Recommended)
                    ImGui.SameLine();

                if (ImGui.RadioButton(Loc.Get($"MainTab.Crucible.Modes.{mode}"), crucible.TeamMode == mode) && crucible.TeamMode != mode)
                {
                    crucible.TeamMode = mode;
                    ConfigurationProfileV2.Save();
                }

                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(Loc.Get($"MainTab.Crucible.ModesHelp.{mode}"));
            }

            ImGui.SameLine();
            CrucibleDegree degree = crucible.Degree;
            ImGui.PushItemWidth(150f.Scale());
            if (ImGuiEx.EnumCombo("##CrucibleDegrees", ref degree, Enum.GetValues<CrucibleDegree>().ToDictionary(cd => cd, cd => Loc.Get("MainTab.Crucible.Degrees." + cd))))
            {
                crucible.Degree = degree;
                ConfigurationProfileV2.Save();
            }
            ImGui.PopItemWidth();

            switch (crucible.TeamMode)
            {

                case CrucibleTeamMode.Recommended:
                    ImGui.AlignTextToFramePadding();
                    ImGui.Text(Loc.Get("MainTab.Crucible.RecommendedTeamCap"));
                    ImGui.SameLine();
                    ImGui.PushItemWidth(100f.Scale());
                    int teamCap = crucible.RecommendedTeamCap;
                    if (ImGui.InputInt("##RecommendedTeamCap", ref teamCap, 1))
                    {
                        crucible.RecommendedTeamCap = teamCap;
                        ConfigurationProfileV2.Save();
                    }
                    ImGui.PopItemWidth();

                    if (crucible.RecommendedTeamCap != 15)
                    {
                        ImGui.SameLine();
                        if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.RecommendedTeamCapClear")))
                        {
                            crucible.RecommendedTeamCap = 15;
                            ConfigurationProfileV2.Save();
                        }
                    }

                    break;
                case CrucibleTeamMode.Leveling:
                {
                    foreach (CrucibleLevelingMode mode in Enum.GetValues<CrucibleLevelingMode>())
                    {
                        if (mode != CrucibleLevelingMode.Full)
                            ImGui.SameLine();

                        if (ImGui.RadioButton(Loc.Get($"MainTab.Crucible.LevelingModes.{mode}"), crucible.LevelingMode == mode) && crucible.LevelingMode != mode)
                        {
                            crucible.LevelingMode = mode;
                            ConfigurationProfileV2.Save();
                        }

                        if (ImGui.IsItemHovered())
                            ImGui.SetTooltip(Loc.Get($"MainTab.Crucible.LevelingModesHelp.{mode}"));
                    }

                    break;
                }
                case CrucibleTeamMode.Custom:
                default:
                    break;
            }

            List<uint>                                  team   = CrucibleTeam.For(crucible.TeamMode);
            IReadOnlyDictionary<uint, CrucibleFamiliar> cached = CrucibleTeam.Familiars;
            List<uint>                                  owned  = CrucibleTeam.Owned().ToList();

            if (ImGui.CollapsingHeader($"{Loc.Get("MainTab.Crucible.Familiars", team.Count, CrucibleTeam.TeamSize())}###CrucibleFamiliars"))
            {
                string classificationValueName = crucible.ClassificationLock > 0 ? CrucibleTeam.ClassificationSheetNames[crucible.ClassificationLock] : Loc.Get("MainTab.Crucible.NoClassificationLock");
                ImGui.PushItemWidth(80f.Scale());

                if (ImGui.BeginCombo("##CrucibleFamiliarClassificationSelection", classificationValueName, ImGuiComboFlags.HeightLargest))
                {
                    ImGui.SetItemAllowOverlap();
                    if (ImGui.Selectable("##CrucibleClassificationNoLock", crucible.ClassificationLock == 0))
                    {
                        crucible.ClassificationLock = 0;
                        ConfigurationProfileV2.Save();
                    }

                    ImGui.SameLine();

                    string classificationNoLock = Loc.Get("MainTab.Crucible.NoClassificationLock");
                    ImGui.TextColored(classificationNoLock.GetRandomColor(), classificationNoLock);

                    for (int i = 1; i < CrucibleTeam.ClassificationSheetNames.Length; i++)
                    {
                        ImGui.SetItemAllowOverlap();
                        if (ImGui.Selectable("##CrucibleClassification" + i, i == crucible.ClassificationLock) && i != crucible.ClassificationLock)
                        {
                            crucible.ClassificationLock = i;
                            ConfigurationProfileV2.Save();
                        }
                        ImGui.SameLine();

                        string classificationName = CrucibleTeam.ClassificationSheetNames[i];
                        ImGui.TextColored(classificationName.GetRandomColor(), classificationName);
                    }
                    ImGui.EndCombo();
                }

                ImGui.SameLine();
                ImGui.PopItemWidth();
                ImGui.SameLine();

                using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl || cached.Count == 0))
                    if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.ClearRanks")))
                        CrucibleTeam.ClearSaved();

                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    ImGui.SetTooltip(Loc.Get("MainTab.Crucible.ClearRanksHelp"));

                if (crucible is { TeamMode: CrucibleTeamMode.Custom, CustomTeam.Count: > 0 })
                {
                    ImGui.SameLine();
                    using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
                        if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.ClearCustoms")))
                        {
                            crucible.CustomTeam.Clear();
                            ConfigurationProfileV2.Save();
                        }
                }

                if (owned.Count == 0)
                    ImGuiEx.TextWrapped(Loc.Get("MainTab.Crucible.NoFamiliars"));
                else
                    DrawCrucibleFamiliarTable(crucible, team, cached, owned);
            }
            if (ImGui.CollapsingHeader(Loc.Get("MainTab.Crucible.TierList") + "###TierList"))
                DrawCrucibleFamiliarTierTable(crucible);
        }

        if (ImGui.CollapsingHeader($"{Loc.Get("MainTab.Crucible.Menus")}###CrucibleMenus"))
            DrawCrucibleMenuToggles();

        if(crucible.Shop)
            if (ImGui.CollapsingHeader($"{Loc.Get("MainTab.Crucible.ShopSettings")}###CrucibleShopSettings"))
                DrawCrucibleShopSettings(crucible);
    }

    private static readonly Vector4 CruciblePickedRow         = new(0.25f, 0.55f, 0.95f, 0.18f);
    private static readonly Vector4 CrucibleBlockedRow        = new(0.95f, 0.25f, 0.25f, 0.18f);
    private static readonly Vector4 CrucibleBlockHighlightRow = new(0.855f, 0.439f, 0.839f, 0.18f);
    private static readonly Vector4 CrucibleFaded             = new(1f, 1f, 1f, 0.45f);

    private static void DrawCrucibleFamiliarTable(ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible, List<uint> team, IReadOnlyDictionary<uint, CrucibleFamiliar> cached, List<uint> owned)
    {
        bool custom = crucible.TeamMode == CrucibleTeamMode.Custom;

        IEnumerable<uint> rows = crucible.TeamMode switch
        {
            CrucibleTeamMode.Leveling    => CrucibleTeam.Leveling(false),
            CrucibleTeamMode.Recommended => CrucibleTeam.Recommended(false),
            _ => owned.Where(x => crucible.ClassificationLock == 0 || CrucibleTeam.FamiliarSheetDatas[x].Classification == crucible.ClassificationLock)
        };

        float scale     = ImGuiHelpers.GlobalScale;
        float rowHeight = ImGui.GetFrameHeightWithSpacing();
        float height    = Math.Min(owned.Count + 1, 12) * rowHeight + 4 * scale;

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.Resizable | ImGuiTableFlags.PadOuterX;
        if (!ImGui.BeginTable("##CrucibleFamiliarTable", 7, flags, new Vector2(0, height)))
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("##pick",                                   ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
        ImGui.TableSetupColumn("No.",                                      ImGuiTableColumnFlags.WidthFixed, 28 * scale);
        ImGui.TableSetupColumn(Loc.Get("MainTab.Crucible.Familiar"),       ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(Loc.Get("MainTab.Crucible.Classification"), ImGuiTableColumnFlags.WidthFixed, 100 * scale);
        ImGui.TableSetupColumn(Loc.Get("MainTab.Crucible.Rank"),           ImGuiTableColumnFlags.WidthFixed, 36 * scale);
        ImGui.TableSetupColumn("EXP",                                      ImGuiTableColumnFlags.WidthFixed, 90 * scale);
        ImGui.TableSetupColumn("HP",                                       ImGuiTableColumnFlags.WidthFixed, 44 * scale);
        ImGui.TableHeadersRow();

        foreach (uint number in rows)
        {
            cached.TryGetValue(number, out CrucibleFamiliar? familiar);
            bool picked = team.Contains(number);

            ImGui.TableNextRow(ImGuiTableRowFlags.None, ImGui.GetFrameHeight());
            if (picked && !custom)
                ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.ColorConvertFloat4ToU32(CruciblePickedRow));

            ImGui.TableNextColumn();
            bool full = !picked && team.Count >= CrucibleTeam.TeamSize();
            using (ImRaii.Disabled(!custom || full))
                if (ImGui.Checkbox($"##CruciblePick{number}", ref picked))
                    CrucibleTeam.SetCustomPick(number, picked);
            if (custom && full && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(Loc.Get("MainTab.Crucible.CustomFull", CrucibleTeam.TeamSize()));

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            RightAligned(number.ToString(), CrucibleFaded);

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(CrucibleTeam.NameOf(number));
            if (ImGui.IsItemHovered())
                DrawCrucibleFamiliarTooltip(number, familiar);

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            if (!(familiar?.SheetData.ClassificationName.IsNullOrEmpty() ?? true))
                DrawCenteredCrucibleText(familiar.SheetData.ClassificationName, familiar.SheetData.ClassificationName.GetRandomColor());
            else
                DrawCenteredCrucibleText("—", CrucibleFaded);

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            if (familiar is { Rank: > 0 })
                DrawCenteredCrucibleText(familiar.Rank.ToString(), null);
            else
                DrawCenteredCrucibleText("—", CrucibleFaded);

            ImGui.TableNextColumn();
            float share = CrucibleUi.ExpShare(familiar?.Exp ?? "");
            if (familiar is { Exp.Length: > 0 })
            {
                ImGui.ProgressBar(share, new Vector2(-1, ImGui.GetFrameHeight()), familiar.Exp);
            }
            else
            {
                ImGui.AlignTextToFramePadding();
                DrawCenteredCrucibleText("—", CrucibleFaded);
            }

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            if (familiar is { Hp: > 0 })
                DrawCenteredCrucibleText(familiar.Hp.ToString(), null);
            else
                DrawCenteredCrucibleText("—", CrucibleFaded);
        }

        ImGui.EndTable();

        ImGui.TextColored(CrucibleFaded, Loc.Get(custom ? "MainTab.Crucible.TableLegendCustom" : "MainTab.Crucible.TableLegend"));

        static void RightAligned(string text, Vector4? color)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X));
            DrawCrucibleText(text, color);
        }

    }

    private static void DrawCrucibleFamiliarTierTable(ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible)
    {
        ImGui.Separator();
        BeastTierList active = BeastTierList.ActiveTierList;
        if (!active.IsCompleted)
        {
            active.Complete();
            ConfigurationProfileV2.Save();
        }

        ImGui.SetNextItemWidth(160f.Scale());
        if (ImGui.BeginCombo("##CrucibleBeastTierList", active.Name))
        {
            for (int i = 0; i < crucible.BeastTierLists.Count; i++)
            {
                ImGui.PushID(i);
                if (ImGui.Selectable(crucible.BeastTierLists[i].Name, i == crucible.BeastTierListIndex) && i != crucible.BeastTierListIndex)
                {
                    crucible.BeastTierListIndex = i;
                    ConfigurationProfileV2.Save();
                }
                ImGui.PopID();
            }
            ImGui.EndCombo();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.BeastTierListHelp"));

        ImGui.SameLine();
        ImGui.SetNextItemWidth(140f.Scale());
        string name = active.Name;
        if (ImGui.InputText("##CrucibleBeastTierListName", ref name, 64))
            active.Name = name;
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            active.Name = UniqueListName(crucible.BeastTierLists, active.Name.Trim().Length > 0 ? active.Name.Trim() : "Tier List", active);
            ConfigurationProfileV2.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.RenameBeastTierListHelp"));

        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.NewBeastTierList")))
            AddTierList(crucible, "Tier List", BeastTierList.beastTierListDefault);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.NewBeastTierListHelp"));

        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.CopyBeastTierList")))
            AddTierList(crucible, active.Name, active);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.CopyBeastTierListHelp"));

        ImGui.SameLine();
        using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl || crucible.BeastTierLists.Count <= 1))
            if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.DeleteBeastTierList")))
            {
                crucible.BeastTierLists.RemoveAt(crucible.BeastTierListIndex);
                crucible.BeastTierListIndex = Math.Max(0, crucible.BeastTierListIndex - 1);
                ConfigurationProfileV2.Save();
                return;
            }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.DeleteBeastTierListHelp"));

        if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.ExportBeastTierList")))
        {
            ImGui.SetClipboardText(JsonConvert.SerializeObject(active));
            Notify.Success(Loc.Get("MainTab.Crucible.ExportBeastTierListDone"));
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.ExportBeastTierListHelp"));

        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.ImportBeastTierList")))
            ImportBeastTierList(crucible);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.ImportBeastTierListHelp"));

        if (active.OrderChanged)
        {
            ImGui.SameLine();
            using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
                if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.ClearBeastTierOrder")))
                {
                    active.Clear();
                    active.Complete();
                    ConfigurationProfileV2.Save();
                }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(Loc.Get("MainTab.Crucible.ClearBeastTierOrderHelp"));
        }

        ImGui.TextColored(CrucibleFaded, Loc.Get("MainTab.Crucible.BeastTierOrderHelp"));

        CrucibleBeastTierTable(active);
    }

    private static ImGuiEx.RealtimeDragDrop<ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry>? _crucibleShopDragDrop;
    private static ImGuiEx.RealtimeDragDrop<BeastTierList.Entry>?                                      _crucibleBeastTierDragDrop;
    private static (ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry Row, int Position)?       CrucibleShopTyped;
    private static (BeastTierList.Entry Row, int Position)?                                            CrucibleBeastTierTyped;

    private static void DrawCrucibleShopSettings(ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible)
    {
        Toggle("RespectGearRequirements", crucible.RespectGearRequirements, v => crucible.RespectGearRequirements = v);
        ImGui.Separator();
        ConfigurationProfileV2.MetaConfig.CrucibleShopList active = CrucibleItemData.ActiveShopList;
        if (!active.Order.SequenceEqual(CrucibleItemData.ShopOrder))
            active.Order = CrucibleItemData.ShopOrder.ToList();

        ImGui.SetNextItemWidth(160f.Scale());
        if (ImGui.BeginCombo("##CrucibleShopList", active.Name))
        {
            for (int i = 0; i < crucible.ShopLists.Count; i++)
            {
                ImGui.PushID(i);
                if (ImGui.Selectable(crucible.ShopLists[i].Name, i == crucible.ShopListIndex) && i != crucible.ShopListIndex)
                {
                    crucible.ShopListIndex = i;
                    ConfigurationProfileV2.Save();
                }
                ImGui.PopID();
            }
            ImGui.EndCombo();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.ShopListHelp"));

        ImGui.SameLine();
        ImGui.SetNextItemWidth(140f.Scale());
        string name = active.Name;
        if (ImGui.InputText("##CrucibleShopListName", ref name, 64))
            active.Name = name;
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            active.Name = UniqueListName(crucible.ShopLists, active.Name.Trim().Length > 0 ? active.Name.Trim() : "Shop List", active);
            ConfigurationProfileV2.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.RenameShopListHelp"));

        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.NewShopList")))
            AddShopList(crucible, "Shop List", CrucibleItemData.ShopItems);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.NewShopListHelp"));

        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.CopyShopList")))
            AddShopList(crucible, active.Name, active.Order);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.CopyShopListHelp"));

        ImGui.SameLine();
        using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl || crucible.ShopLists.Count <= 1))
            if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.DeleteShopList")))
            {
                crucible.ShopLists.RemoveAt(crucible.ShopListIndex);
                crucible.ShopListIndex = Math.Max(0, crucible.ShopListIndex - 1);
                ConfigurationProfileV2.Save();
                return;
            }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.DeleteShopListHelp"));

        if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.ExportShopOrder")))
        {
            ImGui.SetClipboardText(JsonConvert.SerializeObject(active));
            Notify.Success(Loc.Get("MainTab.Crucible.ExportShopOrderDone"));
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.ExportShopOrderHelp"));

        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.ImportShopOrder")))
            ImportShopOrder(crucible);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("MainTab.Crucible.ImportShopOrderHelp"));

        if (active.OrderChanged)
        {
            ImGui.SameLine();
            using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
                if (ImGui.SmallButton(Loc.Get("MainTab.Crucible.ClearShopOrder")))
                {
                    active.Order = [];
                    active.CompleteList();
                    ConfigurationProfileV2.Save();
                }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(Loc.Get("MainTab.Crucible.ClearShopOrderHelp"));
        }

        ImGui.TextColored(CrucibleFaded, Loc.Get("MainTab.Crucible.ShopOrderHelp"));

        CrucibleShopOrderTable(active.Order);
        return;

        static void Toggle(string key, bool value, Action<bool> set)
        {
            if (ImGui.Checkbox(Loc.Get($"MainTab.Crucible.Toggles.{key}"), ref value))
            {
                set(value);
                ConfigurationProfileV2.Save();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Loc.Get($"MainTab.Crucible.TogglesHelp.{key}"));
        }
    }

    private static void AddShopList(ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible, string name, IEnumerable<uint> order) =>
        AddShopList(crucible, name, order.Select(id => (ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry)id));

    private static void AddShopList(ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible, string name, IEnumerable<ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry> order)
    {
        crucible.ShopLists.Add(new ConfigurationProfileV2.MetaConfig.CrucibleShopList
                               {
                                   Name  = UniqueListName(crucible.ShopLists, name, null),
                                   Order = order.ToList()
                               }.CompleteList());
        crucible.ShopListIndex = crucible.ShopLists.Count - 1;
        ConfigurationProfileV2.Save();
    }

    private static void AddTierList(ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible, string name, IEnumerable<uint> order) =>
        AddTierList(crucible, name, order.Select(id => (BeastTierList.Entry) id));

    private static void AddTierList(ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible, string name, IEnumerable<BeastTierList.Entry> order)
    {
        BeastTierList beastTierList = new() { Name  = UniqueListName(crucible.BeastTierLists, name, null), };
        beastTierList.AddRange(order);
        beastTierList.Complete();

        crucible.BeastTierLists.Add(beastTierList);
        crucible.BeastTierListIndex = crucible.BeastTierLists.Count - 1;
        ConfigurationProfileV2.Save();
    }

    private static void CrucibleBeastTierTable(BeastTierList order)
    {
        ImGuiEx.RealtimeDragDrop<BeastTierList.Entry> dragDrop = _crucibleBeastTierDragDrop ??= new ImGuiEx.RealtimeDragDrop<BeastTierList.Entry>("CrucibleBeastTierDragDrop", row => row.ID.ToString(), smallButton: false);

        using ImRaii.ChildDisposable child = ImRaii.Child("##Sidebar", new Vector2(0, ImGui.GetContentRegionAvail().Y - 100f.Scale()), true);
        if (!child.Success)
            return;

        BeastTierList.Entry[] before = order.ToArray();

        int moveFromIndex = -1;
        int moveToIndex = -1;

        dragDrop.Begin();

        using (ImRaii.TableDisposable orderTable = ImRaii.Table("Crucible Beast Tier Table", 8, ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg))
        {
            if (orderTable)
            {
                ImGui.TableSetupScrollFreeze(8, 1);
                ImGui.TableSetupColumn("##Reorder");
                ImGui.TableSetupColumn("#");
                ImGui.TableSetupColumn("No.", ImGuiTableColumnFlags.WidthFixed, 28f.Scale());
                string blockString = Loc.Get("MainTab.Crucible.BeastTierPickBlocked");
                ImGui.TableSetupColumn(blockString, ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize(blockString).X + 20f.Scale());
                blockString = Loc.Get("MainTab.Crucible.BeastTierFightBlocked");
                ImGui.TableSetupColumn(blockString, ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize(blockString).X + 20f.Scale());
                ImGui.TableSetupColumn(Loc.Get("MainTab.Crucible.Familiar"));
                ImGui.TableSetupColumn(Loc.Get("MainTab.Crucible.Classification"));
                ImGui.TableSetupColumn("##Spacer", ImGuiTableColumnFlags.WidthStretch);

                ImGui.TableNextRow(ImGuiTableRowFlags.Headers);

                int columnCount = ImGui.TableGetColumnCount();
                for (int column = 0; column < columnCount; column++)
                {
                    if (!ImGui.TableSetColumnIndex(column))
                        continue;

                    string name = ImGui.TableGetColumnName(column);

                    ImGui.PushID(column);

                    if (column is 3 or 4)
                    {
                        ImGui.TextUnformatted(name);
                        ImGui.SameLine(0, 0);
                        ImGuiComponents.HelpMarker(Loc.Get(column switch
                        {
                            3 => "MainTab.Crucible.BeastTierPickBlockedHelp",
                            4 => "MainTab.Crucible.BeastTierFightBlockedHelp"
                        }));
                    }
                    else
                    {
                        ImGui.TableHeader(name);
                    }

                    ImGui.PopID();
                }

                (bool pick, byte classification, bool value)? blockValue = null;

                for (int i = 0; i < order.Count; i++)
                {
                    ImGui.PushID(i);

                    BeastTierList.Entry       row      = order[i];
                    CrucibleFamiliarSheetData rowSheet = CrucibleTeam.FamiliarSheetDatas[row.ID];

                    ImGui.TableNextRow();
                    dragDrop.NextRow();

                    if (row.PickBlock)
                        ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.ColorConvertFloat4ToU32(CrucibleBlockedRow));
                    else if(row.BattleBlock)
                        ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.ColorConvertFloat4ToU32(CrucibleBlockHighlightRow));

                    dragDrop.SetRowColor(row.ID);

                    ImGui.TableSetColumnIndex(0);
                    dragDrop.DrawButtonDummy(row, order, i);

                    ImGui.TableNextColumn();
                    ImGui.SetNextItemWidth(40 * ImGuiHelpers.GlobalScale);
                    int position = CrucibleBeastTierTyped?.Row == row ? CrucibleBeastTierTyped.Value.Position : i + 1;
                    if (ImGui.InputInt("##Position", ref position, 0, 0))
                        CrucibleBeastTierTyped = (row, position);

                    if (ImGui.IsItemDeactivated())
                    {
                        if (CrucibleBeastTierTyped?.Row == row)
                        {
                            int typedPosition = Math.Clamp(CrucibleBeastTierTyped.Value.Position, 1, order.Count);

                            moveFromIndex = i;
                            moveToIndex = typedPosition - 1;
                            CrucibleBeastTierTyped = null;
                        }
                    }

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    DrawCenteredCrucibleText(row.ID.ToString(), CrucibleFaded);

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();

                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (ImGui.GetContentRegionAvail().X - 25f.Scale()) / 2));
                    bool blocked = row.PickBlock;
                    if (ImGui.Checkbox("###CrucibleTierPickBlock_" + row.ID, ref blocked))
                    {
                        if (ImGui.GetIO().KeyCtrl)
                        {
                            blockValue = (true, rowSheet.Classification, row.PickBlock);
                        }
                        else
                        {
                            row.PickBlock = blocked;
                            ConfigurationProfileV2.Save();
                        }
                    }

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();

                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (ImGui.GetContentRegionAvail().X - 25f.Scale()) / 2));

                    blocked = row.BattleBlock;
                    if (ImGui.Checkbox("###CrucibleTierBattleBlock_" + row.ID, ref blocked))
                    {
                        if (ImGui.GetIO().KeyCtrl)
                        {
                            blockValue = (false, rowSheet.Classification, row.BattleBlock);
                        }
                        else
                        {
                            row.BattleBlock = blocked;
                            ConfigurationProfileV2.Save();
                        }
                    }

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextUnformatted(rowSheet.Name);

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();

                    ImGui.TextColored(rowSheet.ClassificationName.GetRandomColor(), rowSheet.ClassificationName);
                    ImGui.PopID();
                }

                if (blockValue != null)
                    foreach (BeastTierList.Entry entry in order)
                        if (CrucibleTeam.FamiliarSheetDatas[entry.ID].Classification == blockValue.Value.classification && (blockValue.Value.pick ? entry.PickBlock : entry.BattleBlock) == blockValue.Value.value)
                            if(blockValue.Value.pick)
                                entry.PickBlock = !blockValue.Value.value;
                            else
                                entry.BattleBlock = !blockValue.Value.value;
            }
        }

        dragDrop.End();

        bool typedNewPosition = moveFromIndex >= 0 && moveFromIndex != moveToIndex;
        if (typedNewPosition)
        {
            BeastTierList.Entry movedItem = order[moveFromIndex];
            order.RemoveAt(moveFromIndex);
            order.Insert(moveToIndex, movedItem);
        }

        if (!order.SequenceEqual(before))
            ConfigurationProfileV2.Save();
        return;

    }

    private static string UniqueListName<T>(List<T> entries, string name, object? self) where T : class, ConfigurationProfileV2.MetaConfig.ICrucibleList
    {
        bool Taken(string candidate) =>
            entries.Any(l => l != self && l.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase));

        if (!Taken(name))
            return name;

        int n = 2;
        while (Taken($"{name} ({n})"))
            n++;
        return $"{name} ({n})";
    }

    private static void ImportShopOrder(ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible)
    {
        try
        {
            string text = (ImGui.GetClipboardText() ?? string.Empty).Trim();
            string name = "Imported";

            List<ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry> order;

            if (text.StartsWith('{') && JsonConvert.DeserializeObject<ConfigurationProfileV2.MetaConfig.CrucibleShopList>(text) is { } list)
            {
                if (list.Name.Trim().Length > 0)
                    name = list.Name.Trim();
                order = list.Order;
            }
            else
            {
                order = RegexHelper.NumberParserRegex().Matches(text).Select(m => uint.TryParse(m.Value, out uint row) ? row : 0).Where(x => x != 0).Select(id => (ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry) id).ToList();
            }

            List<ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry> valid = order.Where(x => CrucibleItemData.ShopItems.Contains(x.ID)).Distinct().ToList();
            if (valid.Count == 0)
            {
                Notify.Error(Loc.Get("MainTab.Crucible.ImportShopOrderFailed"));
                return;
            }

            AddShopList(crucible, name, valid);
            Notify.Success(Loc.Get("MainTab.Crucible.ImportShopOrderDone", crucible.ShopLists[crucible.ShopListIndex].Name));
        }
        catch (Exception ex)
        {
            ADLogging.Warning(ex, "[Crucible] Couldn't import the shop order from the clipboard");
            Notify.Error(Loc.Get("MainTab.Crucible.ImportShopOrderFailed"));
        }
    }

    private static void ImportBeastTierList(ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible)
    {
        try
        {
            string text = (ImGui.GetClipboardText() ?? string.Empty).Trim();
            string name = "Imported";

            BeastTierList order;

            if (text.StartsWith('{') && JsonConvert.DeserializeObject<BeastTierList>(text) is { } list)
            {
                if (list.Name.Trim().Length > 0)
                    name = UniqueListName(crucible.BeastTierLists, list.Name.Trim(), null);
                order = list;
            }
            else
            {
                order = new BeastTierList { Name = UniqueListName(crucible.BeastTierLists, name, null) };
                order.AddRange(RegexHelper.NumberParserRegex().Matches(text).Select(m => uint.TryParse(m.Value, out uint row) ? row : 0).Where(x => x != 0).Select(id => (BeastTierList.Entry)id));
            }

            List<BeastTierList.Entry> valid = order.Where(x => BeastTierList.beastTierListDefault.Contains(x.ID)).Distinct().ToList();
            if (valid.Count == 0)
            {
                Notify.Error(Loc.Get("MainTab.Crucible.ImportBeastTierListFailed"));
                return;
            }

            AddTierList(crucible, name, valid);
            Notify.Success(Loc.Get("MainTab.Crucible.ImportBeastTierListDone", crucible.BeastTierLists[crucible.BeastTierListIndex].Name));
        }
        catch (Exception ex)
        {
            ADLogging.Warning(ex, "[Crucible] Couldn't import the beast tier list from the clipboard");
            Notify.Error(Loc.Get("MainTab.Crucible.ImportBeastTierListFailed"));
        }
    }

    private static readonly Vector4 CrucibleShopGear        = ImGuiHelper.RoleTankColor;
    private static readonly Vector4 CrucibleShopItemHealing = ImGuiHelper.RoleHealerColor;
    private static readonly Vector4 CrucibleShopItemDamage  = ImGuiHelper.RoleDPSColor;
    private static readonly Vector4 CrucibleShopFeed        = ImGuiHelper.RoleAllRounderColor;

    private static void CrucibleShopOrderTable(List<ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry> order)
    {
        ImGuiEx.RealtimeDragDrop<ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry> dragDrop = _crucibleShopDragDrop ??= new ImGuiEx.RealtimeDragDrop<ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry>(
            "CrucibleShopDragDrop",
            row => row.ID.ToString(),
            smallButton: false
        );

        using ImRaii.ChildDisposable child = ImRaii.Child("##CrucibleShopSidebar", new Vector2(0, ImGui.GetContentRegionAvail().Y-100f.Scale()), true);
        if (!child.Success)
            return;

        ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry[] before = order.ToArray();

        int moveFromIndex = -1;
        int moveToIndex   = -1;

        dragDrop.Begin();

        using (ImRaii.TableDisposable orderTable = ImRaii.Table("Crucible Shop Order Table", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg))
        {
            if (orderTable)
            {
                ImGui.TableSetupScrollFreeze(6, 1);
                ImGui.TableSetupColumn("##Reorder");
                ImGui.TableSetupColumn("#");
                string blockString = Loc.Get("MainTab.Crucible.ShopItemBlocked");
                ImGui.TableSetupColumn(blockString, ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize(blockString).X + 20f.Scale());
                ImGui.TableSetupColumn(Loc.Get("MainTab.Crucible.ShopItem"));
                ImGui.TableSetupColumn(Loc.Get("MainTab.Crucible.ShopItemType"));
                ImGui.TableSetupColumn("##Spacer", ImGuiTableColumnFlags.WidthStretch);

                ImGui.TableNextRow(ImGuiTableRowFlags.Headers);

                int columnCount = ImGui.TableGetColumnCount();
                for (int column = 0; column < columnCount; column++)
                {
                    if (!ImGui.TableSetColumnIndex(column))
                        continue;

                    string name = ImGui.TableGetColumnName(column);

                    ImGui.PushID(column);

                    if (column == 2)
                    {
                        ImGui.TextUnformatted(name);
                        ImGui.SameLine(0, 0);
                        ImGuiComponents.HelpMarker(Loc.Get("MainTab.Crucible.ShopItemBlockedHelp"));
                    }
                    else
                    {
                        ImGui.TableHeader(name);
                    }

                    ImGui.PopID();
                }

                (CrucibleItemData.CrucibleItemCategory category, bool value)? blockValue = null;

                for (int i = 0; i < order.Count; i++)
                {
                    ImGui.PushID(i);

                    ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry row = order[i];

                    ImGui.TableNextRow();
                    dragDrop.NextRow();

                    if(row.Blocked)
                        ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.ColorConvertFloat4ToU32(CrucibleBlockedRow));

                    dragDrop.SetRowColor(row.ID);

                    ImGui.TableSetColumnIndex(0);
                    dragDrop.DrawButtonDummy(row, order, i);

                    ImGui.TableNextColumn();
                    ImGui.SetNextItemWidth(40 * ImGuiHelpers.GlobalScale);
                    int position = CrucibleShopTyped?.Row == row ? CrucibleShopTyped.Value.Position : i + 1;
                    if (ImGui.InputInt("##Position", ref position, 0, 0))
                        CrucibleShopTyped = (row, position);

                    if (ImGui.IsItemDeactivated())
                    {
                        if (CrucibleShopTyped?.Row == row)
                        {
                            int typedPosition = Math.Clamp(CrucibleShopTyped.Value.Position, 1, order.Count);

                            moveFromIndex = i;
                            moveToIndex   = typedPosition - 1;
                            CrucibleShopTyped = null;
                        }
                    }

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();

                    CrucibleItemData.CrucibleItemCategory itemCategory = row.GetCategory;

                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (ImGui.GetContentRegionAvail().X - 25f.Scale()) / 2));
                    bool blocked = row.Blocked;
                    if (ImGui.Checkbox("###CrucibleBlock_" + row.ID, ref blocked))
                    {
                        if (ImGui.GetIO().KeyCtrl)
                        {
                            blockValue = (row.GetCategory, row.Blocked);
                        }
                        else
                        {
                            row.Blocked = blocked;
                            ConfigurationProfileV2.Save();
                        }
                    }

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextUnformatted(CrucibleItemData.NameOf(row.ID));
                    if (ImGui.IsItemHovered())
                        DrawCrucibleItemTooltip(row.ID);

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();

                    CrucibleItemData.CrucibleItemCategory category = itemCategory;

                    switch (category)
                    {
                        case CrucibleItemData.CrucibleItemCategory.Gear:
                            ImGui.TextColored(CrucibleShopGear, Loc.Get("MainTab.Crucible.GearItem"));
                            break;
                        case CrucibleItemData.CrucibleItemCategory.HealItem:
                            ImGui.TextColored(CrucibleShopItemHealing, Loc.Get("MainTab.Crucible.HealingItem"));
                            break;
                        case CrucibleItemData.CrucibleItemCategory.DamageItem:
                            ImGui.TextColored(CrucibleShopItemDamage, Loc.Get("MainTab.Crucible.DamageItem"));
                            break;
                        case CrucibleItemData.CrucibleItemCategory.Feed:
                            ImGui.TextColored(CrucibleShopFeed, Loc.Get("MainTab.Crucible.FeedItem"));
                            break;
                        case CrucibleItemData.CrucibleItemCategory.None:
                        case CrucibleItemData.CrucibleItemCategory.OtherItem:
                        case CrucibleItemData.CrucibleItemCategory.Item:
                        default:
                            ImGui.TextColored(CrucibleFaded, Loc.Get("MainTab.Crucible.ItemItem"));
                            break;
                    }
                    ImGui.PopID();
                }

                if (blockValue != null)
                    foreach (ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry entry in order)
                        if (entry.GetCategory == blockValue.Value.category && entry.Blocked == blockValue.Value.value)
                            entry.Blocked = !blockValue.Value.value;
            }
        }

        dragDrop.End();

        bool typedNewPosition = moveFromIndex >= 0 && moveFromIndex != moveToIndex;
        if (typedNewPosition)
        {
            ConfigurationProfileV2.MetaConfig.CrucibleShopList.Entry movedItem = order[moveFromIndex];
            order.RemoveAt(moveFromIndex);
            order.Insert(moveToIndex, movedItem);
        }

        if (!order.SequenceEqual(before))
            ConfigurationProfileV2.Save();
    }

    private static void DrawCrucibleItemTooltip(uint row)
    {
        if (CrucibleItemData.InfoOf(row) is not { } info)
            return;

        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 28);

        float iconSize = ImGui.GetFrameHeight() * 1.5f;
        if (info.Icon > 0 && ThreadLoadImageHandler.TryGetIconTextureWrap(info.Icon, false, out IDalamudTextureWrap icon))
        {
            ImGui.Image(icon.Handle, new Vector2(iconSize));
            ImGui.SameLine();
        }

        ImGui.BeginGroup();
        ImGui.TextUnformatted(info.Name);
        if (info.Type.Length > 0)
            ImGui.TextColored(CrucibleFaded, $"{info.Type} ({row})");
        ImGui.EndGroup();

        if (info.Summary.Length > 0)
            ImGui.TextUnformatted(info.Summary);

        if (info.Description.Length > 0)
        {
            ImGui.Separator();
            ImGui.TextUnformatted(info.Description);
        }

        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    private static void DrawCrucibleFamiliarTooltip(uint number, CrucibleFamiliar? familiar)
    {
        ImGui.BeginTooltip();

        ImGui.TextUnformatted($"No. {number}  {CrucibleTeam.NameOf(number)}");

        if (familiar is not { Rank: > 0 })
        {
            ImGui.TextColored(CrucibleFaded, Loc.Get("MainTab.Crucible.NotSeen"));
        }
        else
        {
            if (familiar.SheetData.ClassificationName.Length > 0)
                ImGui.TextColored(CrucibleFaded, familiar.SheetData.ClassificationName);

            ImGui.Separator();
            if (ImGui.BeginTable("##CrucibleStats", 2, ImGuiTableFlags.SizingFixedFit))
            {
                Stat("Rank",             familiar.Rank.ToString());
                Stat("EXP",              familiar.Exp.Length > 0 ? familiar.Exp : "—");
                Stat("HP",               familiar.Hp.ToString());
                Stat("Strength",         familiar.Strength.ToString());
                Stat("Intelligence",     familiar.Intelligence.ToString());
                Stat("Constitution",     familiar.Constitution.ToString());
                Stat("Phys. Resistance", familiar.PhysicalResistance.ToString());
                Stat("Mag. Resistance",  familiar.MagicResistance.ToString());
                ImGui.EndTable();
            }
        }

        ImGui.EndTooltip();
        return;

        static void Stat(string label, string value)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextColored(CrucibleFaded, label);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(value);
        }
    }

    private static void DrawCrucibleMenuToggles()
    {
        ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible = Configuration.Meta.Crucible;

        Toggle("FightPicks", crucible.FightPicks, v => crucible.FightPicks = v);
        ImGui.SameLine();
        Toggle("Loot", crucible.Loot, v => crucible.Loot = v);
        ImGui.SameLine();
        Toggle("Treasure", crucible.Treasure, v => crucible.Treasure = v);
        Toggle("Shop", crucible.Shop, v => crucible.Shop = v);
        ImGui.SameLine();
        Toggle("Rest", crucible.Rest, v => crucible.Rest = v);
        ImGui.SameLine();
        Toggle("Items", crucible.Items, v => crucible.Items = v);
        return;

        static void Toggle(string key, bool value, Action<bool> set)
        {
            if (ImGui.Checkbox($"{Loc.Get($"MainTab.Crucible.Toggles.{key}")}###CrucibleToggle{key}", ref value))
            {
                set(value);
                ConfigurationProfileV2.Save();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Loc.Get($"MainTab.Crucible.TogglesHelp.{key}"));
        }
    }

    private static void DrawCenteredCrucibleText(string text, Vector4? color)
    {
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X) / 2));
        DrawCrucibleText(text, color);
    }

    private static void DrawCrucibleText(string text, Vector4? color)
    {
        if (color is { } c)
            ImGui.TextColored(c, text);
        else
            ImGui.TextUnformatted(text);
    }

}
