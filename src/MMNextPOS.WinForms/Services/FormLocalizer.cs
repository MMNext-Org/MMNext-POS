using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using MMNextPOS.Application.Services;

namespace MMNextPOS.WinForms.Services
{
    /// <summary>
    /// Applies <see cref="ITranslationService"/> strings to every translatable control
    /// in a form's control tree and swaps in the Pyidaungsu Myanmar font when the
    /// active language is Myanmar. Original English text and fonts are remembered
    /// per-control so a form can be restored when switching back to English.
    ///
    /// Also localizes DataGridView column captions
    /// and editor NullText prompts.
    ///
    /// Call <see cref="Initialize"/> once at startup (Program.cs) with the DI-resolved
    /// singleton, then <see cref="Localize"/> for each form (AsyncFormBase does this
    /// automatically and re-localizes on <see cref="LanguageChanged"/>).
    /// </summary>
    public static class FormLocalizer
    {
        private sealed class ControlState
        {
            public string Text = string.Empty;
            // Last text this localizer itself applied, so text the app
            // sets later (dynamic status/KPI captions) is recognised as a
            // new original instead of being reverted on re-localize.
            public string? AppliedText;
            public string? NullText;
            public string? ToolTip;
            public Font? Font;
        }

        // ConditionalWeakTable – remembers originals without leaking disposed controls.
        private static readonly ConditionalWeakTable<Control, ControlState> _state = new();

        // DataGridView columns are Components, not Controls, so they need their own store.
        private static readonly ConditionalWeakTable<DataGridViewColumn, ControlState> _nativeColumnState = new();

        // Small font cache so repeated localization runs don't allocate a new Font per control.
        private static readonly Dictionary<(float Size, FontStyle Style), Font> _myanmarFonts = new();

        private static ITranslationService? _service;

        public static ITranslationService? Service => _service;

        /// <summary>Relayed from the translation service; fired on the calling thread.</summary>
        public static event Action? LanguageChanged;

        /// <summary>Registers the singleton translation service (idempotent).</summary>
        public static void Initialize(ITranslationService service)
        {
            if (ReferenceEquals(_service, service)) return;
            if (_service != null) _service.LanguageChanged -= OnServiceLanguageChanged;
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _service.LanguageChanged += OnServiceLanguageChanged;
        }

        private static void OnServiceLanguageChanged() => LanguageChanged?.Invoke();

        /// <summary>True when the user picked a language on this device before.</summary>
        public static bool HasPersistedPreference { get; private set; }

        private static string PersistPath() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MMNextPOS", "language.txt");

        /// <summary>
        /// Apply the persisted UI language before the login form.
        /// Myanmar is the default for a fresh install (the shops this POS
        /// is built for work in Myanmar); English stays one toggle away
        /// in Settings &gt; Account and that choice then persists.
        /// </summary>
        public static void LoadPersistedLanguage()
        {
            if (_service == null) return;
            var language = LanguageType.Myanmar;
            try
            {
                var path = PersistPath();
                if (File.Exists(path))
                {
                    HasPersistedPreference = true;
                    language = string.Equals(
                        File.ReadAllText(path).Trim(), "en",
                        StringComparison.OrdinalIgnoreCase)
                        ? LanguageType.English
                        : LanguageType.Myanmar;
                }
            }
            catch
            {
                // A missing/corrupt preference must never block startup.
            }
            _service.SetLanguage(language);
            ApplyCulture(language);
        }

        /// <summary>Remember the user's language choice on this device.</summary>
        public static void SavePersistedLanguage(LanguageType language)
        {
            HasPersistedPreference = true;
            try
            {
                var path = PersistPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, language == LanguageType.Myanmar ? "my" : "en");
            }
            catch
            {
                // Preference persistence is best-effort.
            }
            ApplyCulture(language);
        }

        private static void ApplyCulture(LanguageType language)
        {
            try
            {
                var culture = new System.Globalization.CultureInfo(
                    language == LanguageType.Myanmar ? "my-MM" : "en-US");
                System.Threading.Thread.CurrentThread.CurrentUICulture = culture;
            }
            catch
            {
                // Culture unavailable on this machine: UI text still localizes.
            }
        }

