using System.Windows;
using System.Windows.Media;

namespace ShufflerPilotControl.Services;

internal static class ThemeCatalog
{
    private static readonly string[] Keys =
    {
        "BgDark", "BgPanel", "BgCard", "BgInput", "BorderBrushSubtle", "TextPrimary", "TextMuted",
        "AccentCyan", "ButtonAccent", "AccentRose", "AccentGreen", "AccentAmber"
    };

    private static readonly Dictionary<string, string> Palettes = new()
    {
        ["Oscuro"] = "0B1120 111827 1E293B 0F172A 334155 F8FAFC A7B5CA 6CCAFF 0369A1 FDA4AF 86EFAC FCD34D",
        ["Claro"] = "EAF0F6 FFFFFF F6F8FC FFFFFF B2C1D2 142237 43546C 075985 0369A1 9F1239 166534 854D0E",
        ["Morado"] = "1A1428 221A34 302445 1E162E 524167 FAF5FF C9BAD9 D8B4FE 7E22CE F9A8D4 A7F3D0 FDE68A",
        ["Bosque"] = "101E1A 152621 20352D 111F1B 3F5C4E F1FFF8 ABC8B9 86EFAC 166534 FDA4AF A7F3D0 FDE68A",
        ["Oro"] = "211B12 2D2417 3D311F 241B11 655136 FFF8E7 D5C4A2 FCD34D 854D0E FDA4AF BEF264 FDE68A",
        ["Cielo"] = "E0F2FE F5FBFF EAF7FF FFFFFF A3C8DD 0C354D 3A576B 075985 0369A1 9F1239 166534 854D0E",
        ["Océano"] = "091D30 0E263B 173952 0C2134 38576B EAF8FF A9CCDA 67E8F9 155E75 FDA4AF 86EFAC FDE68A",
        ["Coral"] = "28191D 352125 492E31 2B191E 67454C FFF1EE E4BFC1 FDAFA1 9F1239 FBCFE8 A7F3D0 FDE68A",
        ["Pizarra"] = "181A1F 22252B 30343C 1C1E25 505865 F5F7FA BFC9D2 B7D2F0 475569 FDA4AF A7F3D0 FDE68A",
        ["Menta"] = "DFF5EA F7FFFA EBFAF2 FFFFFF 9ABFAE 12382F 3A6054 075E48 047857 9F1239 166534 854D0E"
    };

    public static IEnumerable<string> Names => Palettes.Keys;

    public static void Apply(string name)
    {
        var colors = Palettes.GetValueOrDefault(name, Palettes["Oscuro"]).Split(' ');
        for (int i = 0; i < Keys.Length; i++)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + colors[i]));
            brush.Freeze();
            Application.Current.Resources[Keys[i]] = brush;
        }
    }
}
