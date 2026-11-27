using System.Windows;
using System.Windows.Media;

namespace Gamyncs.Ui;

/// <summary>
/// Colour themes. Classic is the palette in Theme/Xp.xaml; the others replace those brushes in the
/// application resources. Every window uses DynamicResource for colours, so a change shows at once.
/// </summary>
public static class ThemeService
{
    public static readonly (string Id, string Name)[] All =
    {
        ("Classic", "Classic XP blue"),
        ("Light", "Minimal light"),
        ("Dark", "Minimal dark"),
        ("Black", "Pitch black"),
        ("Midnight", "Midnight blue"),
    };

    private static readonly Dictionary<string, string> Light = new()
    {
        ["XpTitle"] = "#FFFFFF", ["XpTitleLight"] = "#FFFFFF", ["XpTitleInactive"] = "#F6F6F6",
        ["XpFrame"] = "#CFCFCF", ["XpFrameInactive"] = "#DEDEDE", ["XpTitleText"] = "#1A1A1A",
        ["XpCaption"] = "#EDEDED", ["XpCaptionBorder"] = "#D2D2D2", ["XpCaptionGlyph"] = "#333333",
        ["XpFace"] = "#F7F7F7", ["XpFaceDark"] = "#E1E1E1", ["XpText"] = "#1A1A1A", ["XpTextSoft"] = "#5C5C5C",
        ["XpDisabledText"] = "#A3A3A3", ["XpFieldBorder"] = "#C8C8C8", ["XpButtonBorder"] = "#B8B8B8",
        ["XpButtonFace"] = "#FFFFFF", ["XpButtonPressed"] = "#E6E6E6", ["XpHoverGlow"] = "#9DBDEB",
        ["XpFocusGlow"] = "#BCD4F5", ["XpSelection"] = "#2F6FDB", ["XpSelectionText"] = "#FFFFFF",
        ["XpRowHover"] = "#EEF3FB", ["XpGroupLine"] = "#DDDDDD", ["XpGroupHeader"] = "#2F6FDB",
        ["XpMenuBorder"] = "#CCCCCC", ["XpGreen"] = "#2E9E44", ["XpCloseRed"] = "#D9453B", ["XpLink"] = "#2F6FDB",
        ["XpBadge"] = "#2F6FDB", ["XpWarnBack"] = "#FFF8DB", ["XpWarnBorder"] = "#E3C766", ["XpWarnText"] = "#1A1A1A",
        ["XpField"] = "#FFFFFF", ["XpFieldReadOnly"] = "#F3F3F3", ["XpToolHover"] = "#FFFFFF",
        ["XpCheckBorder"] = "#8A8A8A", ["XpBusyBorder"] = "#BBBBBB", ["XpProgressBorder"] = "#BBBBBB",
        ["XpButtonDisabledBorder"] = "#D5D5D5", ["XpBanner"] = "#2F6FDB", ["XpBannerText"] = "#FFFFFF",
        ["XpBannerSoft"] = "#DCE7FB", ["XpScrollThumb"] = "#C9C9C9", ["XpScrollTrack"] = "#F3F3F3",
        ["XpLibrary"] = "#FFFFFF", ["PaneBack"] = "#F0F0F0", ["PaneGroupHead"] = "#FFFFFF",
        ["PaneGroupBody"] = "#FAFAFA", ["PaneHeadText"] = "#2F6FDB", ["PaneGroupBorder"] = "#E2E2E2",
    };

    private static readonly Dictionary<string, string> Dark = new()
    {
        ["XpTitle"] = "#1C1C20", ["XpTitleLight"] = "#1C1C20", ["XpTitleInactive"] = "#26262B",
        ["XpFrame"] = "#1C1C20", ["XpFrameInactive"] = "#26262B", ["XpTitleText"] = "#EDEDED",
        ["XpCaption"] = "#2E2E34", ["XpCaptionBorder"] = "#3C3C44", ["XpCaptionGlyph"] = "#E0E0E0",
        ["XpFace"] = "#202024", ["XpFaceDark"] = "#36363D", ["XpText"] = "#E8E8EA", ["XpTextSoft"] = "#A9A9B2",
        ["XpDisabledText"] = "#6B6B74", ["XpFieldBorder"] = "#45454E", ["XpButtonBorder"] = "#4A4A53",
        ["XpButtonFace"] = "#2D2D33", ["XpButtonPressed"] = "#25252A", ["XpHoverGlow"] = "#4F7FD6",
        ["XpFocusGlow"] = "#3A63B0", ["XpSelection"] = "#2F6FDB", ["XpSelectionText"] = "#FFFFFF",
        ["XpRowHover"] = "#2C2F38", ["XpGroupLine"] = "#3A3A41", ["XpGroupHeader"] = "#82A9F0",
        ["XpMenuBorder"] = "#45454E", ["XpGreen"] = "#3DBA5A", ["XpCloseRed"] = "#C8352B", ["XpLink"] = "#82A9F0",
        ["XpBadge"] = "#2F6FDB", ["XpWarnBack"] = "#3A3320", ["XpWarnBorder"] = "#7A6A30", ["XpWarnText"] = "#F2E8C9",
        ["XpField"] = "#17171A", ["XpFieldReadOnly"] = "#1C1C20", ["XpToolHover"] = "#33333A",
        ["XpCheckBorder"] = "#6B6B74", ["XpBusyBorder"] = "#4A4A53", ["XpProgressBorder"] = "#4A4A53",
        ["XpButtonDisabledBorder"] = "#3A3A41", ["XpBanner"] = "#17171A", ["XpBannerText"] = "#F2F2F2",
        ["XpBannerSoft"] = "#A9A9B2", ["XpScrollThumb"] = "#4A4A53", ["XpScrollTrack"] = "#1C1C20",
        ["XpLibrary"] = "#17171A", ["PaneBack"] = "#1A1A1E", ["PaneGroupHead"] = "#27272D",
        ["PaneGroupBody"] = "#202024", ["PaneHeadText"] = "#82A9F0", ["PaneGroupBorder"] = "#2E2E35",
    };

