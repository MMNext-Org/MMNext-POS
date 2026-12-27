using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Burmese AI assistant chat page, commercial POS standard: gradient
    /// header with a Ready / Thinking status badge, touch-size (48px+)
    /// suggestion chips for one-tap questions, transcript card and a
    /// touch-size input bar. Questions go to IBurmeseAssistantService,
    /// whose report tools supply every figure; this page only renders
    /// the conversation. All colours come from <see cref="BrandTheme"/>
    /// so the 5 themes keep working.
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
        private readonly NativeLabel _statusBadge = new();
        private readonly System.Collections.Generic.List<Button> _chips = new();
        private bool _busy;
        private Font? _transcriptFont;
        private Font? _transcriptBoldFont;
        private string? _transcriptFontFamily;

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
                Height = 88,
                Padding = new Padding(16, 12, 16, 12)
            };
            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 2,
                BackColor = Color.Transparent
            };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            headerLayout.Controls.Add(new Label
            {
                Text = "🤖  MMNext AI Assistant",
                Font = BrandTheme.TitleFont,
                ForeColor = BrandTheme.OnPrimary,
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);
            headerLayout.Controls.Add(new Label
            {
                Text = "မြန်မာလို မေးပါ — အဖြေတိုင်းက ဆိုင်ရဲ့ တကယ့် data ကနေ တွက်ထားတာပါ",
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.Accent,
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 1);

            _statusBadge.Text = "● Ready";
            _statusBadge.Dock = DockStyle.Fill;
            _statusBadge.AutoSizeMode = NativeLabelAutoSizeMode.None;
            _statusBadge.TextAlign = ContentAlignment.MiddleCenter;
            _statusBadge.BackColor = BrandTheme.Primary;
            _statusBadge.ForeColor = BrandTheme.OnPrimary;
            _statusBadge.Font = BrandTheme.BodyStrongFont;
            _statusBadge.Margin = new Padding(10, 8, 0, 8);
            headerLayout.Controls.Add(_statusBadge, 1, 0);
            headerLayout.SetRowSpan(_statusBadge, 2);
            header.Controls.Add(headerLayout);

            var chipsCard = new CardPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                Margin = new Padding(12, 10, 12, 4),
                Padding = new Padding(14, 10, 14, 6)
            };
            var chipsLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = BrandTheme.Surface
            };
            chipsLayout.Controls.Add(new NativeLabel
            {
                Text = "Suggested Questions",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = BrandTheme.SmallStrongFont,
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Surface,
                Height = 26
            }, 0, 0);

            var chips = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true,
                BackColor = BrandTheme.Surface,
                Padding = new Padding(0, 4, 0, 0)
            };
            foreach (var suggestion in Suggestions)
            {
                var chip = new Button
                {
                    Text = suggestion,
                    AutoSize = true,
                    MinimumSize = new Size(0, CommercialListUi.TouchHeight),
                    FlatStyle = FlatStyle.Flat,
                    UseVisualStyleBackColor = false,
                    BackColor = BrandTheme.Surface,
                    ForeColor = BrandTheme.PrimaryText,
                    Font = BrandTheme.BodyFont,
                    Padding = new Padding(16, 10, 16, 10),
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
            chipsLayout.Controls.Add(chips, 0, 1);
            chipsCard.Controls.Add(chipsLayout);

            _transcript.Dock = DockStyle.Fill;
            _transcript.ReadOnly = true;
            _transcript.BorderStyle = BorderStyle.None;
            _transcript.BackColor = BrandTheme.Surface;
            _transcript.ForeColor = BrandTheme.Text;
            _transcript.Font = BrandTheme.BodyFont;
            var transcriptCard = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(12, 6, 12, 6),
                Padding = new Padding(16, 14, 16, 14)
            };
            transcriptCard.Controls.Add(_transcript);

            var inputCard = new CardPanel
            {
                Dock = DockStyle.Bottom,
                Height = 84,
                Margin = new Padding(12, 4, 12, 12),
                Padding = new Padding(14, 12, 14, 12)
            };
            _sendButton.Text = "မေးမယ် ➤";
            _sendButton.Dock = DockStyle.Right;
            _sendButton.Width = 160;
            _sendButton.MinimumSize = new Size(160, CommercialListUi.TouchHeight);
            _sendButton.Margin = new Padding(10, 0, 0, 0);
            _sendButton.Font = BrandTheme.TouchButtonFont;
            BrandTheme.StylePrimaryButton(_sendButton);
            _sendButton.Click += async (s, e) => await AskFromInputAsync().ConfigureAwait(true);

            _input.Dock = DockStyle.Fill;
            _input.MaxLength = 1000;
            _input.Font = BrandTheme.InputFont;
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

            inputCard.Controls.Add(_input);
            inputCard.Controls.Add(_sendButton);

            // Dock order: fill first, then edges.
            Controls.Add(transcriptCard);
            Controls.Add(inputCard);
            Controls.Add(chipsCard);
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
            // Chips/input are disabled while busy, but Enter can race
            // the disable: never run two questions at once.
            if (_busy || IsDisposed)
                return;
            _busy = true;
            AppendUser(question);
            SetBusy(true);
            try
            {
                var answer = await _assistant.AskAsync(question, cancellationToken: CancellationToken)
                    .ConfigureAwait(true);
                if (IsDisposed)
                    return;
                AppendAssistant(string.IsNullOrWhiteSpace(answer?.BurmeseText)
                    ? "အဖြေ မရရှိပါ။ ထပ်ကြိုးစားကြည့်ပါ။"
                    : answer.BurmeseText);
            }
            catch (OperationCanceledException)
            {
                // Page closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    AppendAssistant($"အဖြေ ရယူရာမှာ အမှားဖြစ်သွားပါတယ်: {ex.Message}");
            }
            finally
            {
                _busy = false;
                if (!IsDisposed)
                {
                    SetBusy(false);
                    _input.Focus();
                }
            }
        }

        private void SetBusy(bool busy)
        {
            _sendButton.Enabled = !busy;
            _input.Enabled = !busy;
            foreach (var chip in _chips)
                chip.Enabled = !busy;
            _sendButton.Text = busy ? "စဉ်းစားနေတယ်…" : "မေးမယ် ➤";
            _statusBadge.Text = "● " + FormLocalizer.Translate(busy ? "Thinking" : "Ready");
            _statusBadge.BackColor = busy ? BrandTheme.Warning : BrandTheme.Primary;
            _statusBadge.ForeColor = busy ? BrandTheme.WarningText : BrandTheme.OnPrimary;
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
            // Cap the transcript so a long session cannot grow the
            // RichTextBox (and its layout cost) without bound.
            if (_transcript.TextLength > 200_000)
            {
                _transcript.Select(0, _transcript.TextLength / 2);
                _transcript.SelectedText = string.Empty;
            }
            _transcript.SelectionStart = _transcript.TextLength;
            _transcript.SelectionLength = 0;
            _transcript.SelectionColor = color;
            _transcript.SelectionBackColor = backColor;
            _transcript.SelectionIndent = indent;
            // Cached fonts: AppendLine runs per message line and a
            // fresh Font each time leaks GDI handles.
            if (_transcriptFont == null || _transcriptFontFamily != BrandTheme.FontFamily)
            {
                _transcriptFont?.Dispose();
                _transcriptBoldFont?.Dispose();
                _transcriptFontFamily = BrandTheme.FontFamily;
                _transcriptFont = new Font(_transcriptFontFamily, BrandTheme.BodySize);
                _transcriptBoldFont = new Font(_transcriptFontFamily, BrandTheme.BodySize, FontStyle.Bold);
            }
            _transcript.SelectionFont = (bold ? _transcriptBoldFont : _transcriptFont)!;
            _transcript.AppendText(text + Environment.NewLine);
            _transcript.ScrollToCaret();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _transcriptFont?.Dispose();
                _transcriptBoldFont?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
