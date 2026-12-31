// Self tests: InterfaceStyle colour maths, LitPattern determinism
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static string Hex(Color color) => HexColor.Format(color.ToArgb());
    private static Color Rgb(int rgb) => Color.FromArgb(0xff, (rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff);

    private static void TestInterfaceStyle()
    {
        CheckEqual(Hex(InterfaceStyle.Blend(Color.Black, Color.White, .2f)), "#333333", "Blend black to white .2");
        CheckEqual(Hex(InterfaceStyle.Blend(Rgb(0x102030), Rgb(0x102030), .7f)), "#102030", "Blend of one colour");
        CheckEqual(Hex(InterfaceStyle.Blend(Rgb(0xFF0000), Rgb(0x0000FF), 0f)), "#FF0000", "Blend amount 0 = from");
        CheckEqual(Hex(InterfaceStyle.Blend(Rgb(0xFF0000), Rgb(0x0000FF), 1f)), "#0000FF", "Blend amount 1 = to");
        CheckEqual(Hex(InterfaceStyle.RotateHue(Rgb(0x6000FF), 20)), "#B500FF", "RotateHue #6000FF by 20 degrees");
        CheckEqual(Hex(InterfaceStyle.RotateHue(Rgb(0x6000FF), 360)), "#6000FF", "RotateHue by a full turn");
        CheckEqual(Hex(InterfaceStyle.Lifted(0x000000)), "#333333", "Lifted near-black");
        CheckEqual(Hex(InterfaceStyle.Lifted(0x6000FF)), "#6000FF", "Lifted leaves a bright colour");
        var lit = InterfaceStyle.LitColors(Rgb(InterfaceStyle.DefaultAccentRgb), Rgb(InterfaceStyle.DefaultAccent2Rgb), false); // the default accent pair
        CheckEqual(Hex(lit.Start), "#701AFF", "Default lit start (Color 1 +10% white)");
        CheckEqual(Hex(lit.End), "#B800E6", "Default lit end (Color 2 +10% black)");
        CheckEqual(Hex(lit.Label), "#F4F5FA", "Default lit label");
        Check(InterfaceStyle.ContrastRatio(lit.Label, lit.Start) >= InterfaceStyle.LabelContrastMin, "Lit label readable on the start colour");
        Check(InterfaceStyle.ContrastRatio(lit.Label, lit.End) >= InterfaceStyle.LabelContrastMin, "Lit label readable on the end colour");

        int version = InterfaceStyle.AccentVersion;
        bool changed = InterfaceStyle.SetAccent(0x00AA55, 0xFF00AA);
        Check(changed && InterfaceStyle.AccentVersion == version + 1, "SetAccent raises AccentVersion");
        Check(!InterfaceStyle.SetAccent(0x00AA55, 0xFF00AA) && InterfaceStyle.AccentVersion == version + 1, "Same accent again changes nothing");
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb);
        CheckEqual(Hex(InterfaceStyle.LitStart), "#701AFF", "SetAccent with the default pair: lit start");
        CheckEqual(Hex(InterfaceStyle.LitEnd), "#B800E6", "SetAccent with the default pair: lit end");
        CheckEqual(Hex(InterfaceStyle.LitText), "#F4F5FA", "SetAccent with the default pair: label");
        CheckEqual(Hex(InterfaceStyle.PanelLitStart), "#5414BF", "Panel lit start: the lit start 25% to black");
        CheckEqual(Hex(InterfaceStyle.PanelLitEnd), "#8A00AC", "Panel lit end: the lit end 25% to black");
        CheckEqual(Hex(InterfaceStyle.PanelLitText), "#F4F5FA", "Panel lit label is the light one");
        foreach (int pale in new[] { 0xFFFFFF, 0xFFFF00 })
        {
            InterfaceStyle.SetAccent(pale);
            Check(InterfaceStyle.ContrastRatio(InterfaceStyle.PanelLitText, InterfaceStyle.PanelLitStart) >= InterfaceStyle.LabelContrastMin
                && InterfaceStyle.ContrastRatio(InterfaceStyle.PanelLitText, InterfaceStyle.PanelLitEnd) >= InterfaceStyle.LabelContrastMin, $"Panel lit label readable for accent #{pale:X6}");
        }
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb); // auto Color 2: the end turns the hue instead
        Check(InterfaceStyle.Accent2IsAuto && Hex(InterfaceStyle.LitStart) == "#701AFF", "Auto Color 2 keeps the lit start");
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb); // leave the default look for the other tests

        Check(HexColor.TryParse("#6000FF", out int rgb) && rgb == 0x6000FF, "HexColor parse");
        Check(HexColor.TryParse("F0A", out rgb) && rgb == 0xFF00AA, "HexColor short form");
        Check(!HexColor.TryParse("#12", out _), "HexColor rejects bad length");
    }

    private static byte[] Pixels(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[Math.Abs(data.Stride) * data.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { bitmap.UnlockBits(data); }
    }

    private static void TestLitPattern()
    {
        Color start = Rgb(0x701AFF), end = Rgb(0xB800E6);
        int seed = LitPattern.Seed("Mic");
        CheckEqual(seed, LitPattern.Seed("Mic"), "Same key gives the same seed");
        Check(seed != LitPattern.Seed("Mute"), "Other key gives another seed");
        using var a = LitPattern.Render(seed, 120, 60, start, end, 0);
        using var b = LitPattern.Render(seed, 120, 60, start, end, 0);
        using var c = LitPattern.Render(LitPattern.Seed("Mute"), 120, 60, start, end, 0);
        Check(Pixels(a).AsSpan().SequenceEqual(Pixels(b)), "Same seed, size and colours give the same pixels");
        Check(!Pixels(a).AsSpan().SequenceEqual(Pixels(c)), "Another seed gives other pixels");
        using var d = LitPattern.Render(seed, 120, 60, end, start, 0);
        Check(!Pixels(a).AsSpan().SequenceEqual(Pixels(d)), "Other colours give other pixels");
        Check(a.Width == 120 && a.Height == 60, "Render has the asked size");
        var p = a.GetPixel(60, 30);
        Check(p.A == 255, "Render is opaque");
        // The variant counter: a reroll changes the seed, a reset brings the first pattern back.
        LitPattern.ResetVariants();
        int first = LitPattern.Seed(LitPattern.WristScope, "Mic");
        LitPattern.Reroll(LitPattern.WristScope, "Mic");
        Check(LitPattern.Seed(LitPattern.WristScope, "Mic") != first, "Reroll gives a new seed");
        LitPattern.ResetVariants();
        CheckEqual(LitPattern.Seed(LitPattern.WristScope, "Mic"), first, "ResetVariants brings the first seed back");
        // Moving patterns: the same time gives the same picture.
        using var m1 = LitPattern.Render(seed, 120, 60, start, end, 5000);
        using var m2 = LitPattern.Render(seed, 120, 60, start, end, 5000);
        Check(Pixels(m1).AsSpan().SequenceEqual(Pixels(m2)), "Same time gives the same moving picture");
    }
}
