using System.Globalization;
using System.Text.RegularExpressions;

namespace TaskFlow.Helpers
{
    // Badges coloured by a company's own status/priority colours.
    public static class ColorHelper
    {
        private const string Fallback = "#7b766d";

        // Inline style for a badge: the colour as background and whichever of dark or white text reads better on it.
        // Only #rrggbb is let through: the value goes into a style attribute, so anything else (e.g. "red;background:url(..)") is refused.
        public static string BadgeStyle(string? hex)
        {
            var color = hex != null && Regex.IsMatch(hex, "^#[0-9a-fA-F]{6}$") ? hex : Fallback;
            var text = Contrast(color, "#ffffff") >= Contrast(color, "#1d1c1a") ? "#ffffff" : "#1d1c1a";
            return $"background-color:{color};color:{text}";
        }

        // WCAG contrast ratio between two #rrggbb colours (1 = identical, 21 = black on white).
        public static double Contrast(string a, string b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        private static double Luminance(string hex)
        {
            double Channel(int i)
            {
                double c = int.Parse(hex.Substring(i, 2), NumberStyles.HexNumber) / 255.0;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
        }
    }
}
