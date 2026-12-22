using System;
using System.Drawing;
using System.Windows.Forms;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms.Services
{
    /// <summary>
    /// Applies an <see cref="Theme"/> palette to the native WinForms shell.
    /// Subscribes to <see cref="MMNextPOS.Application.Services.IThemeService.ThemeApplied"/>
    /// so the active theme is reflected in open forms. (Replaces the former
    /// DevExpress skin switch; native controls take explicit colors instead.)
    /// </summary>
    public static class ThemeApplier
    {
        /// <summary>The most recently applied theme, if any.</summary>
        public static Theme? Current { get; private set; }

        /// <summary>
        /// Records the theme and recolors every open form's background/text
        /// from its palette. Invalid color values fall back silently, matching
        /// the old skin-name behaviour.
        /// </summary>
        public static void Apply(Theme theme)
        {
            if (theme == null) throw new ArgumentNullException(nameof(theme));
            Current = theme;

            var background = ParseColor(theme.BackgroundColor);
            var text = ParseColor(theme.TextColor);
            if (background == null && text == null) return;

            foreach (Form form in System.Windows.Forms.Application.OpenForms)
            {
                if (background != null) form.BackColor = background.Value;
                if (text != null) form.ForeColor = text.Value;
            }
        }

        private static Color? ParseColor(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            try
            {
                return ColorTranslator.FromHtml(value.Trim());
            }
            catch
            {
                return null;
            }
        }
    }
}