        /// <summary>Translate one string for the current language (owner-drawn text, menu captions).</summary>
        public static string Translate(string text) =>
            TryTranslate(text, out var translated) ? translated : text;

        /// <summary>
        /// Translate a user-facing message, including common dynamic
        /// prefixes ("Failed to load data: ...", "Delete X '1'?") so
        /// MessageBox text follows the UI language too.
        /// </summary>
        public static string TranslateMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return message;
            if (TryTranslate(message, out var exact)) return exact;
            if (_service == null || _service.CurrentLanguage != LanguageType.Myanmar)
                return message;

            string[] prefixes =
            {
                "Failed to load data: ", "Export failed: ", "Exported to ",
                "Failed: ", "Error: ", "Recent backups:", "Recent migration steps:",
                "Registration failed: ", "Setup failed: "
            };
            foreach (var prefix in prefixes)
            {
                if (message.StartsWith(prefix, StringComparison.Ordinal) &&
                    _service.TryGetText(prefix.TrimEnd(), out var translatedPrefix))
                {
                    return translatedPrefix + ": " + message.Substring(prefix.Length).TrimStart();
                }
            }

            // "Delete Product '12'?" -> translated template with id kept.
            var deleteMatch = System.Text.RegularExpressions.Regex.Match(
                message, @"^Delete (.+?) '(.+?)'\?$");
            if (deleteMatch.Success &&
                _service.TryGetText("DeleteConfirm", out var template))
            {
                return string.Format(template,
                    Translate(deleteMatch.Groups[1].Value), deleteMatch.Groups[2].Value);
            }

