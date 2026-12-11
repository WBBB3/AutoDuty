using AutoDuty.Logging;
using AutoDuty.Helpers;
using AutoDuty.IPC;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ImGuiMethods;

namespace AutoDuty.Windows;

using Configurations;
using Dalamud.Game.ClientState.Objects.Types;
using Data;
using ECommons.UIHelpers.AtkReaderImplementations;
using External;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using FFXIVClientStructs.FFXIV.Component.GUI;
using FFXIVClientStructs.Interop;
using FFXIVClientStructs.STD;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Achievement = Lumina.Excel.Sheets.Achievement;
using Vector2 = FFXIVClientStructs.FFXIV.Common.Math.Vector2;

public static partial class ConfigTab
{
    private static void DrawDeveloperSettings()
    {
        if (Plugin.isDev)
        {
            ImGui.Separator();
            ImGui.Spacing();
            ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
            bool devHeader = ImGui.Selectable(Loc.Get("Runtime.Developer.Header") + "###DevHeader", DevHeaderSelected, ImGuiSelectableFlags.DontClosePopups);
            ImGui.PopStyleVar();
            if (ImGui.IsItemHovered())
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (devHeader)
                DevHeaderSelected = !DevHeaderSelected;

            if (DevHeaderSelected)
            {
                if (ImGui.Checkbox(Loc.Get("Runtime.Developer.UpdatePaths") + "###Update Paths On Startup##DevUpdatePathsOnStartup", ref ConfigurationMain.Instance.updatePathsOnStartup))
                    ConfigurationProfileV2.Save();

                if (ImGui.Button(Loc.Get("Runtime.Developer.ModList") + "###Print Mod List##DevPrintModList"))
                    ADLogging.Info(string.Join("\n", PluginInterface.InstalledPlugins.Where(pl => pl.IsLoaded).GroupBy(pl => pl.Manifest.InstalledFromUrl).OrderByDescending(g => g.Count()).Select(g => g.Key+"\n\t"+string.Join("\n\t", g.Select(pl => pl.Name)))));

                if (ImGui.Button(Loc.Get("Runtime.Developer.RotationOn") + "###Rotation On##DevRotationOn"))
                    Plugin.SetRotationPluginSettings(true, ignoreConfig: true, ignoreTimer: true);

                ImGui.SameLine();
                if (ImGui.Button(Loc.Get("Runtime.Developer.RotationOff") + "###Rotation Off##DevRotationOff"))
                {
                    Plugin.SetRotationPluginSettings(false, ignoreConfig: true, ignoreTimer: true);
                    if(Wrath_IPCSubscriber.IsEnabled)
                        Wrath_IPCSubscriber.Release();
                }

                if (ImGui.Button(Loc.Get("Runtime.Developer.Between") + "###Between Loop Actions##DevBetweenLoops"))
                {
                    Plugin.CurrentTerritoryContent =  ContentHelper.DictionaryContent.Values.First();
                    Plugin.States                  |= PluginState.Other;
                    Plugin.LoopTasks(false);
                }

                if (ImGui.Button(Loc.Get("Runtime.Developer.BossLoot") + "###Boss Loot Test##DevBossLootTest"))
                {
                    IEnumerable<IGameObject> treasures = ObjectHelper.GetObjectsByObjectKind(Dalamud.Game.ClientState.Objects.Enums.ObjectKind.Treasure)?.
                                                                      Where(x => ObjectHelper.BelowDistanceToPoint(x.Position, Player.Position, 50, 10)) ?? [];
                    ADLogging.Debug(treasures.Count() + "\n" + string.Join("\n", treasures.Select(igo => igo.Position.ToString())));
                }

                unsafe
                {
                    ImGui.Text(Loc.Get("Runtime.Developer.InArea") + GotoHousingHelper.InHousingArea(Housing.FC_Estate));
                    ImGui.Text(Loc.Get("Runtime.Developer.Indoors") + GotoHousingHelper.InPrivateHouse(Housing.FC_Estate));
                }

                unsafe
                {
                    using ImRaii.ItemWidthDisposable __ = ImRaii.ItemWidth(200);

                    ImGui.Text(Loc.Get("Runtime.Developer.Collider"));
                    ImGui.SameLine();
                    ImGui.InputText("##ColliderInput", ref ColliderInput, 256);

                    if (ulong.TryParse(ColliderInput, NumberStyles.HexNumber, null, out ulong parsedId))
                    {
                        static V* FindPtr<K, V>(ref StdMap<K, Pointer<V>> map, K key) where K : unmanaged, IComparable where V : unmanaged =>
                            map.TryGetValuePointer(key, out Pointer<V>* ptr) && ptr != null ? ptr->Value : null;

                        LayoutManager*                           layout = LayoutWorld.Instance()->ActiveLayout;
                        StdMap<ulong, Pointer<ILayoutInstance>>* insts  = layout != null ? FindPtr(ref layout->InstancesByType, InstanceType.CollisionBox) : null;
                        ILayoutInstance*                         inst   = insts  != null ? FindPtr(ref *insts,                  parsedId) : null;
                        Collider*                                coll   = inst   != null ? inst->GetCollider() : null;

                        ImGui.SameLine();
                        ImGui.Text(Loc.Get("Runtime.Developer.ColliderPresent") + (inst != null && inst->IsColliderActive()));
                    }
                }

                unsafe
                {
                    if (ImGui.CollapsingHeader(Loc.Get("Runtime.Developer.ToDo") + "###ToDo Director"))
                    {
                        ContentDirector* cd = EventFramework.Instance()->GetContentDirector();
                        if (cd != null)
                        {
                            StdVector<DirectorTodo>* todo = cd->GetDirectorTodos();
                            if (todo != null)
                            {
                                for (int i = 0; i < todo->Count; i++)
                                {
                                    DirectorTodo item = (*todo)[i];
                                    ImGuiEx.Text(Loc.Get("Runtime.Developer.Objective", item.Text, item.CurrentCount, item.NeededCount, item.NeededPercentage, item.Enabled, item.Type, item.Complete, item.CurrentCount == item.NeededCount));
                                }
                            }
                        }
                    }
                }

                if (ImGui.CollapsingHeader("XBM"))
                {
                    ImGui.Indent();

                    ImGui.InputUInt("slot", ref xbmDevSlot);
                    ImGui.SameLine();
                    if(ImGui.Button("Sell Item"))
                        InstanceContentCrucible.SellItem(xbmDevSlot);
                    ImGui.SameLine();
                    if (ImGui.Button("Sell Gear"))
                        InstanceContentCrucible.SellGear(xbmDevSlot);

                    if (ImGui.CollapsingHeader("XBMMainHUD"))
                        unsafe
                        {
                            if (GenericHelpers.TryGetAddonByName("XBMContentsMainHUD", out AtkUnitBase* addon))
                            {
                                ReaderXBMContentsMainHUD x = new(addon);
                                ImGui.Text(Loc.Get("Runtime.Developer.Coins", x.Coins));
                                ImGui.Text(Loc.Get("Runtime.Developer.Stock"));
                                ImGui.Indent();

                                ImGui.Text(Loc.Get("Runtime.Developer.Gear"));
                                ImGui.Indent();
                                foreach (ReaderXBMContentsItemShop.ItemEntry entry in x.ItemEntries)
                                    ImGui.Text(Loc.Get("Runtime.Developer.GearEntry", entry.Unk0, entry.Available, entry.IconId, entry.Id, entry.Name));
                                ImGui.Unindent();

                                ImGui.Text(Loc.Get("Runtime.Developer.Owned"));
                                ImGui.Indent();
                                foreach (ReaderXBMContentsItemShop.GearEntry entry in x.OwnedEntriesOwned)
                                    ImGui.Text(Loc.Get("Runtime.Developer.OwnedEntry", entry.Owned, entry.IconId, entry.Id, entry.Name));
                                ImGui.Unindent();
                            }
                        }

                    if (ImGui.CollapsingHeader("XBMBestiary"))
                        unsafe
                        {
                            if (GenericHelpers.TryGetAddonByName("XBMMonsterNotebook", out AtkUnitBase* addon))
                            {
                                ReaderXBMMonsterNotebook x = new(addon);

                                ImGui.Text(Loc.Get("Runtime.Developer.Page") + (x.CurrentPage + 1) + "/" + x.PageCount);

                                foreach (ReaderXBMMonsterNotebook.MonsterEntry entry in x.CurrentPageEntries)
                                    ImGui.Text(Loc.Get("Runtime.Developer.Mob", entry.Number, entry.Caught));
                            }
                        }

                    if (ImGui.CollapsingHeader("XBMShop"))
                        unsafe
                        {
                            if (GenericHelpers.TryGetAddonByName("XBMContentsItemShop", out AtkUnitBase* addon))
                            {
                                ReaderXBMContentsItemShop x = new(addon);
                                ImGui.Text(Loc.Get("Runtime.Developer.Coins", x.Coins));
                                ImGui.Text(Loc.Get("Runtime.Developer.Stock"));
                                ImGui.Indent();
                                foreach (ReaderXBMContentsItemShop.StockEntry entry in x.StockEntries)
                                    ImGui.Text(Loc.Get("Runtime.Developer.ShopEntry", entry.Listed, entry.Item, entry.PriceString, entry.Price, entry.Discounted, entry.Bought));
                                ImGui.Unindent();

                                ImGui.Text(Loc.Get("Runtime.Developer.Gear"));
                                ImGui.Indent();
                                foreach (ReaderXBMContentsItemShop.ItemEntry entry in x.ItemEntries)
                                    ImGui.Text(Loc.Get("Runtime.Developer.GearEntry", entry.Unk0, entry.Available, entry.IconId, entry.Id, entry.Name));
                                ImGui.Unindent();

                                ImGui.Text(Loc.Get("Runtime.Developer.Owned"));
                                ImGui.Indent();
                                foreach (ReaderXBMContentsItemShop.GearEntry entry in x.OwnedEntriesOwned)
                                    ImGui.Text(Loc.Get("Runtime.Developer.OwnedEntry", entry.Owned, entry.IconId, entry.Id, entry.Name));
                                ImGui.Unindent();
                            }
                        }

                    if (ImGui.CollapsingHeader("XBMParty"))
                        unsafe
                        {
                            if (GenericHelpers.TryGetAddonByName("XBMPetParty", out AtkUnitBase* addon))
                            {
                                ReaderXBMPetParty x = new(addon);
                                ImGui.Text(Loc.Get("Runtime.Developer.Pets"));
                                ImGui.Indent();
                                foreach (ReaderXBMPetParty.MonsterEntry entry in x.TeamEntries)
                                    ImGui.Text(Loc.Get("Runtime.Developer.Pet", entry.Rank, entry.Name.GetText(), entry.Number, entry.IconId, entry.Disabled, entry.FedCurrent, entry.FedMax, string.Join(", ", entry.FedItems.Select(fe => fe.ItemId))));
                                ImGui.Unindent();

                                ImGui.Text(Loc.Get("Runtime.Developer.Feed") + x.FeedItem.ItemId);
                            }
                        }

                    if (ImGui.CollapsingHeader("XBMTreasure"))
                        unsafe
                        {
                            if (GenericHelpers.TryGetAddonByName("XBMContentsTreasure", out AtkUnitBase* addon))
                            {
                                ReaderXBMContentsTreasure x = new(addon);
                                ImGui.Text(Loc.Get("Runtime.Developer.Treasure"));
                                ImGui.Indent();

                                uint[] items = x.ItemEntriesValid.Select(ie => ie.Id).ToArray();
                                HashSet<uint> gear  = x.OwnedEntriesOwned.Select(ie => ie.Id).ToHashSet();

                                foreach (ReaderXBMContentsTreasure.TreasureChoice entry in x.TreasureChoices)
                                    ImGui.Text(Loc.Get("Runtime.Developer.TreasureEntry", entry.Bought, entry.Item, entry.treasureIndex, entry.Unk0, CrucibleItemData.ShopGear.Contains(entry.Item), CrucibleItemData.ShopHealing.Contains(entry.Item), !entry.Bought &&
                                        (!CrucibleItemData.ShopGear.Contains(entry.Item)    || (gear.Count  < 10 && !gear.Contains(entry.Item)))                                                                                                                      &&
                                        (!CrucibleItemData.ShopHealing.Contains(entry.Item) || (items.Length < 10 && !items.Contains(entry.Item)))));
                                ImGui.Unindent();

                                ImGui.Text(Loc.Get("Runtime.Developer.Item"));
                                ImGui.Indent();
                                foreach (ReaderXBMContentsItemShop.ItemEntry entry in x.ItemEntriesValid)
                                    ImGui.Text(Loc.Get("Runtime.Developer.ItemEntry", entry.Unk0, entry.Available, entry.IconId, entry.Id, entry.Name));
                                ImGui.Unindent();

                                ImGui.Text(Loc.Get("Runtime.Developer.Owned"));
                                ImGui.Indent();
                                foreach (ReaderXBMContentsItemShop.GearEntry entry in x.OwnedEntriesOwned)
                                    ImGui.Text(Loc.Get("Runtime.Developer.OwnedEntry", entry.Owned, entry.IconId, entry.Id, entry.Name));
                                ImGui.Unindent();
                            }
                        }

                    if (ImGui.CollapsingHeader("XBMBooty"))
                        unsafe
                        {
                            if (GenericHelpers.TryGetAddonByName("XBMContentsBooty", out AtkUnitBase* addon))
                            {
                                ReaderXBMContentsBooty x = new(addon);
                                ImGui.Text(Loc.Get("Runtime.Developer.Loot"));
                                ImGui.Indent();
                                foreach (ReaderXBMContentsBooty.LootChoice entry in x.LootChoices)
                                    ImGui.Text(Loc.Get("Runtime.Developer.LootEntry", entry.Item, entry.Taken, entry.lootIndex));
                                ImGui.Unindent();

                            }
                        }

                    if (ImGui.CollapsingHeader("XBMResult"))
                        unsafe
                        {
                            if (GenericHelpers.TryGetAddonByName("XBMResult", out AtkUnitBase* addon))
                            {
                                ReaderXBMResult x = new(addon);
                                ImGui.Text(Loc.Get("Runtime.Developer.Results"));

                                ImGui.Text(Loc.Get("Runtime.Developer.Performance") + x.Performance);
                                ImGui.Text(Loc.Get("Runtime.Developer.Moves")       + x.MovesMadeScore);
                                ImGui.Text(Loc.Get("Runtime.Developer.Enemy")       + x.EnemyScore);
                                ImGui.Text(Loc.Get("Runtime.Developer.Elite") + x.EliteScore);
                                ImGui.Text(Loc.Get("Runtime.Developer.HP") + x.RemainingHP);
                                ImGui.SameLine();
                                ImGui.Text(Loc.Get("Runtime.Developer.Score") + x.RemainingHPScore);
                                ImGui.NewLine();
                                ImGui.Text(Loc.Get("Runtime.Developer.Bonus") + x.BonusBoostScore);
                                ImGui.Indent();
                                foreach (ReaderXBMResult.BonusBoostEntry entry in x.BonusBoostEntries)
                                    ImGui.Text(Loc.Get("Runtime.Developer.BonusEntry", entry.Name, entry.Score));
                                ImGui.Unindent();

                                ImGui.Text(Loc.Get("Runtime.Developer.LootHeader"));
                                ImGui.Indent();
                                foreach (ReaderXBMResult.LootEntry entry in x.LootEntries)
                                    ImGui.Text(Loc.Get("Runtime.Developer.BonusItem", entry.Name, entry.Count, entry.ItemId));
                                ImGui.Unindent();

                                ImGui.Text(Loc.Get("Runtime.Developer.Beasts"));
                                ImGui.Indent();
                                foreach (ReaderXBMResult.BeastEntry entry in x.BeastEntries)
                                    ImGui.Text(Loc.Get("Runtime.Developer.Beast", entry.Number, entry.PrevXP, entry.NewXP, entry.PrevRank, entry.NewRank));
                                ImGui.Unindent();
                            }
                        }

                    ImGui.Unindent();
                }

                if (ImGui.CollapsingHeader(Loc.Get("Runtime.Developer.SheetCheck") + "###Sheet Check"))
                {
                    ImGuiEx.Text($"{typeof(Achievement).Assembly.GetTypes().Where(x => x.FullName?.StartsWith("Lumina.Excel.Sheets") ?? false).
                                                        Select(x => (x, x.GetProperties().Where(f => f.PropertyType.Name == "RowRef`1" && f.PropertyType.GenericTypeArguments[0] == typeof(Tutorial)))).
                                                        Where(x => x.Item2.Any()).
                                                        Select(x => $"{x.x} references {x.Item2.Select(pi => pi.Name).Print(", ")}").Print("\n")}");
                }
            }
        }
    }
}
