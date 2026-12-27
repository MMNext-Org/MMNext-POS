using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace MMNextPOS.WinForms
{
    // ---------------------------------------------------------------------
    // Native (free) replacements for the DevExpress.XtraEditors controls
    // used by this project. See EDITORS-MIGRATION.md for the inventory,
    // the property-mapping table and the search/replace rules.
    //
    // Design goal: migrating a form should be mostly mechanical:
    //   TextEdit        -> NativeTextEdit        (TextBox)
    //   MemoEdit        -> NativeMemoEdit        (TextBox, multiline)
    //   ComboBoxEdit    -> NativeComboBoxEdit    (ComboBox)
    //   LookUpEdit      -> NativeLookUpEdit      (ComboBox, data-bound)
    //   DateEdit        -> NativeDateEdit        (DateTimePicker)
    //   SpinEdit        -> NativeSpinEdit        (NumericUpDown)
    //   CheckEdit       -> NativeCheckEdit       (CheckBox)
    //   SimpleButton    -> NativeButton          (Button)
    //   LabelControl    -> NativeLabel           (Label)
    //   PanelControl    -> NativePanel           (Panel)
    //   ProgressBarControl -> NativeProgressBar  (ProgressBar)
    //
    // The DevExpress idioms used across the codebase keep working:
    //   new NativeTextEdit { Dock = DockStyle.Fill,
    //       Properties = { MaxLength = 100, PasswordChar = '*' } }
    //   editor.EditValue / editor.EditValueChanged += (s, e) => ValidateForm();
    //   combo.Properties.Items.AddRange(new[] { "Active", "Cancelled" });
    //   lookup.Properties.DataSource = customers;
    //   lookup.Properties.DisplayMember = "Name";
    //   lookup.Properties.ValueMember = "Id";
    //   lookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Name", "Name"));
    //   spin.Value / date.DateTime / check.Checked
    //
    // Only the DevExpress *enum* references need rewriting, e.g.
    //   DevExpress.Utils.HorzAlignment.Far            -> NativeHorzAlignment.Far
    //   LabelAutoSizeMode.None                        -> NativeLabelAutoSizeMode.None
    //   DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
    //       -> BorderStyle.None (NativePanel/NativeTextEdit/NativeLabel)
    //       -> NativeBorderStyle.NoBorder (NativeButton/NativeCheckEdit/...)
    //   ...TextEditStyles.DisableTextEditor           -> NativeTextEditStyle.DisableTextEditor
    //   ...CalendarView.Classic                       -> NativeCalendarView.Classic
    //   ...BestFitMode.BestFitResizePopup             -> NativeBestFitMode.BestFitResizePopup
    //   ...SearchMode.AutoFilter                      -> NativeSearchMode.AutoFilter
    //   DevExpress.Utils.FormatType.Numeric           -> NativeFormatType.Numeric
    //   LookUpColumnInfo                              -> NativeLookUpColumnInfo
    // ---------------------------------------------------------------------

    public enum NativeHorzAlignment
    {
        Default,
        Near,
        Center,
        Far
    }

    public enum NativeVertAlignment
    {
        Default,
        Top,
        Center,
        Bottom
    }

    public enum NativeLabelAutoSizeMode
    {
        None,
        Default,
        Vertical,
        Horizontal
    }

    public enum NativeTextEditStyle
    {
        Standard,
        DisableTextEditor,
        HideTextEditor
    }

    public enum NativeCalendarView
    {
        Classic,
        Vista,
        TouchUI
    }

    public enum NativeBestFitMode
    {
        None,
        BestFit,
        BestFitResizePopup
    }

    public enum NativeSearchMode
    {
        OnlyInPopup,
        AutoFilter,
        AutoSearch
    }

    public enum NativeFormatType
    {
        None,
        Numeric,
        DateTime,
        Custom
    }

    public enum NativeBorderStyle
    {
        Default,
        NoBorder,
        Simple,
        Flat,
        HotFlat
    }

    /// <summary>Common editor surface shared by every Native* editor.</summary>
    public interface INativeEditor
    {
        object? EditValue { get; set; }
        event EventHandler? EditValueChanged;
    }

    /// <summary>DevExpress DisplayFormat stand-in (FormatString + FormatType).</summary>
    public sealed class NativeDisplayFormat
    {
        private readonly Action? _changed;

        internal NativeDisplayFormat(Action? changed = null)
        {
            _changed = changed;
        }

        private string _formatString = string.Empty;

        public string FormatString
        {
            get => _formatString;
            set
            {
                _formatString = value ?? string.Empty;
                _changed?.Invoke();
            }
        }

        public NativeFormatType FormatType { get; set; }
    }

    /// <summary>DevExpress Appearance.TextOptions stand-in.</summary>
    public sealed class NativeTextOptions
    {
        private readonly Action? _changed;

        internal NativeTextOptions(Action? changed = null)
        {
            _changed = changed;
        }

        private NativeHorzAlignment _hAlignment = NativeHorzAlignment.Default;
        private NativeVertAlignment _vAlignment = NativeVertAlignment.Default;

        public NativeHorzAlignment HAlignment
        {
            get => _hAlignment;
            set
            {
                _hAlignment = value;
                _changed?.Invoke();
            }
        }

        public NativeVertAlignment VAlignment
        {
            get => _vAlignment;
            set
            {
                _vAlignment = value;
                _changed?.Invoke();
            }
        }
    }

    /// <summary>
    /// DevExpress AppearanceObject stand-in. ForeColor/BackColor/Font are
    /// applied to the owning control; BorderColor is stored only (native
    /// editors cannot recolor their border without owner drawing).
    /// </summary>
    public sealed class NativeAppearance
    {
        private readonly Control _owner;
        private readonly Action? _textOptionsChanged;

        internal NativeAppearance(Control owner, Action? textOptionsChanged = null)
        {
            _owner = owner;
            _textOptionsChanged = textOptionsChanged;
            TextOptions = new NativeTextOptions(() => _textOptionsChanged?.Invoke());
        }

        public NativeTextOptions TextOptions { get; }

        public Color ForeColor
        {
            get => _owner.ForeColor;
            set => _owner.ForeColor = value;
        }

        public Color BackColor
        {
            get => _owner.BackColor;
            set
            {
                _owner.BackColor = value;
                // A colored DevExpress SimpleButton is flat with no border.
                if (_owner is Button button)
                {
                    button.FlatStyle = FlatStyle.Flat;
                    button.FlatAppearance.BorderSize = 0;
                    button.UseVisualStyleBackColor = false;
                }
            }
        }

        /// <summary>Stored only; see class remarks.</summary>
        public Color BorderColor { get; set; } = SystemColors.WindowFrame;

        public Font Font
        {
            get => _owner.Font;
            set => _owner.Font = value;
        }
    }

    internal static class NativeToolTip
    {
        private static readonly ToolTip Shared = new ToolTip();

        public static void Set(Control control, string? text)
        {
            Shared.SetToolTip(control, string.IsNullOrEmpty(text) ? null : text);
        }
    }

    internal static class NativeValueHelper
    {
        /// <summary>Reads a (possibly dotted) public property off an item.</summary>
        public static object? GetMemberValue(object? item, string? member)
        {
            if (item == null || string.IsNullOrEmpty(member))
            {
                return item;
            }

            object? current = item;
            foreach (string part in member.Split('.'))
            {
                if (current == null)
                {
                    return null;
                }

                PropertyInfo? property = current.GetType().GetProperty(
                    part, BindingFlags.Public | BindingFlags.Instance);
                if (property == null)
                {
                    return null;
                }

                current = property.GetValue(current);
            }

            return current;
        }

        public static bool ValuesEqual(object? left, object? right)
        {
            if (Equals(left, right))
            {
                return true;
            }

            if (left == null || right == null)
            {
                return false;
            }

            if (left is string || right is string)
            {
                return string.Equals(
                    Convert.ToString(left, CultureInfo.InvariantCulture),
                    Convert.ToString(right, CultureInfo.InvariantCulture),
                    StringComparison.OrdinalIgnoreCase);
            }

            try
            {
                object converted = Convert.ChangeType(right, left.GetType(), CultureInfo.InvariantCulture);
                return Equals(left, converted);
            }
            catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException)
            {
                return false;
            }
        }

        public static decimal ToDecimal(object? value, decimal fallback = 0m)
        {
            if (value == null)
            {
                return fallback;
            }

            try
            {
                return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
            }
            catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException)
            {
                return fallback;
            }
        }
    }

    // ---------------------------------------------------------------------
    // TextEdit / MemoEdit
    // ---------------------------------------------------------------------

    public sealed class NativeTextEditProperties
    {
        private readonly NativeTextEdit _owner;

        internal NativeTextEditProperties(NativeTextEdit owner)
        {
            _owner = owner;
            DisplayFormat = new NativeDisplayFormat();
        }

        public NativeAppearance Appearance => _owner.Appearance;
        public NativeDisplayFormat DisplayFormat { get; }

        public int MaxLength
        {
            get => _owner.MaxLength;
            set => _owner.MaxLength = value;
        }

        public char PasswordChar
        {
            get => _owner.PasswordChar;
            set => _owner.PasswordChar = value;
        }

        public bool UseSystemPasswordChar
        {
            get => _owner.UseSystemPasswordChar;
            set => _owner.UseSystemPasswordChar = value;
        }

        public bool ReadOnly
        {
            get => _owner.ReadOnly;
            set => _owner.ReadOnly = value;
        }

        public CharacterCasing CharacterCasing
        {
            get => _owner.CharacterCasing;
            set => _owner.CharacterCasing = value;
        }

        /// <summary>Placeholder shown while empty (DevExpress NullValuePrompt).</summary>
        public string? NullValuePrompt
        {
            get => _owner.PlaceholderText;
            set => _owner.PlaceholderText = value ?? string.Empty;
        }

        public bool NullValuePromptShowForEmptyValue { get; set; }

        /// <summary>DevExpress NullText alias for the placeholder.</summary>
        public string? NullText
        {
            get => NullValuePrompt;
            set => NullValuePrompt = value;
        }

        /// <summary>Stored only; native TextBox keeps its explicit Height.</summary>
        public bool AutoHeight { get; set; } = true;

        public Padding Padding
        {
            get => _owner.Padding;
            set => _owner.Padding = value;
        }

        public NativeTextEditStyle TextEditStyle { get; set; }

        /// <summary>Stored only; native TextBox has no input mask.</summary>
        public string? EditMask { get; set; }
    }

    public class NativeTextEdit : TextBox, INativeEditor
    {
        private string? _toolTip;

        public NativeTextEdit()
        {
            Font = BrandTheme.BodyFont;
            AutoSize = false;
            Appearance = new NativeAppearance(this);
            Properties = new NativeTextEditProperties(this);
        }

        public NativeAppearance Appearance { get; }
        public NativeTextEditProperties Properties { get; }

        public string? ToolTip
        {
            get => _toolTip;
            set
            {
                _toolTip = value;
                NativeToolTip.Set(this, value);
            }
        }

        /// <summary>DevExpress EditValue: the text (empty string when blank).</summary>
        public object? EditValue
        {
            get => Text;
            set => Text = value?.ToString() ?? string.Empty;
        }

        public event EventHandler? EditValueChanged;

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            EditValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public sealed class NativeMemoEditProperties
    {
        private readonly NativeMemoEdit _owner;

        internal NativeMemoEditProperties(NativeMemoEdit owner)
        {
            _owner = owner;
        }

        public NativeAppearance Appearance => _owner.Appearance;

        public int MaxLength
        {
            get => _owner.MaxLength;
            set => _owner.MaxLength = value;
        }

        public bool ReadOnly
        {
            get => _owner.ReadOnly;
            set => _owner.ReadOnly = value;
        }

        public bool WordWrap
        {
            get => _owner.WordWrap;
            set => _owner.WordWrap = value;
        }

        public ScrollBars ScrollBars
        {
            get => _owner.ScrollBars;
            set => _owner.ScrollBars = value;
        }

        public string? NullValuePrompt
        {
            get => _owner.PlaceholderText;
            set => _owner.PlaceholderText = value ?? string.Empty;
        }

        public bool NullValuePromptShowForEmptyValue { get; set; }

        /// <summary>DevExpress NullText alias for the placeholder.</summary>
        public string? NullText
        {
            get => NullValuePrompt;
            set => NullValuePrompt = value;
        }

        /// <summary>Stored only; native TextBox keeps its explicit Height.</summary>
        public bool AutoHeight { get; set; } = true;

        public Padding Padding
        {
            get => _owner.Padding;
            set => _owner.Padding = value;
        }
    }

    public class NativeMemoEdit : TextBox, INativeEditor
    {
        private string? _toolTip;

        public NativeMemoEdit()
        {
            Font = BrandTheme.BodyFont;
            Multiline = true;
            WordWrap = true;
            ScrollBars = ScrollBars.Vertical;
            AcceptsReturn = true;
            Appearance = new NativeAppearance(this);
            Properties = new NativeMemoEditProperties(this);
        }

        public NativeAppearance Appearance { get; }
        public NativeMemoEditProperties Properties { get; }

        public string? ToolTip
        {
            get => _toolTip;
            set
            {
                _toolTip = value;
                NativeToolTip.Set(this, value);
            }
        }

        public object? EditValue
        {
            get => Text;
            set => Text = value?.ToString() ?? string.Empty;
        }

        public event EventHandler? EditValueChanged;

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            EditValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // ---------------------------------------------------------------------
    // ComboBoxEdit / LookUpEdit
    // ---------------------------------------------------------------------

    /// <summary>DevExpress LookUpColumnInfo stand-in (popup column metadata).</summary>
    public sealed class NativeLookUpColumnInfo
    {
        public NativeLookUpColumnInfo()
        {
        }

        public NativeLookUpColumnInfo(string fieldName)
            : this(fieldName, fieldName)
        {
        }

        public NativeLookUpColumnInfo(string fieldName, string caption)
        {
            FieldName = fieldName;
            Caption = caption;
        }

        public string FieldName { get; set; } = string.Empty;
        public string Caption { get; set; } = string.Empty;
        public int Width { get; set; } = 100;
        public bool Visible { get; set; } = true;
    }

    public sealed class NativeLookUpColumnCollection : IReadOnlyList<NativeLookUpColumnInfo>
    {
        private readonly List<NativeLookUpColumnInfo> _columns = new List<NativeLookUpColumnInfo>();

        public int Count => _columns.Count;

        public NativeLookUpColumnInfo this[int index] => _columns[index];

        /// <summary>
        /// Column by field name. Unknown names are auto-created (DevExpress
        /// auto-populates columns from the data source, so code such as
        /// Columns["Id"].Visible = false must not throw).
        /// </summary>
        public NativeLookUpColumnInfo this[string fieldName]
        {
            get
            {
                foreach (NativeLookUpColumnInfo column in _columns)
                {
                    if (string.Equals(column.FieldName, fieldName, StringComparison.OrdinalIgnoreCase))
                    {
                        return column;
                    }
                }

                var created = new NativeLookUpColumnInfo(fieldName);
                _columns.Add(created);
                return created;
            }
        }

        public void Add(NativeLookUpColumnInfo column)
        {
            _columns.Add(column);
        }

        public void AddRange(IEnumerable<NativeLookUpColumnInfo> columns)
        {
            _columns.AddRange(columns);
        }

        public void Clear()
        {
            _columns.Clear();
        }

        public IEnumerator<NativeLookUpColumnInfo> GetEnumerator() => _columns.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>
    /// Shared ComboBox behaviour: EditValue is the selected item (plain
    /// combo) or its ValueMember value (lookup), resolved by scanning the
    /// items so it also works before the control joins a binding context.
    /// </summary>
    public abstract class NativeComboBoxBase : ComboBox, INativeEditor
    {
        private object? _pendingEditValue;
        private bool _hasPendingEditValue;
        private bool _suppressEditValueChanged;
        private string? _toolTip;

        protected NativeComboBoxBase()
        {
            Font = BrandTheme.BodyFont;
            Appearance = new NativeAppearance(this);
        }

        /// <summary>
        /// The underlying item value, never the localized display text.
        /// FormLocalizer translates combo items for display through the
        /// Format event (Myanmar UI), and WinForms would otherwise hand
        /// that translated text back through Text — pages compare/save
        /// Text as a logic value ("Active", "CashIn", payment method),
        /// so it must stay the original English item. Data-bound lookup
        /// items (objects) keep the normal display-member behaviour.
        /// </summary>
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string Text
        {
            get => SelectedItem is string item ? item : base.Text;
            set => base.Text = value ?? string.Empty;
        }

        public NativeAppearance Appearance { get; }

        /// <summary>Stored only; native ComboBox border cannot be restyled.</summary>
        public NativeBorderStyle BorderStyle { get; set; } = NativeBorderStyle.Default;

        /// <summary>Stored only for combos; use Enabled to lock the editor.</summary>
        public bool ReadOnly { get; set; }

        public string? ToolTip
        {
            get => _toolTip;
            set
            {
                _toolTip = value;
                NativeToolTip.Set(this, value);
            }
        }

        public object? EditValue
        {
            get
            {
                if (SelectedItem != null)
                {
                    return string.IsNullOrEmpty(ValueMember)
                        ? SelectedItem
                        : NativeValueHelper.GetMemberValue(SelectedItem, ValueMember);
                }

                if (DropDownStyle == ComboBoxStyle.DropDown && !string.IsNullOrEmpty(Text))
                {
                    return Text;
                }

                return _hasPendingEditValue ? _pendingEditValue : null;
            }
            set
            {
                _pendingEditValue = value;
                _hasPendingEditValue = value != null;
                ApplyEditValue();
            }
        }

        public event EventHandler? EditValueChanged;

        protected void RaiseEditValueChanged()
        {
            if (!_suppressEditValueChanged)
            {
                EditValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            if (SelectedItem != null)
            {
                _pendingEditValue = EditValue;
                _hasPendingEditValue = _pendingEditValue != null;
            }

            RaiseEditValueChanged();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (DropDownStyle == ComboBoxStyle.DropDown)
            {
                RaiseEditValueChanged();
            }
        }

        /// <summary>
        /// Sets DataSource without the native side effect of auto-selecting
        /// the first row: a lookup stays empty until EditValue is set.
        /// </summary>
        internal void SetDataSource(object? dataSource)
        {
            _suppressEditValueChanged = true;
            try
            {
                DataSource = dataSource;
                SelectedIndex = -1;
                if (DropDownStyle == ComboBoxStyle.DropDown)
                {
                    Text = string.Empty;
                }
            }
            finally
            {
                _suppressEditValueChanged = false;
            }

            if (_hasPendingEditValue)
            {
                ApplyEditValue();
            }
        }

        private void ApplyEditValue()
        {
            object? value = _pendingEditValue;
            if (value == null)
            {
                _suppressEditValueChanged = true;
                try
                {
                    SelectedIndex = -1;
                    if (DropDownStyle == ComboBoxStyle.DropDown)
                    {
                        Text = string.Empty;
                    }
                }
                finally
                {
                    _suppressEditValueChanged = false;
                }

                RaiseEditValueChanged();
                return;
            }

            for (int i = 0; i < Items.Count; i++)
            {
                object? itemValue = string.IsNullOrEmpty(ValueMember)
                    ? Items[i]
                    : NativeValueHelper.GetMemberValue(Items[i], ValueMember);
                if (NativeValueHelper.ValuesEqual(itemValue, value) ||
                    NativeValueHelper.ValuesEqual(GetItemText(Items[i]), value))
                {
                    if (SelectedIndex != i)
                    {
                        SelectedIndex = i; // raises EditValueChanged
                    }
                    else
                    {
                        RaiseEditValueChanged();
                    }

                    return;
                }
            }

            // No matching item (yet): keep the value pending for when the
            // DataSource arrives, and show it as text for editable combos.
            if (DropDownStyle == ComboBoxStyle.DropDown)
            {
                Text = value.ToString() ?? string.Empty;
            }

            RaiseEditValueChanged();
        }
    }

    public sealed class NativeComboBoxEditProperties
    {
        private readonly NativeComboBoxEdit _owner;

        internal NativeComboBoxEditProperties(NativeComboBoxEdit owner)
        {
            _owner = owner;
        }

        public NativeAppearance Appearance => _owner.Appearance;

        /// <summary>Native item collection: Add / AddRange / Clear / Count / [i].</summary>
        public ComboBox.ObjectCollection Items => _owner.Items;

        public object? DataSource
        {
            get => _owner.DataSource;
            set => _owner.SetDataSource(value);
        }

        public string DisplayMember
        {
            get => _owner.DisplayMember;
            set => _owner.DisplayMember = value;
        }

        public string ValueMember
        {
            get => _owner.ValueMember;
            set => _owner.ValueMember = value;
        }

        public NativeTextEditStyle TextEditStyle
        {
            get => _owner.DropDownStyle == ComboBoxStyle.DropDownList
                ? NativeTextEditStyle.DisableTextEditor
                : NativeTextEditStyle.Standard;
            set => _owner.DropDownStyle = value == NativeTextEditStyle.Standard
                ? ComboBoxStyle.DropDown
                : ComboBoxStyle.DropDownList;
        }

        public bool ReadOnly
        {
            get => _owner.ReadOnly;
            set => _owner.ReadOnly = value;
        }

        /// <summary>Stored only; native ComboBox has no placeholder text.</summary>
        public string? NullText { get; set; }

        public string? NullValuePrompt
        {
            get => NullText;
            set => NullText = value;
        }

        public bool AutoHeight { get; set; } = true;
    }

    public class NativeComboBoxEdit : NativeComboBoxBase
    {
        public NativeComboBoxEdit()
        {
            // DevExpress ComboBoxEdit with DisableTextEditor is the norm in
            // this codebase; editable text is opt-in via TextEditStyle.
            DropDownStyle = ComboBoxStyle.DropDownList;
            Properties = new NativeComboBoxEditProperties(this);
        }

        public NativeComboBoxEditProperties Properties { get; }
    }

    public sealed class NativeLookUpEditProperties
    {
        private readonly NativeLookUpEdit _owner;

        internal NativeLookUpEditProperties(NativeLookUpEdit owner)
        {
            _owner = owner;
            Columns = new NativeLookUpColumnCollection();
        }

        public NativeAppearance Appearance => _owner.Appearance;
        public NativeLookUpColumnCollection Columns { get; }

        public object? DataSource
        {
            get => _owner.DataSource;
            set => _owner.SetDataSource(value);
        }

        public string DisplayMember
        {
            get => _owner.DisplayMember;
            set => _owner.DisplayMember = value;
        }

        public string ValueMember
        {
            get => _owner.ValueMember;
            set => _owner.ValueMember = value;
        }

        /// <summary>Stored only; native ComboBox has no placeholder text.</summary>
        public string? NullText { get; set; }

        public string? NullValuePrompt
        {
            get => NullText;
            set => NullText = value;
        }

        // Popup-grid options with no native equivalent: accepted and stored
        // so existing initializer code keeps compiling after the rename.
        public bool ShowHeader { get; set; } = true;

        /// <summary>Stored only; native ComboBox has no inner padding.</summary>
        public Padding Padding { get; set; }
        public bool AutoHeight { get; set; } = true;
        public bool ImmediatePopup { get; set; }
        public int AutoSearchColumnIndex { get; set; }
        public NativeBestFitMode BestFitMode { get; set; }
        public NativeSearchMode SearchMode { get; set; }

        public bool ReadOnly
        {
            get => _owner.ReadOnly;
            set => _owner.ReadOnly = value;
        }

        public NativeTextEditStyle TextEditStyle
        {
            get => _owner.DropDownStyle == ComboBoxStyle.DropDownList
                ? NativeTextEditStyle.DisableTextEditor
                : NativeTextEditStyle.Standard;
            set => _owner.DropDownStyle = value == NativeTextEditStyle.Standard
                ? ComboBoxStyle.DropDown
                : ComboBoxStyle.DropDownList;
        }

        /// <summary>Builds Columns from the data source item type.</summary>
        public void PopulateColumns()
        {
            Columns.Clear();
            Type? itemType = GetDataSourceItemType(DataSource);
            if (itemType == null)
            {
                return;
            }

            foreach (PropertyInfo property in itemType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetIndexParameters().Length == 0)
                {
                    Columns.Add(new NativeLookUpColumnInfo(property.Name));
                }
            }
        }

        private static Type? GetDataSourceItemType(object? dataSource)
        {
            if (dataSource == null)
            {
                return null;
            }

            Type type = dataSource.GetType();
            if (type.IsGenericType)
            {
                Type[] args = type.GetGenericArguments();
                if (args.Length == 1)
                {
                    return args[0];
                }
            }

            if (dataSource is IEnumerable enumerable)
            {
                foreach (object? item in enumerable)
                {
                    if (item != null)
                    {
                        return item.GetType();
                    }
                }
            }

            return null;
        }
    }

    public class NativeLookUpEdit : NativeComboBoxBase
    {
        public NativeLookUpEdit()
        {
            // Editable + type-ahead approximates DevExpress AutoFilter search.
            DropDownStyle = ComboBoxStyle.DropDown;
            // AutoComplete is an OLE call and throws ThreadStateException
            // off an STA thread; degrade to a plain editable combo there
            // instead of crashing the form that hosts this control.
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                AutoCompleteSource = AutoCompleteSource.ListItems;
            }
            Properties = new NativeLookUpEditProperties(this);
        }

        public NativeLookUpEditProperties Properties { get; }
    }

    /// <summary>SearchLookUpEdit is unused today; same native behaviour.</summary>
    public class NativeSearchLookUpEdit : NativeLookUpEdit
    {
    }

    // ---------------------------------------------------------------------
    // DateEdit
    // ---------------------------------------------------------------------

    public sealed class NativeDateEditProperties
    {
        private readonly NativeDateEdit _owner;

        internal NativeDateEditProperties(NativeDateEdit owner)
        {
            _owner = owner;
            DisplayFormat = new NativeDisplayFormat(() => _owner.ApplyDisplayFormat());
        }

        public NativeAppearance Appearance => _owner.Appearance;
        public NativeDisplayFormat DisplayFormat { get; }

        /// <summary>Stored only; native picker always shows the classic calendar.</summary>
        public NativeCalendarView CalendarView { get; set; }

        /// <summary>Value returned by DateTime/EditValue while empty.</summary>
        public DateTime NullDate
        {
            get => _owner.NullDate;
            set => _owner.NullDate = value;
        }

        public bool ShowToday { get; set; } = true;
        public bool AutoHeight { get; set; } = true;

        public bool ReadOnly
        {
            get => _owner.ReadOnly;
            set => _owner.ReadOnly = value;
        }

        /// <summary>Stored only; an empty date shows blank instead.</summary>
        public string? NullText { get; set; }
    }

    public class NativeDateEdit : DateTimePicker, INativeEditor
    {
        private bool _isNull = true;
        private bool _settingValue;
        private string? _toolTip;

        public NativeDateEdit()
        {
            Font = BrandTheme.BodyFont;
            Format = DateTimePickerFormat.Custom;
            CustomFormat = "yyyy-MM-dd";
            ShowUpDown = false;
            Appearance = new NativeAppearance(this);
            Properties = new NativeDateEditProperties(this);
            ApplyNullDisplay();
        }

        public NativeAppearance Appearance { get; }
        public NativeDateEditProperties Properties { get; }

        /// <summary>Stored only; native picker border cannot be restyled.</summary>
        public NativeBorderStyle BorderStyle { get; set; } = NativeBorderStyle.Default;

        /// <summary>Stored only; use Enabled to lock the editor.</summary>
        public bool ReadOnly { get; set; }

        internal DateTime NullDate { get; set; } = DateTime.MinValue;

        public string? ToolTip
        {
            get => _toolTip;
            set
            {
                _toolTip = value;
                NativeToolTip.Set(this, value);
            }
        }

        /// <summary>
        /// DevExpress DateTime: NullDate (DateTime.MinValue by default)
        /// while empty, so existing `== default` / `== DateTime.MinValue`
        /// checks keep working.
        /// </summary>
        public DateTime DateTime
        {
            get => _isNull ? NullDate : Value;
            set
            {
                if (value == default || value == NullDate)
                {
                    _isNull = true;
                    ApplyNullDisplay();
                    RaiseEditValueChanged();
                    return;
                }

                _isNull = false;
                _settingValue = true;
                try
                {
                    Value = ClampToPickerRange(value);
                }
                finally
                {
                    _settingValue = false;
                }

                ApplyNullDisplay();
                RaiseEditValueChanged();
            }
        }

        public object? EditValue
        {
            get => _isNull ? null : Value;
            set
            {
                if (value is DateTime dateTime)
                {
                    DateTime = dateTime;
                }
                else if (value == null)
                {
                    DateTime = NullDate;
                }
                else if (DateTime.TryParse(
                    Convert.ToString(value, CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out DateTime parsed))
                {
                    DateTime = parsed;
                }
            }
        }

        public event EventHandler? EditValueChanged;

        internal void ApplyDisplayFormat()
        {
            string format = Properties.DisplayFormat.FormatString;
            if (!string.IsNullOrEmpty(format))
            {
                Format = DateTimePickerFormat.Custom;
                CustomFormat = format;
                ApplyNullDisplay();
            }
        }

        protected override void OnValueChanged(EventArgs e)
        {
            base.OnValueChanged(e);
            if (_settingValue)
            {
                return;
            }

            // User picked/typed a date.
            _isNull = false;
            ApplyNullDisplay();
            RaiseEditValueChanged();
        }

        protected override void OnCloseUp(EventArgs e)
        {
            base.OnCloseUp(e);
            if (_isNull)
            {
                // Picking the already-displayed date fires no ValueChanged.
                _isNull = false;
                ApplyNullDisplay();
                RaiseEditValueChanged();
            }
        }

        private void RaiseEditValueChanged()
        {
            EditValueChanged?.Invoke(this, EventArgs.Empty);
        }

        private void ApplyNullDisplay()
        {
            // Blank display while null, like DevExpress NullText.
            CustomFormat = _isNull
                ? " "
                : (string.IsNullOrEmpty(Properties.DisplayFormat.FormatString)
                    ? "yyyy-MM-dd"
                    : Properties.DisplayFormat.FormatString);
        }

        private DateTime ClampToPickerRange(DateTime value)
        {
            if (value < MinDate)
            {
                return MinDate;
            }

            return value > MaxDate ? MaxDate : value;
        }
    }

    // ---------------------------------------------------------------------
    // SpinEdit
    // ---------------------------------------------------------------------

    public sealed class NativeSpinEditProperties
    {
        private readonly NativeSpinEdit _owner;

        internal NativeSpinEditProperties(NativeSpinEdit owner)
        {
            _owner = owner;
            DisplayFormat = new NativeDisplayFormat(() => _owner.ApplyDisplayFormat());
        }

        public NativeAppearance Appearance => _owner.Appearance;
        public NativeDisplayFormat DisplayFormat { get; }

        public decimal MinValue
        {
            get => _owner.Minimum;
            set => _owner.Minimum = value;
        }

        public decimal MaxValue
        {
            get => _owner.Maximum;
            set => _owner.Maximum = value;
        }

        public decimal Increment
        {
            get => _owner.Increment;
            set
            {
                _owner.Increment = value;
                _owner.InferDecimalPlaces();
            }
        }

        private bool _isFloatValue;

        public bool IsFloatValue
        {
            get => _isFloatValue;
            set
            {
                _isFloatValue = value;
                if (!value)
                {
                    _owner.DecimalPlaces = 0;
                }
                else
                {
                    _owner.InferDecimalPlaces();
                }
            }
        }

        public bool ReadOnly
        {
            get => _owner.ReadOnly;
            set => _owner.ReadOnly = value;
        }

        public bool AutoHeight { get; set; } = true;

        public string? NullValuePrompt { get; set; }
    }

    public class NativeSpinEdit : NumericUpDown, INativeEditor
    {
        private string? _toolTip;

        public NativeSpinEdit()
        {
            Font = BrandTheme.BodyFont;
            Minimum = 0m;
            Maximum = 1000000m;
            Increment = 1m;
            DecimalPlaces = 0;
            ThousandsSeparator = true;
            Appearance = new NativeAppearance(this);
            Properties = new NativeSpinEditProperties(this);
        }

        public NativeAppearance Appearance { get; }
        public NativeSpinEditProperties Properties { get; }

        // BorderStyle is inherited from UpDownBase (native enum):
        // BorderStyle = BorderStyle.None after migration.

        public string? ToolTip
        {
            get => _toolTip;
            set
            {
                _toolTip = value;
                NativeToolTip.Set(this, value);
            }
        }

        /// <summary>
        /// DevExpress Value: assignments outside Min/Max are clamped
        /// (native NumericUpDown.Value would throw). Hides the base
        /// property, so keep references typed as NativeSpinEdit.
        /// </summary>
        public new decimal Value
        {
            get => base.Value;
            set => base.Value = Math.Min(Maximum, Math.Max(Minimum, value));
        }

        public object? EditValue
        {
            get => Value;
            set => Value = NativeValueHelper.ToDecimal(value, Value);
        }

        public event EventHandler? EditValueChanged;

        protected override void OnValueChanged(EventArgs e)
        {
            base.OnValueChanged(e);
            EditValueChanged?.Invoke(this, EventArgs.Empty);
        }

        internal void ApplyDisplayFormat()
        {
            InferDecimalPlaces();
        }

        internal void InferDecimalPlaces()
        {
            int places = DecimalPlaces;

            string format = Properties.DisplayFormat.FormatString;
            if (format.Length == 2 && char.IsDigit(format[1]) &&
                (format[0] == 'n' || format[0] == 'c' || format[0] == 'p' || format[0] == 'f'))
            {
                // n2/c2/p2/f2 -> 2 places. Currency/percent symbols and the
                // percent x100 scaling have no native equivalent; see
                // EDITORS-MIGRATION.md (manual-check list).
                places = Math.Max(places, format[1] - '0');
                ThousandsSeparator = format[0] == 'n' || format[0] == 'c';
            }

            decimal increment = Increment;
            int incrementPlaces = 0;
            while (incrementPlaces < 10 && increment != Math.Truncate(increment))
            {
                increment *= 10m;
                incrementPlaces++;
            }

            if (Properties.IsFloatValue || incrementPlaces > 0)
            {
                places = Math.Max(places, incrementPlaces);
            }

            DecimalPlaces = Math.Min(places, 10);
        }
    }

    // ---------------------------------------------------------------------
    // CheckEdit
    // ---------------------------------------------------------------------

    public sealed class NativeCheckEditProperties
    {
        private readonly NativeCheckEdit _owner;

        internal NativeCheckEditProperties(NativeCheckEdit owner)
        {
            _owner = owner;
        }

        public NativeAppearance Appearance => _owner.Appearance;

        /// <summary>EditValue returned while checked (default: true).</summary>
        public object? ValueChecked { get; set; }

        /// <summary>EditValue returned while unchecked (default: false).</summary>
        public object? ValueUnchecked { get; set; }

        public bool ReadOnly
        {
            get => _owner.ReadOnly;
            set => _owner.ReadOnly = value;
        }

        public bool AutoHeight { get; set; } = true;
    }

    public class NativeCheckEdit : CheckBox, INativeEditor
    {
        private string? _toolTip;

        public NativeCheckEdit()
        {
            Font = BrandTheme.BodyFont;
            Appearance = new NativeAppearance(this);
            Properties = new NativeCheckEditProperties(this);
        }

        /// <summary>Hides CheckBox.Appearance (the Button/Normal enum).</summary>
        public new NativeAppearance Appearance { get; }
        public NativeCheckEditProperties Properties { get; }

        /// <summary>Stored only; use Enabled to lock the editor.</summary>
        public bool ReadOnly { get; set; }

        public NativeBorderStyle BorderStyle
        {
            get => FlatStyle == FlatStyle.Flat ? NativeBorderStyle.Flat : NativeBorderStyle.Default;
            set => FlatStyle = value == NativeBorderStyle.Default ? FlatStyle.Standard : FlatStyle.Flat;
        }

        public string? ToolTip
        {
            get => _toolTip;
            set
            {
                _toolTip = value;
                NativeToolTip.Set(this, value);
            }
        }

        /// <summary>DevExpress Caption alias for Text.</summary>
        public string Caption
        {
            get => Text;
            set => Text = value;
        }

        public object? EditValue
        {
            get => Checked
                ? Properties.ValueChecked ?? true
                : Properties.ValueUnchecked ?? false;
            set
            {
                if (value is bool flag)
                {
                    Checked = flag;
                }
                else if (NativeValueHelper.ValuesEqual(value, Properties.ValueChecked))
                {
                    Checked = true;
                }
                else if (NativeValueHelper.ValuesEqual(value, Properties.ValueUnchecked))
                {
                    Checked = false;
                }
            }
        }

        public event EventHandler? EditValueChanged;

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            EditValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // ---------------------------------------------------------------------
    // SimpleButton / LabelControl / PanelControl / ProgressBarControl
    // ---------------------------------------------------------------------

    public class NativeButton : Button
    {
        private string? _toolTip;

        public NativeButton()
        {
            Font = BrandTheme.TouchButtonFont;
            Appearance = new NativeAppearance(this, ApplyTextAlignment);
            // Commercial POS touch standard: never below 48px tall.
            MinimumSize = new System.Drawing.Size(0, 48);
        }

        public NativeAppearance Appearance { get; }

        /// <summary>DevExpress Caption alias for Text.</summary>
        public string Caption
        {
            get => Text;
            set => Text = value;
        }

        public NativeBorderStyle ButtonStyle
        {
            get => FlatStyle == FlatStyle.Flat ? NativeBorderStyle.Simple : NativeBorderStyle.Default;
            set
            {
                if (value == NativeBorderStyle.Default)
                {
                    FlatStyle = FlatStyle.Standard;
                }
                else
                {
                    FlatStyle = FlatStyle.Flat;
                    if (value == NativeBorderStyle.NoBorder || value == NativeBorderStyle.Simple)
                    {
                        FlatAppearance.BorderSize = 0;
                    }
                }
            }
        }

        /// <summary>Alias so BorderStyle = NativeBorderStyle.NoBorder also works.</summary>
        public NativeBorderStyle BorderStyle
        {
            get => ButtonStyle;
            set => ButtonStyle = value;
        }

        public bool AllowFocus
        {
            get => TabStop;
            set => TabStop = value;
        }

        public string? ToolTip
        {
            get => _toolTip;
            set
            {
                _toolTip = value;
                NativeToolTip.Set(this, value);
            }
        }

        private void ApplyTextAlignment()
        {
            TextAlign = NativeAlignment.ToContentAlignment(
                Appearance.TextOptions.HAlignment, Appearance.TextOptions.VAlignment);
        }
    }

    internal static class NativeAlignment
    {
        public static ContentAlignment ToContentAlignment(
            NativeHorzAlignment horizontal, NativeVertAlignment vertical)
        {
            int row = vertical switch
            {
                NativeVertAlignment.Top => 0,
                NativeVertAlignment.Bottom => 2,
                _ => 1 // Center / Default: vertically centered in the row
            };
            int column = horizontal switch
            {
                NativeHorzAlignment.Center => 1,
                NativeHorzAlignment.Far => 2,
                _ => 0
            };

            return (row, column) switch
            {
                (0, 0) => ContentAlignment.TopLeft,
                (0, 1) => ContentAlignment.TopCenter,
                (0, 2) => ContentAlignment.TopRight,
                (1, 0) => ContentAlignment.MiddleLeft,
                (1, 1) => ContentAlignment.MiddleCenter,
                (1, 2) => ContentAlignment.MiddleRight,
                (2, 0) => ContentAlignment.BottomLeft,
                (2, 1) => ContentAlignment.BottomCenter,
                _ => ContentAlignment.BottomRight
            };
        }
    }

    public class NativeLabel : Label
    {
        private NativeLabelAutoSizeMode _autoSizeMode = NativeLabelAutoSizeMode.Default;
        private string? _toolTip;

        public NativeLabel()
        {
            Font = BrandTheme.BodyFont;
            // Labels sit in Dock=Fill table cells; center vertically.
            TextAlign = ContentAlignment.MiddleLeft;
            Appearance = new NativeAppearance(this, ApplyTextAlignment);
        }

        public NativeAppearance Appearance { get; }

        /// <summary>DevExpress Caption alias for Text.</summary>
        public string Caption
        {
            get => Text;
            set => Text = value;
        }

        public NativeLabelAutoSizeMode AutoSizeMode
        {
            get => _autoSizeMode;
            set
            {
                _autoSizeMode = value;
                AutoSize = value != NativeLabelAutoSizeMode.None;
            }
        }

        public string? ToolTip
        {
            get => _toolTip;
            set
            {
                _toolTip = value;
                NativeToolTip.Set(this, value);
            }
        }

        private void ApplyTextAlignment()
        {
            TextAlign = NativeAlignment.ToContentAlignment(
                Appearance.TextOptions.HAlignment, Appearance.TextOptions.VAlignment);
        }
    }

    public class NativePanel : Panel
    {
        private string? _toolTip;

        public NativePanel()
        {
            Appearance = new NativeAppearance(this);
        }

        public NativeAppearance Appearance { get; }

        public string? ToolTip
        {
            get => _toolTip;
            set
            {
                _toolTip = value;
                NativeToolTip.Set(this, value);
            }
        }
    }

    public sealed class NativeProgressBarProperties
    {
        private readonly NativeProgressBar _owner;

        internal NativeProgressBarProperties(NativeProgressBar owner)
        {
            _owner = owner;
        }

        public NativeAppearance Appearance => _owner.Appearance;

        public int Minimum
        {
            get => _owner.Minimum;
            set => _owner.Minimum = value;
        }

        public int Maximum
        {
            get => _owner.Maximum;
            set => _owner.Maximum = value;
        }

        public bool ShowTitle { get; set; }
    }

    public class NativeProgressBar : ProgressBar, INativeEditor
    {
        public NativeProgressBar()
        {
            Appearance = new NativeAppearance(this);
            Properties = new NativeProgressBarProperties(this);
        }

        public NativeAppearance Appearance { get; }
        public NativeProgressBarProperties Properties { get; }

        /// <summary>DevExpress Position alias for Value (clamped).</summary>
        public int Position
        {
            get => Value;
            set
            {
                Value = Math.Min(Maximum, Math.Max(Minimum, value));
                RaiseEditValueChanged();
            }
        }

        public object? EditValue
        {
            get => Value;
            set => Position = (int)NativeValueHelper.ToDecimal(value, Value);
        }

        public event EventHandler? EditValueChanged;

        internal void RaiseEditValueChanged()
        {
            EditValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// DevExpress ColorEdit stand-in: a button showing the current color
    /// as its background and hex text; click opens the native ColorDialog.
    /// </summary>
    public class NativeColorEdit : Button, INativeEditor
    {
        private Color _color = Color.White;

        public NativeColorEdit()
        {
            Font = BrandTheme.BodyFont;
            FlatStyle = FlatStyle.Flat;
            TextAlign = ContentAlignment.MiddleCenter;
            Click += OnClick;
            ApplyColor();
        }

        public Color Color
        {
            get => _color;
            set
            {
                if (_color == value)
                {
                    return;
                }

                _color = value;
                ApplyColor();
                EditValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public object? EditValue
        {
            get => _color;
            set
            {
                if (value is Color color)
                {
                    Color = color;
                }
            }
        }

        public event EventHandler? EditValueChanged;

        private void ApplyColor()
        {
            BackColor = _color;
            double luminance = (0.299 * _color.R) + (0.587 * _color.G) + (0.114 * _color.B);
            ForeColor = luminance > 150 ? Color.Black : Color.White;
            Text = $"#{_color.R:X2}{_color.G:X2}{_color.B:X2}";
        }

        private void OnClick(object? sender, EventArgs e)
        {
            using var dialog = new ColorDialog { Color = _color, FullOpen = true };
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
            {
                Color = dialog.Color;
            }
        }
    }
}
