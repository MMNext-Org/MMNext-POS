using System;
using System.Collections.Generic;
using System.Drawing;

namespace MMNextPOS.WinForms.Reports.Engine
{
    /// <summary>
    /// Code 128 (subset B) barcode encoder and renderer, replacing the
    /// XRBarCode/Code128Generator control. Implemented directly
    /// from the symbology spec so the reports layer needs no third-party
    /// barcode package: subset B covers printable ASCII (32-126), which is
    /// what product barcodes and SKUs contain. The modulo-103 checksum and
    /// start/stop patterns are generated here; quiet zones of 10 modules are
    /// included in the module array so scanners can read labels printed edge
    /// to edge.
    /// </summary>
    public static class Code128
    {
        private const int StartB = 104;
        private const int Stop = 106;
        private const int QuietZoneModules = 10;

        // Bar/space width patterns for values 0-106 (stop has 7 widths, the
        // rest 6). Every pattern sums to 11 modules, stop to 13.
        private static readonly string[] Patterns =
        {
            "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312",
            "132212", "221213", "221312", "231212", "112232", "122132", "122231", "113222",
            "123122", "123221", "223211", "221132", "221231", "213212", "223112", "312131",
            "311222", "321122", "321221", "312212", "322112", "322211", "212123", "212321",
            "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
            "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121",
            "313121", "211331", "231131", "213113", "213311", "213131", "311123", "311321",
            "331121", "312113", "312311", "332111", "314111", "221411", "431111", "111224",
            "111422", "121124", "121421", "141122", "141221", "112214", "112412", "122114",
            "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
            "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112",
            "421211", "212141", "214121", "412121", "111143", "111341", "131141", "114113",
            "114311", "411113", "411311", "113141", "114131", "311141", "411131", "211412",
            "211214", "211232", "2331112"
        };

        /// <summary>True when every character is encodable in subset B.</summary>
        public static bool CanEncode(string? text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            foreach (char c in text)
            {
                if (c < 32 || c > 126)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Encodes text to a module array (true = bar) including quiet zones.
        /// </summary>
        /// <exception cref="ArgumentException">
        /// Text is empty or contains characters outside printable ASCII.
        /// </exception>
        public static bool[] EncodeModules(string text)
        {
            if (!CanEncode(text))
            {
                throw new ArgumentException(
                    "Code 128 subset B requires non-empty printable ASCII text.", nameof(text));
            }

            var values = new List<int>(text.Length + 3) { StartB };
            int checksum = StartB;
            for (int i = 0; i < text.Length; i++)
            {
                int value = text[i] - 32;
                values.Add(value);
                checksum += value * (i + 1);
            }

            values.Add(checksum % 103);
            values.Add(Stop);

            var modules = new List<bool>();
            for (int i = 0; i < QuietZoneModules; i++)
            {
                modules.Add(false);
            }

            foreach (int value in values)
            {
                string pattern = Patterns[value];
                bool isBar = true;
                foreach (char widthChar in pattern)
                {
                    int width = widthChar - '0';
                    for (int i = 0; i < width; i++)
                    {
                        modules.Add(isBar);
                    }

                    isBar = !isBar;
                }
            }

            for (int i = 0; i < QuietZoneModules; i++)
            {
                modules.Add(false);
            }

            return modules.ToArray();
        }

        /// <summary>
        /// Draws the barcode bars (without human-readable text) inside
        /// <paramref name="bounds"/>, in whatever unit the graphics surface
        /// uses (millimetres inside the report engine). Adjacent bar modules
        /// are merged into single rectangles so print drivers do not leave
        /// hairline gaps between modules.
        /// </summary>
        public static void Draw(Graphics graphics, RectangleF bounds, string text)
        {
            ArgumentNullException.ThrowIfNull(graphics);
            bool[] modules = EncodeModules(text);
            float moduleWidth = bounds.Width / modules.Length;

            int runStart = -1;
            for (int i = 0; i <= modules.Length; i++)
            {
                bool isBar = i < modules.Length && modules[i];
                if (isBar && runStart < 0)
                {
                    runStart = i;
                }
                else if (!isBar && runStart >= 0)
                {
                    float x = bounds.X + (runStart * moduleWidth);
                    float width = (i - runStart) * moduleWidth;
                    graphics.FillRectangle(Brushes.Black, x, bounds.Y, width, bounds.Height);
                    runStart = -1;
                }
            }
        }
    }
}
