using System;
using System.Drawing;
using System.Linq;
using MMNextPOS.WinForms;
using Xunit;

namespace MMNextPOS.WinForms.Tests
{
    public class ThemePaletteTests
    {
        [Fact]
        public void FivePalettes_WithUniqueCodes_DefaultIsMmNextGreen()
        {
            Assert.Equal(5, ThemePalette.All.Count);
            Assert.Equal(5, ThemePalette.All.Select(p => p.Code).Distinct().Count());
            Assert.Equal("mmnext-green", ThemePalette.All[0].Code);
            // Logo colors: deep green primary, light-green check, cream tile.
            Assert.Equal(Color.FromArgb(27, 122, 67), ThemePalette.MmNextGreen.Primary);
            Assert.Equal(Color.FromArgb(126, 200, 80), ThemePalette.MmNextGreen.Accent);
            Assert.Equal(Color.FromArgb(250, 247, 238), ThemePalette.MmNextGreen.Background);
        }

        [Fact]
        public void EveryPalette_TextIsReadableOnBackgroundAndSurface()
        {
            foreach (var palette in ThemePalette.All)
            {
                Assert.True(Contrast(palette.Text, palette.Background) >= 7.0,
                    $"{palette.Code}: text/background contrast too low");
                Assert.True(Contrast(palette.Text, palette.Surface) >= 7.0,
                    $"{palette.Code}: text/surface contrast too low");
                // WCAG AA for normal text is 4.5:1 (QA 2026-12 raised these
                // from 3.5 after Midnight/Warm palettes failed AA).
                Assert.True(Contrast(palette.MutedText, palette.Background) >= 4.5,
                    $"{palette.Code}: muted/background contrast too low");
                Assert.True(Contrast(palette.SidebarText, palette.Sidebar) >= 7.0,
                    $"{palette.Code}: sidebar text contrast too low");
                Assert.True(Contrast(palette.SidebarText, palette.SidebarSelected) >= 4.5,
                    $"{palette.Code}: sidebar selected contrast too low");
                Assert.True(Contrast(Color.White, palette.GridHeader) >= 4.5,
                    $"{palette.Code}: grid header contrast too low");
                Assert.True(Contrast(Color.White, palette.Primary) >= 4.5,
                    $"{palette.Code}: primary button contrast too low");
                Assert.True(Contrast(Color.White, palette.PrimaryHover) >= 4.5,
                    $"{palette.Code}: primary hover contrast too low");
                // Semantic text variants (totals, badges, status text)
                // must stay AA-readable on Surface in every palette,
                // including Midnight Dark.
                Assert.True(Contrast(palette.PrimaryText, palette.Surface) >= 4.5,
                    $"{palette.Code}: primary text contrast too low");
                Assert.True(Contrast(palette.DangerText, palette.Surface) >= 4.5,
                    $"{palette.Code}: danger text contrast too low");
                Assert.True(Contrast(palette.WarningText, palette.Surface) >= 4.5,
                    $"{palette.Code}: warning text contrast too low");
            }
        }

        [Fact]
        public void ThemeManager_FindByCode_CaseInsensitive_UnknownReturnsNull()
        {
            Assert.Same(ThemePalette.MidnightDark, ThemeManager.Find("MIDNIGHT-DARK"));
            Assert.Null(ThemeManager.Find("no-such-theme"));
            Assert.Null(ThemeManager.Find(null));
        }

        private static double Contrast(Color a, Color b)
        {
            var (lighter, darker) = Luminance(a) >= Luminance(b)
                ? (Luminance(a), Luminance(b))
                : (Luminance(b), Luminance(a));
            return (lighter + 0.05) / (darker + 0.05);
        }

        private static double Luminance(Color color)
        {
            static double Channel(int value)
            {
                var c = value / 255.0;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(color.R)
                 + 0.7152 * Channel(color.G)
                 + 0.0722 * Channel(color.B);
        }
    }
}
