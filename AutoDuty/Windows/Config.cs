using AutoDuty.Helpers;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ImGuiMethods;

namespace AutoDuty.Windows;

using Configurations;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Linq;
using Achievement = Lumina.Excel.Sheets.Achievement;
using Vector2 = FFXIVClientStructs.FFXIV.Common.Math.Vector2;

public static partial class ConfigTab
{
    private static  uint   xbmDevSlot;
    private static  string ColliderInput = "";
    internal static string FollowName = "";

    private static ConfigurationProfileV2     Configuration => AutoDuty.Configuration;
    public static Dictionary<uint, Item>     Items         { get; set; } = Svc.Data.GetExcelSheet<Item>()?.Where(x => !x.Name.ToString().IsNullOrEmpty()).ToDictionary(x => x.RowId, x => x) ?? [];

    private static string ProfileRenameInput = "";

    private static bool OverlayHeaderSelected      = false;
    private static bool MultiboxHeaderSelected     = false;
    private static bool PluginConfigHeaderSelected = false;
    private static bool DevHeaderSelected          = false;
    private static bool DutyConfigHeaderSelected   = false;
    private static bool BMAISettingHeaderSelected  = false;
    private static bool WrathSettingHeaderSelected = false;
    private static bool RSRSettingHeaderSelected   = false;
    private static bool W2WSettingHeaderSelected   = false;
    private static bool AdvancedModeHeaderSelected      = false;
    private static bool PreLoopHeaderSelected      = false;
    private static bool BetweenLoopHeaderSelected  = false;
    private static bool TerminationHeaderSelected  = false;

    public static void Draw()
    {
        if (MainWindow.CurrentTabName != "Config")
            MainWindow.CurrentTabName = "Config";

        //Language Selector
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.AlignTextToFramePadding();
        ImGui.Text(Loc.Get("ConfigTab.Language"));
        ImGui.SameLine();

        string   currentLang  = ConfigurationMain.Instance.Language;
        string[] languages    = LocalizationManager.AvailableLanguages;
        int      currentIndex = Array.IndexOf(languages, currentLang);

        ImGui.SetNextItemWidth(150);
        if (ImGui.Combo("##Language", ref currentIndex, languages, languages.Length))
        {
            LocalizationManager.SetLanguage(languages[currentIndex]);
           ConfigurationProfileV2.Save();
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Loc.Get("ConfigTab.LanguageHelp"));

        ImGui.Separator();

        bool overridesActive = ConfigOverrideHelper.HasOverrides;
        if (overridesActive)
            ImGuiEx.TextWrapped(Loc.Get("ConfigTab.Profile.ConfigOverridesActiveNote"));
        using ImRaii.DisabledDisposable overrideLock = ImRaii.Disabled(overridesActive);

        DrawProfileSettings();
        DrawOverlaySettings();
        DrawDeveloperSettings();
        DrawDutySettings();
        DrawLoopsSettings();
        DrawMultiboxSettings();
        DrawPluginProfilesSettings();
    }

    public static bool MakeSliderOrInput(ref int configValue, string valString, int sliderMin, int sliderMax, int inputStep = 1, int inputStepFast = 2) =>
        Configuration.Meta.UseSliderInputs  && ImGui.SliderInt($"###{valString}Slider", ref configValue, sliderMin, sliderMax) ||
        !Configuration.Meta.UseSliderInputs && ImGui.InputInt($"###{valString}Input", ref configValue, step: inputStep, stepFast: inputStepFast);

    public static bool MakeSliderOrInputLong(ref long configValue, string valString, long sliderMin, long sliderMax, long inputStep = 1, long inputStepFast = 2) =>
        Configuration.Meta.UseSliderInputs  && ImGui.SliderLong($"###{valString}Slider", ref configValue, sliderMin, sliderMax) ||
        !Configuration.Meta.UseSliderInputs && ImGui.InputLong($"###{valString}Input", ref configValue, step: inputStep, stepFast: inputStepFast);
}
