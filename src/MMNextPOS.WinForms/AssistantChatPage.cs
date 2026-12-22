using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;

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

            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 64,
                BackColor = BrandTheme.Primary,
                Padding = new Padding(BrandTheme.Spacing, 8, BrandTheme.Spacing, 8)
            };
            header.Controls.Add(new Label
            {
                Text = "🤖  MMNext AI Assistant",
                Font = BrandTheme.TitleFont,
                ForeColor = Color.White,
                Dock = DockStyle.Top,
                AutoSize = true
            });
            header.Controls.Add(new Label
            {
                Text = "မြန်မာလို မေးပါ — အဖြေတိုင်းက ဆိုင်ရဲ့ တကယ့် data ကနေ တွက်ထားတာပါ",
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.SidebarText,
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
                    BackColor = BrandTheme.Surface,
                    ForeColor = BrandTheme.Primary,
                    Font = BrandTheme.SmallFont,
                    Margin = new Padding(0, 0, 8, 8),
                    Cursor = Cursors.Hand
                };
                chip.FlatAppearance.BorderColor = BrandTheme.Accent;
                chip.FlatAppearance.BorderSize = 1;
                var question = suggestion;
                chip.Click += async (s, e) => await AskAsync(question).ConfigureAwait(true);
                chips.Controls.Add(chip);
            }

            _transcript.Dock = DockStyle.Fill;
            _transcript.ReadOnly = true;
            _transcript.BorderStyle = BorderStyle.None;
            _transcript.BackColor = BrandTheme.Surface;
            _transcript.Font = BrandTheme.BodyFont;
            _transcript.Margin = new Padding(BrandTheme.Spacing);

            var inputBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BackColor = BrandTheme.Cream,
                Padding = new Padding(BrandTheme.Spacing, 10, BrandTheme.Spacing, 10)
            };
            _sendButton.Text = "မေးမယ် ➤";
            _sendButton.Dock = DockStyle.Right;
            _sendButton.Width = 120;
            _sendButton.FlatStyle = FlatStyle.Flat;
            _sendButton.BackColor = BrandTheme.Primary;
            _sendButton.ForeColor = Color.White;
            _sendButton.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
            _sendButton.Cursor = Cursors.Hand;
            _sendButton.FlatAppearance.BorderSize = 0;
            _sendButton.Click += async (s, e) => await AskFromInputAsync().ConfigureAwait(true);

            _input.Dock = DockStyle.Fill;
            _input.Font = new Font(BrandTheme.FontFamily, 12F);
            _input.BorderStyle = BorderStyle.FixedSingle;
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
            Controls.Add(_transcript);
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
            _sendButton.Text = busy ? "စဉ်းစားနေတယ်…" : "မေးမယ် ➤";
        }

        private void AppendUser(string text)
        {
            AppendLine("🧑 သင်", BrandTheme.Primary, bold: true);
            AppendLine(text, BrandTheme.Text, bold: false);
            AppendLine(string.Empty, BrandTheme.Text, bold: false);
        }

        private void AppendAssistant(string text)
        {
            AppendLine("🤖 Assistant", BrandTheme.PrimaryDark, bold: true);
            AppendLine(text, BrandTheme.Text, bold: false);
            AppendLine(string.Empty, BrandTheme.Text, bold: false);
        }

        private void AppendLine(string text, Color color, bool bold)
        {
            _transcript.SelectionStart = _transcript.TextLength;
            _transcript.SelectionLength = 0;
            _transcript.SelectionColor = color;
            _transcript.SelectionFont = bold
                ? new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold)
                : BrandTheme.BodyFont;
            _transcript.AppendText(text + Environment.NewLine);
            _transcript.ScrollToCaret();
        }
    }
}
