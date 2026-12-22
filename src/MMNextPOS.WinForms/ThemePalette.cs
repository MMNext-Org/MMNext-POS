using System.Collections.Generic;
using System.Drawing;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// One selectable UI theme: every color the shell, grids, dashboard,
    /// login and assistant paint with. Palettes are tuned for contrast so
    /// Myanmar text stays readable on background and surface alike.
    /// </summary>
    public sealed record ThemePalette
    {
        public required string Code { get; init; }
        public required string Name { get; init; }
        public required string Description { get; init; }
        public required Color Primary { get; init; }
        public required Color PrimaryDark { get; init; }
        public required Color PrimaryHover { get; init; }
        public required Color Accent { get; init; }
        public required Color Background { get; init; }
        public required Color BackgroundAlt { get; init; }
        public required Color Surface { get; init; }
        public required Color Text { get; init; }
        public required Color MutedText { get; init; }
        public required Color Border { get; init; }
        public required Color Sidebar { get; init; }
        public required Color SidebarText { get; init; }
        public required Color SidebarSelected { get; init; }
        public required Color GridHeader { get; init; }
        public required Color GridAltRow { get; init; }
        public required Color Selection { get; init; }
        public required Color Danger { get; init; }
        public required Color Warning { get; init; }

        /// <summary>Primary action buttons follow the primary color.</summary>
        public Color ButtonPrimary => Primary;

        private static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);

        /// <summary>Default: the MMNext logo palette (green N, light-green check, cream tile).</summary>
        public static readonly ThemePalette MmNextGreen = new()
        {
            Code = "mmnext-green",
            Name = "MMNext Green",
            Description = "Logo အရောင် — အစိမ်းရင့် + အစိမ်းနု + cream (default)",
            Primary = C(27, 122, 67),
            PrimaryDark = C(18, 63, 38),
            PrimaryHover = C(34, 148, 82),
            Accent = C(126, 200, 80),
            Background = C(250, 247, 238),
            BackgroundAlt = C(243, 238, 222),
            Surface = Color.White,
            Text = C(33, 37, 33),
            MutedText = C(107, 114, 107),
            Border = C(220, 226, 214),
            Sidebar = C(18, 63, 38),
            SidebarText = C(232, 242, 233),
            SidebarSelected = C(27, 122, 67),
            GridHeader = C(27, 122, 67),
            GridAltRow = C(250, 247, 238),
            Selection = C(214, 238, 220),
            Danger = C(192, 57, 43),
            Warning = C(217, 164, 32)
        };

        /// <summary>Dark mode that keeps the brand green accent.</summary>
        public static readonly ThemePalette MidnightDark = new()
        {
            Code = "midnight-dark",
            Name = "Midnight Dark",
            Description = "Dark mode — မျက်စိသက်သာ၊ brand အစိမ်း accent",
            Primary = C(46, 160, 110),
            PrimaryDark = C(13, 20, 16),
            PrimaryHover = C(62, 184, 128),
            Accent = C(126, 200, 80),
            Background = C(24, 28, 26),
            BackgroundAlt = C(30, 36, 33),
            Surface = C(34, 40, 37),
            Text = C(235, 240, 236),
            MutedText = C(165, 175, 167),
            Border = C(58, 68, 61),
            Sidebar = C(17, 24, 20),
            SidebarText = C(220, 232, 222),
            SidebarSelected = C(38, 92, 62),
            GridHeader = C(32, 84, 56),
            GridAltRow = C(30, 36, 33),
            Selection = C(38, 70, 52),
            Danger = C(224, 92, 78),
            Warning = C(232, 184, 64)
        };

        public static readonly ThemePalette OceanBlue = new()
        {
            Code = "ocean-blue",
            Name = "Ocean Blue",
            Description = "အပြာရင့် sidebar + sky accent၊ သန့်ရှင်းအေးမြ",
            Primary = C(13, 110, 180),
            PrimaryDark = C(10, 47, 84),
            PrimaryHover = C(25, 130, 205),
            Accent = C(56, 189, 248),
            Background = C(240, 247, 252),
            BackgroundAlt = C(226, 239, 248),
            Surface = Color.White,
            Text = C(20, 36, 50),
            MutedText = C(92, 112, 128),
            Border = C(203, 221, 235),
            Sidebar = C(10, 47, 84),
            SidebarText = C(226, 240, 250),
            SidebarSelected = C(13, 110, 180),
            GridHeader = C(13, 110, 180),
            GridAltRow = C(240, 247, 252),
            Selection = C(205, 230, 248),
            Danger = C(192, 57, 43),
            Warning = C(217, 164, 32)
        };

        public static readonly ThemePalette RoyalPurple = new()
        {
            Code = "royal-purple",
            Name = "Royal Purple",
            Description = "ခရမ်းရင့် + lavender accent၊ premium ဆန်",
            Primary = C(124, 58, 190),
            PrimaryDark = C(46, 16, 84),
            PrimaryHover = C(142, 76, 210),
            Accent = C(196, 141, 255),
            Background = C(248, 245, 252),
            BackgroundAlt = C(238, 231, 248),
            Surface = Color.White,
            Text = C(38, 28, 54),
            MutedText = C(114, 100, 136),
            Border = C(222, 212, 238),
            Sidebar = C(46, 16, 84),
            SidebarText = C(238, 230, 250),
            SidebarSelected = C(124, 58, 190),
            GridHeader = C(124, 58, 190),
            GridAltRow = C(248, 245, 252),
            Selection = C(232, 220, 250),
            Danger = C(192, 57, 43),
            Warning = C(217, 164, 32)
        };

        public static readonly ThemePalette WarmSunset = new()
        {
            Code = "warm-sunset",
            Name = "Warm Sunset",
            Description = "လိမ္မော်နွေး + amber accent၊ နွေးထွေးဖော်ရွေ",
            Primary = C(204, 84, 26),
            PrimaryDark = C(92, 38, 12),
            PrimaryHover = C(224, 102, 36),
            Accent = C(255, 176, 66),
            Background = C(253, 246, 238),
            BackgroundAlt = C(249, 234, 216),
            Surface = Color.White,
            Text = C(52, 34, 22),
            MutedText = C(138, 108, 86),
            Border = C(238, 218, 196),
            Sidebar = C(92, 38, 12),
            SidebarText = C(252, 238, 226),
            SidebarSelected = C(204, 84, 26),
            GridHeader = C(204, 84, 26),
            GridAltRow = C(253, 246, 238),
            Selection = C(252, 226, 196),
            Danger = C(192, 57, 43),
            Warning = C(217, 164, 32)
        };

        /// <summary>All selectable themes, default first.</summary>
        public static IReadOnlyList<ThemePalette> All { get; } = new[]
        {
            MmNextGreen, MidnightDark, OceanBlue, RoyalPurple, WarmSunset
        };
    }
}
