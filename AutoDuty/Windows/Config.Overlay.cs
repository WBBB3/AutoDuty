using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Components;
using ECommons.ImGuiMethods;

namespace AutoDuty.Windows;

using Configurations;
using Achievement = Lumina.Excel.Sheets.Achievement;
using Vector2 = FFXIVClientStructs.FFXIV.Common.Math.Vector2;

public static partial class ConfigTab
{
    private static void DrawOverlaySettings()
    {
        //Start of Window & Overlay Settings
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.5f, 0.5f));
        bool overlayHeader = ImGui.Selectable(Loc.Get("ConfigTab.Overlay.Header"), OverlayHeaderSelected, ImGuiSelectableFlags.DontClosePopups);
        ImGui.PopStyleVar();
        if (ImGui.IsItemHovered())
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (overlayHeader)
            OverlayHeaderSelected = !OverlayHeaderSelected;

        if (OverlayHeaderSelected == true)
        {
            bool showOverlay = Configuration.Overlay.Show;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Overlay.ShowOverlay"), ref showOverlay))
            {
                Configuration.Overlay.Show = showOverlay;
                ConfigurationProfileV2.Save();
            }
            ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Overlay.ShowOverlayHelp"));
            if (Configuration.Overlay.Show)
            {
                ImGui.Indent();
                ImGui.Columns(2, "##OverlayColumns", false);

                //ImGui.SameLine(0, 53);
                bool overlayWhenStopped = Configuration.Overlay.HideWhenStopped;
                if (ImGui.Checkbox(Loc.Get("ConfigTab.Overlay.HideWhenStopped"), ref overlayWhenStopped))
                {
                    Configuration.Overlay.HideWhenStopped = overlayWhenStopped;
                    ConfigurationProfileV2.Save();
                }

                ImGui.NextColumn();
                bool lockOverlay = Configuration.Overlay.Lock;
                if (ImGui.Checkbox(Loc.Get("ConfigTab.Overlay.LockOverlay"), ref lockOverlay))
                {
                    Configuration.Overlay.Lock = lockOverlay;
                    ConfigurationProfileV2.Save();
                }

                ImGui.NextColumn();
                //ImGui.SameLine(0, 57);

                bool loopText = Configuration.Overlay.ShowDutyLoopText;
                if (ImGui.Checkbox(Loc.Get("ConfigTab.Overlay.ShowDutyLoopText"), ref loopText))
                {
                    Configuration.Overlay.ShowDutyLoopText = loopText;
                    ConfigurationProfileV2.Save();
                }

                ImGui.NextColumn();
                bool overlayNoBG = Configuration.Overlay.NoBG;
                if (ImGui.Checkbox(Loc.Get("ConfigTab.Overlay.TransparentBG"), ref overlayNoBG))
                {
                    Configuration.Overlay.NoBG = overlayNoBG;
                    ConfigurationProfileV2.Save();
                }

                ImGui.NextColumn();
                bool showActionText = Configuration.Overlay.ShowActionText;
                if (ImGui.Checkbox(Loc.Get("ConfigTab.Overlay.ShowActionText"), ref showActionText))
                {
                    Configuration.Overlay.ShowActionText = showActionText;
                    ConfigurationProfileV2.Save();
                }

                ImGui.NextColumn();
                bool overlayAnchorBottom = Configuration.Overlay.AnchorBottom;
                if (ImGui.Checkbox(Loc.Get("ConfigTab.Overlay.AnchorBottom"), ref overlayAnchorBottom))
                {
                    Configuration.Overlay.AnchorBottom = overlayAnchorBottom;
                    ConfigurationProfileV2.Save();
                }

                ImGui.NextColumn();

                ImGui.Columns(1);
                ImGui.Unindent();
            }

            ImGui.Text(Loc.Get("ConfigTab.Overlay.ButtonsHeader"));

            bool gotoActions = Configuration.Overlay.GoToActions;
            if (ImGui.Checkbox(Loc.Get("Overlay.Button.Goto"), ref gotoActions))
            {
                Configuration.Overlay.GoToActions = gotoActions;
                ConfigurationProfileV2.Save();
            }

            Configuration.Overlay.LoopActions.OnGui("OverlayActions", startOpened: false);

            bool onStartup = Configuration.Meta.ShowMainWindowOnStartup;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Overlay.ShowMainWindowOnStartup"), ref onStartup))
            {
                Configuration.Meta.ShowMainWindowOnStartup = onStartup;
                ConfigurationProfileV2.Save();
            }

            ImGui.SameLine();
            bool sliderInputs = Configuration.Meta.UseSliderInputs;
            if (ImGui.Checkbox(Loc.Get("ConfigTab.Overlay.SliderInputs"), ref sliderInputs))
            {
                Configuration.Meta.UseSliderInputs = sliderInputs;
                ConfigurationProfileV2.Save();
            }
            ImGui.SameLine();
            bool loopActionsOpen = Configuration.Meta.LoopActionsOpenByDefault;
            if (ImGuiEx.CheckboxWrapped(Loc.Get("ConfigTab.Overlay.LoopActionsOpenByDefault"), ref loopActionsOpen))
            {
                Configuration.Meta.LoopActionsOpenByDefault = loopActionsOpen;
                ConfigurationProfileV2.Save();
            }
        }

    }
}