    private static readonly Dictionary<string, string> Black = new(Dark)
    {
        ["XpTitle"] = "#000000", ["XpTitleLight"] = "#000000", ["XpTitleInactive"] = "#0E0E0E",
        ["XpFrame"] = "#000000", ["XpFrameInactive"] = "#0E0E0E", ["XpCaption"] = "#161616",
        ["XpCaptionBorder"] = "#2A2A2A", ["XpFace"] = "#000000", ["XpFaceDark"] = "#262626",
        ["XpFieldBorder"] = "#333333", ["XpButtonBorder"] = "#3A3A3A", ["XpButtonFace"] = "#141414",
        ["XpButtonPressed"] = "#0A0A0A", ["XpRowHover"] = "#161A22", ["XpGroupLine"] = "#2A2A2A",
        ["XpMenuBorder"] = "#333333", ["XpField"] = "#000000", ["XpFieldReadOnly"] = "#0A0A0A",
        ["XpToolHover"] = "#1C1C1C", ["XpBusyBorder"] = "#333333", ["XpProgressBorder"] = "#333333",
        ["XpButtonDisabledBorder"] = "#262626", ["XpBanner"] = "#0A0A0A", ["XpScrollThumb"] = "#333333",
        ["XpScrollTrack"] = "#000000", ["XpLibrary"] = "#000000", ["PaneBack"] = "#050505",
        ["PaneGroupHead"] = "#141414", ["PaneGroupBody"] = "#0A0A0A", ["PaneGroupBorder"] = "#1C1C1C",
        ["XpWarnBack"] = "#1E1A0E", ["XpWarnBorder"] = "#5A4D20",
    };

    private static readonly Dictionary<string, string> Midnight = new(Dark)
    {
        ["XpTitle"] = "#0B1426", ["XpTitleLight"] = "#0B1426", ["XpTitleInactive"] = "#142038",
        ["XpFrame"] = "#0B1426", ["XpFrameInactive"] = "#142038", ["XpTitleText"] = "#E3EAF7",
        ["XpCaption"] = "#1A2A48", ["XpCaptionBorder"] = "#2A3D63", ["XpCaptionGlyph"] = "#DCE5F5",
        ["XpFace"] = "#0F1A2E", ["XpFaceDark"] = "#26365A", ["XpText"] = "#E3EAF7", ["XpTextSoft"] = "#95A5C2",
        ["XpDisabledText"] = "#5D6C88", ["XpFieldBorder"] = "#2A3D63", ["XpButtonBorder"] = "#30456E",
        ["XpButtonFace"] = "#182844", ["XpButtonPressed"] = "#132139", ["XpHoverGlow"] = "#4D82F0",
        ["XpFocusGlow"] = "#3466C8", ["XpSelection"] = "#3D7BFF", ["XpRowHover"] = "#1A2A48",
        ["XpGroupLine"] = "#26365A", ["XpGroupHeader"] = "#8DB2FF", ["XpMenuBorder"] = "#2A3D63",
        ["XpLink"] = "#8DB2FF", ["XpBadge"] = "#3D7BFF", ["XpField"] = "#0B1426", ["XpFieldReadOnly"] = "#0E182C",
        ["XpToolHover"] = "#1E3052", ["XpCheckBorder"] = "#4A5F88", ["XpBusyBorder"] = "#30456E",
        ["XpProgressBorder"] = "#30456E", ["XpButtonDisabledBorder"] = "#22324F", ["XpBanner"] = "#132139",
        ["XpBannerText"] = "#F0F4FC", ["XpBannerSoft"] = "#95A5C2", ["XpScrollThumb"] = "#2A3D63",
        ["XpScrollTrack"] = "#0B1426", ["XpLibrary"] = "#0B1426", ["PaneBack"] = "#0D1729",
        ["PaneGroupHead"] = "#16233D", ["PaneGroupBody"] = "#111D33", ["PaneHeadText"] = "#8DB2FF",
        ["PaneGroupBorder"] = "#1D2C4A",
    };

    public static string Current { get; private set; } = "Classic";

    /// <summary>True for the dark themes (Windows draws the frame border to match).</summary>
    public static bool IsDark => Current is "Dark" or "Black" or "Midnight";

    public static void Apply(string? id)
    {
        var palette = id switch { "Light" => Light, "Dark" => Dark, "Black" => Black, "Midnight" => Midnight, _ => null };
        Current = palette == null ? "Classic" : id!;
        var res = Application.Current.Resources;
        // Remove the previous theme's overrides so the Classic values in Xp.xaml show through.
        foreach (var key in Dark.Keys.Concat(Light.Keys).Distinct()) res.Remove(key);
        if (palette == null) return;
        foreach (var (key, hex) in palette)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            res[key] = brush;
        }
    }
}
