using System;
using System.Windows.Media;

namespace RADYJKO;

public enum WinampSkinType
{
    WinampClassic1998 = 0,
    NeonStudioMatrix = 1,
    VintageTubeBrass = 2,
    CustomLed = 3
}

public class SkinPalette
{
    public string Id { get; set; } = "WinampClassic1998";
    public string DisplayName { get; set; } = "Winamp Classic 1998 (Cyber-Steel)";
    public string WindowBg { get; set; } = "#23252C";
    public string ChassisBorder { get; set; } = "#535866";
    public string HeaderBg { get; set; } = "#181A20";
    public string LcdBg { get; set; } = "#061109";
    public string LcdBorder { get; set; } = "#454A57";
    public string LcdPrimaryText { get; set; } = "#00FF66";
    public string LcdSecondaryText { get; set; } = "#86EFAC";
    public string Accent { get; set; } = "#00E65B";
    public string AccentText { get; set; } = "#05140A";
    public string ButtonBg { get; set; } = "#343844";
    public string ButtonBorder { get; set; } = "#5E6475";
    public string ButtonFg { get; set; } = "#F8FAFC";
    public string PanelBg { get; set; } = "#1C1E26";
    public string PrimaryText { get; set; } = "#F1F5F9";
    public string MutedText { get; set; } = "#94A3B8";
    public string SpectrumLow { get; set; } = "#00E65B";
    public string SpectrumMid { get; set; } = "#FACC15";
    public string SpectrumHigh { get; set; } = "#EF4444";
    public string FontFamilyName { get; set; } = "Consolas, Segoe UI";
}

public static class SkinManager
{
    public static SkinPalette GetPalette(WinampSkinType skin, string? customChassisHex = null, string? customLedHex = null) => skin switch
    {
        WinampSkinType.WinampClassic1998 => new SkinPalette
        {
            Id = "WinampClassic1998",
            DisplayName = "Winamp Classic 1998 (Cyber-Steel)",
            WindowBg = "#23252C",
            ChassisBorder = "#535866",
            HeaderBg = "#181A20",
            LcdBg = "#061109",
            LcdBorder = "#454A57",
            LcdPrimaryText = "#00FF66",
            LcdSecondaryText = "#86EFAC",
            Accent = "#00E65B",
            AccentText = "#05140A",
            ButtonBg = "#343844",
            ButtonBorder = "#5E6475",
            ButtonFg = "#F8FAFC",
            PanelBg = "#1C1E26",
            PrimaryText = "#F1F5F9",
            MutedText = "#94A3B8",
            SpectrumLow = "#00E65B",
            SpectrumMid = "#FACC15",
            SpectrumHigh = "#EF4444",
            FontFamilyName = "Consolas, Segoe UI"
        },
        WinampSkinType.NeonStudioMatrix => new SkinPalette
        {
            Id = "NeonStudioMatrix",
            DisplayName = "Neon Studio / Matrix OGŚ",
            WindowBg = "#090B10",
            ChassisBorder = "#1E293B",
            HeaderBg = "#0F131C",
            LcdBg = "#040812",
            LcdBorder = "#0284C7",
            LcdPrimaryText = "#38BDF8",
            LcdSecondaryText = "#22D3EE",
            Accent = "#38BDF8",
            AccentText = "#040914",
            ButtonBg = "#131926",
            ButtonBorder = "#1E3A5F",
            ButtonFg = "#E0F2FE",
            PanelBg = "#0D111A",
            PrimaryText = "#FAFAFA",
            MutedText = "#7DD3FC",
            SpectrumLow = "#38BDF8",
            SpectrumMid = "#10B981",
            SpectrumHigh = "#A855F7",
            FontFamilyName = "Segoe UI Variable Display, Segoe UI"
        },
        WinampSkinType.VintageTubeBrass => new SkinPalette
        {
            Id = "VintageTubeBrass",
            DisplayName = "Vintage Tube & Brass (Lampowy)",
            WindowBg = "#1C1713",
            ChassisBorder = "#785A32",
            HeaderBg = "#14100D",
            LcdBg = "#1A1006",
            LcdBorder = "#926C38",
            LcdPrimaryText = "#FBBF24",
            LcdSecondaryText = "#FCD34D",
            Accent = "#D97706",
            AccentText = "#140D05",
            ButtonBg = "#29211A",
            ButtonBorder = "#856336",
            ButtonFg = "#FEF3C7",
            PanelBg = "#17120E",
            PrimaryText = "#FEF3C7",
            MutedText = "#D6B88D",
            SpectrumLow = "#D97706",
            SpectrumMid = "#F59E0B",
            SpectrumHigh = "#DC2626",
            FontFamilyName = "Georgia, Segoe UI"
        },
        WinampSkinType.CustomLed => BuildCustomPalette(customChassisHex, customLedHex),
        _ => GetPalette(WinampSkinType.WinampClassic1998)
    };

    private static SkinPalette BuildCustomPalette(string? chassisHex, string? ledHex)
    {
        string cHex = IsValidHex(chassisHex) ? chassisHex! : "#1A1B26";
        string lHex = IsValidHex(ledHex) ? ledHex! : "#FF2E97";

        return new SkinPalette
        {
            Id = "CustomLed",
            DisplayName = "Własna Skórka (Custom LED)",
            WindowBg = cHex,
            ChassisBorder = lHex,
            HeaderBg = "#11121A",
            LcdBg = "#08090F",
            LcdBorder = lHex,
            LcdPrimaryText = lHex,
            LcdSecondaryText = "#E2E8F0",
            Accent = lHex,
            AccentText = "#09090B",
            ButtonBg = "#242636",
            ButtonBorder = lHex,
            ButtonFg = "#F8FAFC",
            PanelBg = "#141621",
            PrimaryText = "#F8FAFC",
            MutedText = "#94A3B8",
            SpectrumLow = lHex,
            SpectrumMid = "#38BDF8",
            SpectrumHigh = "#FACC15",
            FontFamilyName = "Consolas, Segoe UI"
        };
    }

    public static bool IsValidHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return false;
        try
        {
            _ = new BrushConverter().ConvertFrom(hex.Trim());
            return true;
        }
        catch { return false; }
    }

    public static SolidColorBrush ToBrush(string hex)
    {
        try
        {
            return (SolidColorBrush)new BrushConverter().ConvertFrom(hex)!;
        }
        catch
        {
            return System.Windows.Media.Brushes.LimeGreen;
        }
    }
}
