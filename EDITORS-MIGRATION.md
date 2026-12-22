# DevExpress Editors → Native WinForms Migration

**Status: complete (2026-12).** All editors, grids, shell, chart and
reports run on native controls; the DevExpress package reference and
local NuGet feed were removed and DX1001 no longer occurs. The mapping
below is kept as the record of how each control was replaced.

Goal: completely free UI — no DevExpress license. This chunk covers
`DevExpress.XtraEditors` only (grid/report/bar chunks are separate).
Wrapper controls live in `src/MMNextPOS.WinForms/NativeEditors.cs`
(namespace `MMNextPOS.WinForms`, so no new `using` is needed) and mimic
the DevExpress API surface actually used in this codebase, so migrating
a form is mostly search/replace. No existing form has been edited yet.

## Inventory (2026-12-22)

Scope: `src/MMNextPOS.WinForms/*.cs` (104 files, `Reports/` excluded).
94 files have `using DevExpress.XtraEditors;`.

| Control | Occurrences | `new X` | Files | Native replacement |
|---|---|---|---|---|
| TextEdit | 283 | 144 | 47 | `NativeTextEdit : TextBox` |
| LabelControl | 242 | 139 | 59 | `NativeLabel : Label` |
| SimpleButton | 157 | 80 | 28 | `NativeButton : Button` |
| SpinEdit | 122 | 61 | 32 | `NativeSpinEdit : NumericUpDown` |
| CheckEdit | 104 | 52 | 30 | `NativeCheckEdit : CheckBox` |
| PanelControl | 102 | 83 | 27 | `NativePanel : Panel` |
| LookUpEdit | 82 | 40 | 19 | `NativeLookUpEdit : ComboBox` |
| MemoEdit | 68 | 35 | 31 | `NativeMemoEdit : TextBox` (multiline) |
| DateEdit | 61 | 29 | 23 | `NativeDateEdit : DateTimePicker` |
| ComboBoxEdit | 60 | 22 | 22 | `NativeComboBoxEdit : ComboBox` |
| ProgressBarControl | 4 | 2 | 2 | `NativeProgressBar : ProgressBar` |

Not used at all (0 occurrences): SearchLookUpEdit, GridLookUpEdit,
RadioGroup, ToggleSwitch, PictureEdit, ButtonEdit, CheckedComboBoxEdit,
ImageComboBoxEdit, ListBoxControl, CheckedListBoxControl,
HyperlinkLabelControl, GroupControl, SeparatorControl, TokenEdit,
CalcEdit, TimeEdit, ColorPickEdit, TrackBarControl.
`RepositoryItemSpinEdit` appears 6× — that is grid in-cell editing and
belongs to the grid chunk.

### Properties / members actually used

- Object initializers are the dominant style, e.g.
  `new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } }`
  (Dock in ~143/144 TextEdits, Properties in 137/144).
- `Properties = { … }` keys: MaxLength 156, AutoHeight 76,
  MinValue/MaxValue 61 each, NullText 40, DisplayMember/ValueMember 37
  each, ValueChecked/ValueUnchecked 32 each, SearchMode 32, ShowHeader
  29, BestFitMode 27, Increment 24, IsFloatValue 23, CalendarView 18,
  TextEditStyle 18, DisplayFormat{FormatString,FormatType} 13,
  NullValuePrompt 12, PasswordChar 10, Padding 9,
  NullValuePromptShowForEmptyValue 7, UseSystemPasswordChar 6,
  NullDate 6, AutoSearchColumnIndex 5, ReadOnly 3, CharacterCasing 2.
- `Properties.X` after construction: Columns 52, DataSource 32, Items 27
  (`AddRange` 16, `Add` 2, `Clear`, `Count`, `[i]`), DisplayFormat 10,
  DisplayMember/ValueMember 5 each, Appearance.BorderColor 2,
  PopulateColumns 1. `Properties.Columns["Id"].Visible = false` is used
  for columns never added explicitly (DevExpress auto-populates).
- Members: Text ~640, EditValue 188 (113 assignments), Value 182
  (SpinEdit, incl. casts `(int)_edit.Value`), Checked 101, DateTime 52
  (incl. `== default` / `== DateTime.MinValue` null checks),
  SelectedIndex 16, SelectedItem 4, ToolTip 10, Appearance.ForeColor /
  BackColor / TextOptions.HAlignment, AutoSizeMode 127 (labels),
  BorderStyle 79 (panels, `BorderStyles.NoBorder`), ButtonStyle 5.
