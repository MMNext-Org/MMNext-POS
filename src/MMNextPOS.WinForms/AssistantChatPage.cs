using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Burmese AI assistant chat page. Questions go to
    /// IBurmeseAssistantService, whose report tools supply every figure;
    /// this page only renders the conversation (brand theme, smart
    /// suggestion chips for one-tap questions).
    /// </summary>
    public sealed class AssistantChatPage : AsyncFormBase
    {
        private static readonly string[] Suggestions =
        {
            "ဒီလ အရောင်းရဆုံး ပစ္စည်း ဘာလဲ",
            "ဒီနေ့ အရောင်း ဘယ်လောက်လဲ",
            "stock ကုန်တော့မယ့် ပစ္စည်း ရှိလား",
            "မရောင်းရတဲ့ ပစ္စည်းတွေ promo လုပ်သင့်လား",
            "အကြွေး ဘယ်လောက် ရရန်ရှိလဲ",
            "VIP ဖောက်သည်တွေ ဘယ်သူလဲ"
        };

        private readonly IBurmeseAssistantService _assistant;
        private readonly RichTextBox _transcript = new();
        private readonly TextBox _input = new();
        private readonly Button _sendButton = new();
        private readonly System.Collections.Generic.List<Button> _chips = new();

        public AssistantChatPage(IBurmeseAssistantService assistant)
        {
            _assistant = assistant ?? throw new ArgumentNullException(nameof(assistant));
            InitializeComponent();
            AppendAssistant(
                "မင်္ဂလာပါ။ ဆိုင်အကြောင်း မြန်မာလို မေးလို့ရပါတယ်။ " +
                "အောက်က အကြံပြုမေးခွန်းတွေကို နှိပ်ပြီးလည်း မေးနိုင်ပါတယ်။");
        }

        private void InitializeComponent()
        {
            Text = "AI Assistant";
            BackColor = BrandTheme.Cream;
            Font = BrandTheme.BodyFont;

            var header = new GradientHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = 72,
                Padding = new Padding(16, 10, 16, 12)
            };
            header.Controls.Add(new Label
            {
                Text = "🤖  MMNext AI Assistant",
                Font = BrandTheme.TitleFont,
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                AutoSize = true
            });
            header.Controls.Add(new Label
            {
                Text = "မြန်မာလို မေးပါ — အဖြေတိုင်းက ဆိုင်ရဲ့ တကယ့် data ကနေ တွက်ထားတာပါ",
                Font = FontHelper.CreateMyanmarFont(9.5F),
                ForeColor = BrandTheme.Accent,
                BackColor = Color.Transparent,
                Dock = DockStyle.Bottom,
                AutoSize = true
            });

            var chips = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true,
                BackColor = BrandTheme.Cream,
                Padding = new Padding(BrandTheme.Spacing, 8, BrandTheme.Spacing, 4)
            };
            foreach (var suggestion in Suggestions)
            {
                var chip = new Button
                {
                    Text = suggestion,
                    AutoSize = true,
                    FlatStyle = FlatStyle.Flat,
                    UseVisualStyleBackColor = false,
                    BackColor = BrandTheme.Surface,
                    ForeColor = BrandTheme.Primary,
                    Font = FontHelper.CreateMyanmarFont(9.5F),
                    Padding = new Padding(12, 7, 12, 7),
                    Margin = new Padding(0, 0, 8, 8),
                    Cursor = Cursors.Hand
                };
                chip.FlatAppearance.BorderColor = BrandTheme.Accent;
                chip.FlatAppearance.BorderSize = 1;
                chip.FlatAppearance.MouseOverBackColor =
                    BrandTheme.Blend(BrandTheme.Surface, BrandTheme.Selection, 0.55);
                chip.FlatAppearance.MouseDownBackColor = BrandTheme.Selection;
                BrandTheme.ApplyRoundedCorners(chip, 14);
                _chips.Add(chip);
                var question = suggestion;
                chip.Click += async (s, e) => await AskAsync(question).ConfigureAwait(true);
                chips.Controls.Add(chip);
            }

            _transcript.Dock = DockStyle.Fill;
            _transcript.ReadOnly = true;
            _transcript.BorderStyle = BorderStyle.None;
            _transcript.BackColor = BrandTheme.Surface;
            _transcript.ForeColor = BrandTheme.Text;
            _transcript.Font = FontHelper.CreateMyanmarFont(11F);
            var transcriptCard = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(12, 4, 12, 4),
                Padding = new Padding(16, 14, 16, 14)
            };
            transcriptCard.Controls.Add(_transcript);

            var inputBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 64,
                BackColor = BrandTheme.Cream,
                Padding = new Padding(12, 10, 12, 12)
            };
            _sendButton.Text = "မေးမယ် ➤";
            _sendButton.Dock = DockStyle.Right;
            _sendButton.Width = 136;
            _sendButton.Margin = new Padding(10, 0, 0, 0);
            _sendButton.Font = FontHelper.CreateMyanmarFont(11F, FontStyle.Bold);
            BrandTheme.StylePrimaryButton(_sendButton);
            _sendButton.Click += async (s, e) => await AskFromInputAsync().ConfigureAwait(true);

            _input.Dock = DockStyle.Fill;
            _input.Font = FontHelper.CreateMyanmarFont(12F);
            _input.PlaceholderText = "မြန်မာလို မေးခွန်းရိုက်ပါ…";
            BrandTheme.StyleInput(_input);
            _input.KeyDown += async (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    await AskFromInputAsync().ConfigureAwait(true);
                }
            };

            inputBar.Controls.Add(_input);
            inputBar.Controls.Add(_sendButton);

            // Dock order: fill first, then edges.
            Controls.Add(transcriptCard);
            Controls.Add(inputBar);
            Controls.Add(chips);
            Controls.Add(header);
        }

        private async Task AskFromInputAsync()
        {
            var question = _input.Text.Trim();
            if (question.Length == 0)
                return;
            _input.Clear();
            await AskAsync(question).ConfigureAwait(true);
        }

        private async Task AskAsync(string question)
        {
            AppendUser(question);
            SetBusy(true);
            try
            {
                var answer = await _assistant.AskAsync(question, cancellationToken: CancellationToken)
                    .ConfigureAwait(true);
                AppendAssistant(answer.BurmeseText);
            }
            catch (OperationCanceledException)
            {
                // Page closing; nothing to show.
            }
            catch (Exception ex)
            {
                AppendAssistant($"အဖြေ ရယူရာမှာ အမှားဖြစ်သွားပါတယ်: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
                _input.Focus();
            }
        }

        private void SetBusy(bool busy)
        {
            _sendButton.Enabled = !busy;
            _input.Enabled = !busy;
            foreach (var chip in _chips)
                chip.Enabled = !busy;
            _sendButton.Text = busy ? "စဉ်းစားနေတယ်…" : "မေးမယ် ➤";
            SetWaitCursor(busy);
        }

        private void AppendUser(string text)
        {
            AppendLine("🧑 သင်", BrandTheme.Primary, bold: true, BrandTheme.Surface, indent: 0);
            AppendLine(
                text, BrandTheme.Text, bold: false,
                BrandTheme.Blend(BrandTheme.Surface, BrandTheme.Selection, 0.45), indent: 14);
            AppendLine(string.Empty, BrandTheme.Text, bold: false, BrandTheme.Surface, indent: 0);
        }

        private void AppendAssistant(string text)
        {
            // PrimaryDark is near-black in Midnight Dark; blend toward
            // Accent so the speaker label stays readable on the surface.
            AppendLine(
                "🤖 Assistant", BrandTheme.Blend(BrandTheme.Primary, BrandTheme.Accent, 0.3),
                bold: true, BrandTheme.Surface, indent: 0);
            AppendLine(text, BrandTheme.Text, bold: false, BrandTheme.Surface, indent: 14);
            AppendLine(string.Empty, BrandTheme.Text, bold: false, BrandTheme.Surface, indent: 0);
        }

        private void AppendLine(string text, Color color, bool bold, Color backColor, int indent)
        {
            _transcript.SelectionStart = _transcript.TextLength;
            _transcript.SelectionLength = 0;
            _transcript.SelectionColor = color;
            _transcript.SelectionBackColor = backColor;
            _transcript.SelectionIndent = indent;
            _transcript.SelectionFont = bold
                ? FontHelper.CreateMyanmarFont(10.5F, FontStyle.Bold)
                : FontHelper.CreateMyanmarFont(11F);
            _transcript.AppendText(text + Environment.NewLine);
            _transcript.ScrollToCaret();
        }
    }
}
