using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Brand artwork shipped inside the exe: the MMNext logo PNG is an
    /// embedded resource (Assets/logo.b64, base64 PNG
    /// so it can travel through text-only snapshot pushes), the app icon comes from
    /// ApplicationIcon (app.ico). Forms use <see cref="CreateLogoBox"/>
    /// instead of drawing a text badge.
    /// </summary>
    public static class BrandAssets
    {
        private const string LogoResourceName = "MMNextPOS.WinForms.Assets.logo.b64";

        private static Image? _logo;

        /// <summary>The MMNext logo image (cached; do not dispose).</summary>
        public static Image? Logo
        {
            get
            {
                if (_logo != null)
                    return _logo;
                try
                {
                    using var stream = Assembly.GetExecutingAssembly()
                        .GetManifestResourceStream(LogoResourceName);
                    if (stream == null)
                        return null;
                    using var reader = new StreamReader(stream);
                    var bytes = Convert.FromBase64String(reader.ReadToEnd());
                    using var copy = new MemoryStream(bytes);
                    _logo = Image.FromStream(copy);
                    return _logo;
                }
                catch
                {
                    // Branding must never break a form.
                    return null;
                }
            }
        }

        /// <summary>
        /// A square PictureBox showing the real logo, sized to fit its
        /// container. Falls back to an empty box if the resource is
        /// missing so layout never breaks.
        /// </summary>
        public static PictureBox CreateLogoBox(int size)
        {
            return new PictureBox
            {
                Image = Logo,
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(size, size),
                BackColor = Color.Transparent
            };
        }
    }
}