- Events: Click 100, EditValueChanged 95, KeyDown 8,
  SelectedIndexChanged 3, TextChanged 2, CheckedChanged 1.
  No Validating/Validated/ButtonClick/Popup usage.

## Property mapping

| DevExpress | Native wrapper | Notes |
|---|---|---|
| `EditValue` (get/set) | `EditValue` on every editor (`INativeEditor`) | Text/Memo: string; Combo: selected item or text; LookUp: ValueMember value; Date: `DateTime?` (null when empty); Spin: decimal; Check: ValueChecked/Unchecked or bool |
| `EditValueChanged` | `EditValueChanged` (`EventHandler`) | Fires on TextChanged / SelectedIndexChanged / ValueChanged / CheckedChanged |
| `Properties.MaxLength/PasswordChar/UseSystemPasswordChar/ReadOnly/CharacterCasing` | same names → TextBox props | |
| `Properties.NullValuePrompt` | same name → `PlaceholderText` | Text/Memo only |
| `Properties.Items.AddRange/Add/Clear/Count/[i]` | same → `ComboBox.ObjectCollection` | |
| `Properties.DataSource/DisplayMember/ValueMember` | same → ComboBox props | Setting DataSource does **not** auto-select row 0; a pending EditValue is applied when data arrives |
| `Properties.Columns.Add(new LookUpColumnInfo(f,c))`, `Columns["Id"].Visible`, `PopulateColumns()` | `NativeLookUpColumnInfo`, same collection API | Metadata only — native dropdown is single-column (DisplayMember) with type-ahead autocomplete. Unknown column names auto-create instead of throwing |
| `Properties.TextEditStyle = DisableTextEditor` | `NativeTextEditStyle.DisableTextEditor` → `DropDownStyle.DropDownList` | Combo defaults to DropDownList, LookUp to editable DropDown + SuggestAppend |
| `Properties.MinValue/MaxValue/Increment/IsFloatValue` | same → NumericUpDown Minimum/Maximum/Increment/DecimalPlaces | `Value` setter clamps instead of throwing (hides base `Value` — keep references typed `NativeSpinEdit`) |
| `Properties.DisplayFormat.FormatString` "n2"/"c2"/"p2"/"n6" | derives DecimalPlaces + ThousandsSeparator | ⚠️ No currency symbol; "p2" does **not** scale ×100 (see manual checks) |
| `DateEdit.DateTime`, `Properties.NullDate`, `CalendarView`, DisplayFormat "yyyy-MM-dd" | `DateTime` (NullDate/MinValue while empty, blank display), same Properties names | Default format `yyyy-MM-dd` |
| `CheckEdit.Checked`, `Properties.ValueChecked/ValueUnchecked` | same | EditValue returns the configured checked/unchecked objects |
| `SimpleButton.Text/Click/ToolTip/ButtonStyle`, `Appearance.BackColor/ForeColor` | same names; colored button becomes FlatStyle.Flat, border 0 | `Caption` alias added |
| `LabelControl.AutoSizeMode`, `Appearance.TextOptions.HAlignment`, `Appearance.ForeColor` | `NativeLabelAutoSizeMode`, `NativeHorzAlignment` → TextAlign (vertically centered) | `Caption` alias added |
| `PanelControl.BorderStyle = BorderStyles.NoBorder` | `BorderStyle = BorderStyle.None` | Native Panel enum |
| `ProgressBarControl` | `NativeProgressBar`, `Position` alias for Value | |
| `Properties.AutoHeight/ShowHeader/BestFitMode/SearchMode/ImmediatePopup/AutoSearchColumnIndex/CalendarView/NullText` (combo/lookup/date), `Appearance.BorderColor`, combo/date/check `ReadOnly` | accepted and stored, no visual effect | Keeps initializers compiling; use `Enabled=false` to lock combo/date/check |

## Search/replace rules (per form)

Type renames (word-boundary): `TextEdit→NativeTextEdit`,
`MemoEdit→NativeMemoEdit`, `ComboBoxEdit→NativeComboBoxEdit`,
`LookUpEdit→NativeLookUpEdit`, `DateEdit→NativeDateEdit`,
`SpinEdit→NativeSpinEdit`, `CheckEdit→NativeCheckEdit`,
`SimpleButton→NativeButton`, `LabelControl→NativeLabel`,
`PanelControl→NativePanel`, `ProgressBarControl→NativeProgressBar`,
`LookUpColumnInfo→NativeLookUpColumnInfo`.
Careful: rename `SearchLookUpEdit`/`GridLookUpEdit`/`RepositoryItemSpinEdit`
first if they ever appear, so the shorter names don't match inside them.

