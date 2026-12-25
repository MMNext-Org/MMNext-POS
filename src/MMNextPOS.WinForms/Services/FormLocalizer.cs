using System;
using System.Collections.Generic;
using System.Drawing;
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
            public string? NullText;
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
                "Failed: ", "Error: ", "Recent backups:", "Recent migration steps:"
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
            if (myanmar)
            {
                var state = _state.GetValue(control, c =>
                {
                    var s = new ControlState { Text = c.Text, Font = c.Font };
                    s.NullText = GetNullText(c);
                    return s;
                });

                if (TryTranslate(state.Text, out var translated))
                {
                    control.Text = translated;
                }

                if (!string.IsNullOrEmpty(state.NullText) &&
                    TryTranslate(state.NullText!, out var translatedPrompt))
                {
                    SetNullText(control, translatedPrompt);
                }

                if (state.Font != null && !isForm)
                {
                    control.Font = GetMyanmarFont(state.Font.Size, state.Font.Style);
                }
            }
            else if (_state.TryGetValue(control, out var state))
            {
                control.Text = state.Text;
                if (state.NullText != null)
                {
                    SetNullText(control, state.NullText);
                }
                if (state.Font != null)
                {
                    control.Font = state.Font;
                }
            }
        }

        /// <summary>Placeholder (NullText) of a native editor, if it has one.</summary>
        private static string? GetNullText(Control control) => control switch
        {
            NativeTextEdit edit => edit.Properties.NullText,
            NativeMemoEdit edit => edit.Properties.NullText,
            NativeLookUpEdit edit => edit.Properties.NullText,
            NativeComboBoxEdit edit => edit.Properties.NullText,
            NativeDateEdit edit => edit.Properties.NullText,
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