            // Dynamic templates: the variable part (id, path, exception
            // detail) is kept, the English frame around it translates.
            (string Pattern, string Key)[] templates =
            {
                (@"^Failed to (.+?): (.+)$", "FailedToTemplate"),
                (@"^(.+?) failed: (.+)$", "FailedTemplate"),
                (@"^(?:Report exported|Exported) to (.+)$", "ExportedToTemplate"),
                (@"^Delete outstanding entry (.+?)\?$", "DeleteEntryTemplate"),
                (@"^No product found matching '(.+?)'\.$", "NoProductMatchTemplate"),
                (@"^Import (\d+) (customers|suppliers) into the database\?$", "ImportConfirmTemplate"),
                (@"^Import complete: (\d+) imported, (\d+) skipped \(duplicates\)\.$", "ImportCompleteTemplate"),
                (@"^Stock movement (.+?) saved successfully!$", "SavedSuccessfullyTemplate"),
                (@"^Loaded (\d+) (customer|supplier)\(s\) from file\.$", "LoadedFromFileTemplate"),
                (@"^(\d+) outstanding entries$", "OutstandingEntriesTemplate"),
                (@"^SUCCESS - Connected in (.+?)ms\. Server version: (.+)$", "ConnectedTemplate"),
                (@"^Error loading history: (.+)$", "ErrorLoadingHistoryTemplate"),
                (@"^Error parsing file: (.+)$", "ErrorParsingFileTemplate"),
                (@"^Your 7-day free trial expired on (.+?)\. Please contact MMNext to activate a paid license to continue\.$", "TrialExpiredTemplate"),
                (@"^License expired on (.+?)\. Please contact MMNext to renew or activate a paid license to continue\.$", "LicenseExpiredTemplate"),
                (@"^Registration failed: This device has already been registered\. The free trial cannot be restarted; please contact MMNext to activate a paid license\.$", "TrialAlreadyRegisteredTemplate"),
                (@"^Welcome, (.+?)! Your 7-day free trial is active until (.+?)\.$", "WelcomeTrialTemplate"),
            };
            foreach (var (pattern, key) in templates)
            {
                var match = System.Text.RegularExpressions.Regex.Match(message, pattern);
                if (match.Success && _service.TryGetText(key, out var frame))
                {
                    var args = new object[match.Groups.Count - 1];
                    for (var i = 1; i < match.Groups.Count; i++)
                        args[i - 1] = Translate(match.Groups[i].Value);
                    return string.Format(frame, args);
                }
            }
            return message;
        }

        /// <summary>
        /// Translates the form caption and every control in its tree for the current
        /// language. Safe to call repeatedly; originals are preserved internally.
        /// </summary>
        public static void Localize(Form form)
        {
            if (_service == null || form == null) return;
            var myanmar = _service.CurrentLanguage == LanguageType.Myanmar;

            LocalizeControl(form, myanmar, isForm: true);
            WalkControls(form, myanmar);
        }

        private static void WalkControls(Control parent, bool myanmar)
        {
            foreach (Control child in parent.Controls)
            {
                LocalizeControl(child, myanmar, isForm: false);
                if (child is DataGridView nativeGrid)
                {
                    LocalizeNativeGridColumns(nativeGrid, myanmar);
                    HookGridCellFormatting(nativeGrid);
                    nativeGrid.Refresh();
                }
                if (child is ToolStrip toolStrip)
                {
                    LocalizeToolStripItems(toolStrip.Items, myanmar);
                }
                if (child is ComboBox combo)
                {
                    HookComboFormatting(combo);
                    combo.Refresh();
                }
                else if (child is ListBox listBox && listBox.DrawMode == DrawMode.Normal)
                {
                    HookListBoxFormatting(listBox);
                    listBox.Refresh();
                }
                if (child.ContextMenuStrip != null)
                {
                    LocalizeToolStripItems(child.ContextMenuStrip.Items, myanmar);
                }
                if (child.HasChildren)
                {
                    WalkControls(child, myanmar);
                }
            }
        }

        private static void LocalizeNativeGridColumns(DataGridView grid, bool myanmar)
        {
            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (myanmar)
                {
                    var state = _nativeColumnState.GetValue(column, c => new ControlState { Text = c.HeaderText });
                    if (TryTranslate(state.Text, out var translated))
                    {
                        column.HeaderText = translated;
                    }
                }
                else if (_nativeColumnState.TryGetValue(column, out var state))
                {
                    column.HeaderText = state.Text;
                }
            }
        }

        private static void LocalizeControl(Control control, bool myanmar, bool isForm)
        {
            var state = _state.GetValue(control, c =>
            {
                var st = new ControlState { Text = c.Text, Font = c.Font };
                st.NullText = GetNullText(c);
                st.ToolTip = GetToolTip(c);
                return st;
            });

            // The app changed the caption itself since we last localized
            // (dynamic status/KPI text): adopt it as the new original so
            // re-localizing translates it instead of reverting it. Text
            // the user typed into an editor is data, never a caption.
            if (!IsTextEditor(control) &&
                state.AppliedText != null &&
                control.Text != state.AppliedText &&
                control.Text != state.Text)
            {
                state.Text = control.Text;
            }

            if (myanmar)
            {
                if (!IsTextEditor(control))
                {
                    control.Text = TryTranslate(state.Text, out var translated)
                        ? translated
                        : state.Text;
                }
                state.AppliedText = control.Text;

                if (!string.IsNullOrEmpty(state.NullText) &&
                    TryTranslate(state.NullText!, out var translatedPrompt))
                {
                    SetNullText(control, translatedPrompt);
                }

                if (!string.IsNullOrEmpty(state.ToolTip) &&
                    TryTranslate(state.ToolTip!, out var translatedTip))
                {
                    SetToolTip(control, translatedTip);
                }

                if (state.Font != null && !isForm)
                {
                    control.Font = GetMyanmarFont(state.Font.Size, state.Font.Style);
                }
            }
            else
            {
                if (!IsTextEditor(control))
                {
                    control.Text = state.Text;
                }
                state.AppliedText = control.Text;
                if (state.NullText != null)
                {
                    SetNullText(control, state.NullText);
                }
                if (state.ToolTip != null)
                {
                    SetToolTip(control, state.ToolTip);
                }
                if (state.Font != null)
                {
                    control.Font = state.Font;
                }
            }
        }

        /// <summary>Editors hold user data in Text; only their placeholder localizes.</summary>
        private static bool IsTextEditor(Control control) =>
            control is TextBoxBase || control is ComboBox ||
            control is DateTimePicker || control is NumericUpDown;

        private static string? GetToolTip(Control control)
        {
            var property = control.GetType().GetProperty("ToolTip");
            return property?.PropertyType == typeof(string)
                ? property.GetValue(control) as string
                : null;
        }

        private static void SetToolTip(Control control, string? value)
        {
            var property = control.GetType().GetProperty("ToolTip");
            if (property?.PropertyType == typeof(string) && property.CanWrite)
            {
                property.SetValue(control, value);
            }
        }

        // ToolStrip items are Components, not Controls: own originals store.
        private static readonly ConditionalWeakTable<ToolStripItem, ControlState> _toolStripState = new();

        private static void LocalizeToolStripItems(ToolStripItemCollection items, bool myanmar)
        {
            foreach (ToolStripItem item in items)
            {
                var state = _toolStripState.GetValue(item,
                    i => new ControlState { Text = i.Text ?? string.Empty, ToolTip = i.ToolTipText });
                if (myanmar)
                {
                    if (TryTranslate(state.Text, out var translated)) item.Text = translated;
                    if (!string.IsNullOrEmpty(state.ToolTip) &&
                        TryTranslate(state.ToolTip!, out var tip)) item.ToolTipText = tip;
                }
                else
                {
                    item.Text = state.Text;
                    item.ToolTipText = state.ToolTip;
                }
                if (item is ToolStripDropDownItem dropDown)
                {
                    LocalizeToolStripItems(dropDown.DropDownItems, myanmar);
                }
            }
        }

        // Combo/ListBox items are often logic values ("CashIn", filter
        // names) compared by the pages, so the items themselves must not
        // change. The Format event only changes what is displayed.
        private static readonly HashSet<Control> _hookedListControls = new();

        private static void HookComboFormatting(ComboBox combo)
        {
            if (!_hookedListControls.Add(combo)) return;
            combo.FormattingEnabled = true;
            combo.Format += (_, e) =>
            {
                if (e.ListItem is string item &&
                    _service?.CurrentLanguage == LanguageType.Myanmar &&
                    TryTranslate(item, out var translated))
                {
                    e.Value = translated;
                }
            };
            combo.Disposed += (_, _) => _hookedListControls.Remove(combo);
        }

        private static void HookListBoxFormatting(ListBox listBox)
        {
            if (!_hookedListControls.Add(listBox)) return;
            listBox.FormattingEnabled = true;
            listBox.Format += (_, e) =>
            {
                if (e.ListItem is string item &&
                    _service?.CurrentLanguage == LanguageType.Myanmar &&
                    TryTranslate(item, out var translated))
                {
                    e.Value = translated;
                }
            };
            listBox.Disposed += (_, _) => _hookedListControls.Remove(listBox);
        }

        // Grid badge/status cells hold English status words ("Completed",
        // "In Stock", "Cash"). Translate the displayed value only, and
        // only in status/type/method-style columns so shop data (product
        // or customer names that happen to match a dictionary key) is
        // never rewritten.
        private static readonly HashSet<DataGridView> _hookedGrids = new();

        private static void HookGridCellFormatting(DataGridView grid)
        {
            if (!_hookedGrids.Add(grid)) return;
            grid.CellFormatting += (_, e) =>
            {
                if (_service?.CurrentLanguage != LanguageType.Myanmar) return;
                if (e.Value is not string value || string.IsNullOrWhiteSpace(value)) return;
                if (e.ColumnIndex < 0 || e.ColumnIndex >= grid.Columns.Count) return;
                var property = grid.Columns[e.ColumnIndex].DataPropertyName ?? string.Empty;
                if (!IsBadgeColumn(property)) return;
                if (TryTranslate(value.Trim(), out var translated))
                {
                    e.Value = translated;
                    e.FormattingApplied = true;
                }
            };
            grid.Disposed += (_, _) => _hookedGrids.Remove(grid);
        }

        private static bool IsBadgeColumn(string property)
        {
            string[] markers =
            {
                "Status", "Badge", "Type", "Method", "Direction", "Segment",
                "State", "Kind", "Mode", "Frequency", "Connection", "BalanceCheck"
            };
            foreach (var marker in markers)
            {
                if (property.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        /// <summary>Placeholder (NullText) of a native editor, if it has one.</summary>
        private static string? GetNullText(Control control) => control switch
        {
            NativeTextEdit edit => edit.Properties.NullText,
            NativeMemoEdit edit => edit.Properties.NullText,
            NativeLookUpEdit edit => edit.Properties.NullText,
            NativeComboBoxEdit edit => edit.Properties.NullText,
            NativeDateEdit edit => edit.Properties.NullText,
            NativeSpinEdit edit => edit.Properties.NullValuePrompt,
            TextBox textBox => textBox.PlaceholderText,
            _ => null
        };

        private static void SetNullText(Control control, string? value)
        {
            switch (control)
            {
                case NativeTextEdit edit: edit.Properties.NullText = value; break;
                case NativeMemoEdit edit: edit.Properties.NullText = value; break;
                case NativeLookUpEdit edit: edit.Properties.NullText = value; break;
                case NativeComboBoxEdit edit: edit.Properties.NullText = value; break;
                case NativeDateEdit edit: edit.Properties.NullText = value; break;
                case NativeSpinEdit edit: edit.Properties.NullValuePrompt = value; break;
                case TextBox textBox: textBox.PlaceholderText = value ?? string.Empty; break;
            }
        }

        private static Font GetMyanmarFont(float size, FontStyle style)
        {
            var key = (size, style);
            if (!_myanmarFonts.TryGetValue(key, out var font))
            {
                font = FontHelper.CreateMyanmarFont(size, style);
                _myanmarFonts[key] = font;
            }
            return font;
        }

        /// <summary>
        /// Looks up a label allowing for common suffixes such as ":", "*", "..." and "…".
        /// Any stripped suffix is re-appended to the translated text.
        /// </summary>
        private static bool TryTranslate(string original, out string result)
        {
            result = original;
            if (_service == null || string.IsNullOrWhiteSpace(original)) return false;

            // Exact match on the untrimmed original first: a few keys
            // legitimately end with a space (hint sentences).
            if (_service.TryGetText(original, out result)) return true;

            var text = original.Trim();
            if (text.Length == 0) return false;

            // Icon-prefixed buttons ("＋ New", "✓ Save", "💰 PAY / Save Sale"):
            // keep the icon, translate the words after it.
            var iconEnd = 0;
            while (iconEnd < text.Length &&
                   !char.IsLetterOrDigit(text[iconEnd]) &&
                   text[iconEnd] != '"' && text[iconEnd] != '\'')
            {
                iconEnd++;
            }
            if (iconEnd > 0 && iconEnd < text.Length)
            {
                var rest = text.Substring(iconEnd).TrimStart();
                if (rest.Length > 0 && TryTranslate(rest, out var translatedRest))
                {
                    result = text.Substring(0, iconEnd).TrimEnd() + " " + translatedRest;
                    return true;
                }
            }

            // Exact match first (e.g. "Save", "OK").
            if (_service.TryGetText(text, out result)) return true;

            // Then try the string with trailing decorators removed ("Customer:" -> "Customer").
            var len = text.Length;
            while (len > 0 && (text[len - 1] == ':' || text[len - 1] == '*' || text[len - 1] == '.' ||
                               text[len - 1] == '…' || char.IsWhiteSpace(text[len - 1])))
            {
                len--;
            }

            if (len == text.Length) return false; // nothing stripped -> no other candidates

            var core = text.Substring(0, len).TrimEnd();
            if (core.Length == 0 || !_service.TryGetText(core, out var translatedCore)) return false;

            result = translatedCore + text.Substring(core.Length);
            return true;
        }
    }
}
