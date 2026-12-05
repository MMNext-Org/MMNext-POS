using System;
using DevExpress.LookAndFeel;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms.Services
{
    /// <summary>
    /// Applies an <see cref="Theme"/> to the DevExpress WinForms look-and-feel.
    /// Subscribes to <see cref="MMNextPOS.Application.Services.IThemeService.ThemeApplied"/>
    /// so the active theme palette is reflected in the shell and child controls.
    /// </summary>
    public static class ThemeApplier
    {
        /// <summary>
        /// Applies the theme to <see cref="UserLookAndFeel.Default"/>. DevExpress falls back
        /// to the default look-and-feel automatically when the theme code is not a registered
        /// skin name, so no separate skin enumeration is required.
        /// </summary>
        public static void Apply(Theme theme)
        {
            if (theme == null) throw new ArgumentNullException(nameof(theme));

            var lookAndFeel = UserLookAndFeel.Default;

            // Switch to the named DevExpress skin; invalid names fall back to default silently.
            if (!string.IsNullOrWhiteSpace(theme.Code))
                lookAndFeel.SkinName = theme.Code;
        }
    }
}