Enum rewrites (the only non-mechanical part):

| Find | Replace |
|---|---|
| `DevExpress.Utils.HorzAlignment.` / `HorzAlignment.` | `NativeHorzAlignment.` |
| `LabelAutoSizeMode.` | `NativeLabelAutoSizeMode.` |
| `DevExpress.XtraEditors.Controls.TextEditStyles.` | `NativeTextEditStyle.` |
| `DevExpress.XtraEditors.Repository.CalendarView.` | `NativeCalendarView.` |
| `DevExpress.XtraEditors.Controls.BestFitMode.` / `BestFitMode.` | `NativeBestFitMode.` |
| `DevExpress.XtraEditors.Controls.SearchMode.` / `SearchMode.` | `NativeSearchMode.` |
| `DevExpress.Utils.FormatType.` | `NativeFormatType.` |
| `BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder` on Panel/Text/Memo/Label/Spin | `BorderStyle = BorderStyle.None` |
| `ButtonStyle = …BorderStyles.Simple` / `BorderStyles.NoBorder` on Button/Check/Combo/LookUp/Date | `ButtonStyle = NativeBorderStyle.Simple` / `BorderStyle = NativeBorderStyle.NoBorder` |

Then delete `using DevExpress.XtraEditors;` (and
`DevExpress.XtraEditors.Controls/Repository`, `DevExpress.Utils` if
nothing else in the file needs them) once the file's grid/report usage
is also migrated.

## Manual-check list (behaviour differences)

1. **Percent/currency spin formats**: `p2` (discount/tax rates) shows
   `0.05`, not `5.00%`; `c2` shows no currency symbol. Decide per form:
   store percent as 5 instead of 0.05, or add a "%"/currency label.
2. **LookUp popup** is single-column (DisplayMember) + type-ahead, not
   the multi-column grid (Name/Phone, Name/SKU/Barcode). Check
   NewSale/LiveSale product & customer pickers for usability; consider
   a search dialog later if SKU/barcode picking suffers.
3. **NullText placeholders** on Combo/LookUp/Date are stored, not shown
   (native controls have no placeholder); empty date shows blank.
4. **SpinEdit typed input**: EditValueChanged fires on leave/Enter,
   not per keystroke — ValidateForm-on-change still works, just later.
5. **TextEdit EditValue** returns `""` when blank, never null.
6. **Appearance.BorderColor** (red border on invalid time entry) is
   stored only; use ForeColor/BackColor for validation highlighting.
7. Heights: native editors keep explicit/Dock height (AutoHeight is a
   no-op); check row heights in TableLayoutPanels after migrating.

## Recommended migration order

Migrate **form by form** (a file is only free when all its DevExpress
usings are gone), not control-type by control-type. Within a form:
labels/panels/buttons → text/memo/check → spin/date → combo → lookup.

1. Simple CRUD edit forms first (Category, Unit, Tax, Currency,
   Location, Group, Language, ExpenseType, Discount…): mostly
   Text/Spin/Check/Label, proves the wrappers with low risk.
2. Remaining edit forms with combos/dates (Company, Customer, Supplier,
   Product, User, settings forms incl. Login/ChangePassword).
3. List pages / filter bars (ComboBoxEdit + DateEdit filters) — after
   or together with the grid chunk, since ListPage hosts the grid.
4. Lookup-heavy transactional forms last (Payment, Purchase/Sale
   returns, StockEntry/Issue/Adjustment/Movement/Transfer, Outstanding,
   Expense, JournalVoucher), then NewSale/LiveSale (POS-critical,
   product/customer lookup + progress bar) with manual testing.
5. Finally: remove `DevExpress.Win` / `DevExpress.Win.Design` package
   references once grid, bars, reports and editors are all migrated;
   DX1000/DX1001 disappear with them.

## Verification for this chunk

- `NativeEditors.cs` compiles standalone (net8.0-windows, nullable,
  TreatWarningsAsErrors) together with a smoke file exercising the
  exact initializer/EditValue/Properties idioms found in the forms:
  0 warnings, 0 errors.
- Full WinForms project build: no C# errors from `NativeEditors.cs`;
  the only remaining error is the pre-existing DevExpress license
  error DX1001 (expected until DevExpress is fully removed).
