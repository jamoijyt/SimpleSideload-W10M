using System;
using Sideload.Core;
using Windows.UI;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Sideload.Controls
{
    // The accent colour. Everything shares the same brushes, so changing it repaints the whole app at once.
    public static class Look
    {
        private static readonly Color green = Color.FromArgb(255, 0x00, 0xB8, 0x4A);

        public static void Apply()
        {
            var accent = Settings.Green ? green : new UISettings().GetColorValue(UIColorType.Accent);
            // Very dark accents, such as navy, would vanish on black.
            while (accent.R * 0.3 + accent.G * 0.59 + accent.B * 0.11 < 70) accent = Shade(accent, 1.3);
            Set("AccentBrush", accent);
            Set("AccentLightBrush", Shade(accent, 1.35));
            var chosen = accent;
            chosen.A = 0x3A;
            Set("ChosenBrush", chosen);
            var tile = (LinearGradientBrush)Application.Current.Resources["AccentTileBrush"];
            tile.GradientStops[0].Color = Shade(accent, 1.18);
            tile.GradientStops[1].Color = Shade(accent, 0.62);
        }

        private static void Set(string name, Color color) { ((SolidColorBrush)Application.Current.Resources[name]).Color = color; }

        private static Color Shade(Color c, double amount)
        {
            Func<byte, byte> f = v => (byte)Math.Min(255, v * amount + (amount > 1 ? 30 * (amount - 1) : 0));
            return Color.FromArgb(c.A, f(c.R), f(c.G), f(c.B));
        }

        public static Brush Brush(string name) { return (Brush)Application.Current.Resources[name]; }
    }
}
