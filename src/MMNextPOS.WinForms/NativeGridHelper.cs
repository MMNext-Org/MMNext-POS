using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Helpers for the native (free) DataGridView that replaced the DevExpress
    /// GridControl/GridView in <see cref="ListPage{T, TService}"/>.
    ///
    /// Behaviour notes vs. DevExpress GridView:
    /// - Header-click sorting is preserved via <see cref="SortableBindingList{T}"/>
    ///   (a plain List&lt;T&gt; data source does not sort in DataGridView).
    /// - Boolean columns render as check boxes, numeric columns right-align,
    ///   matching the DevExpress defaults.
    /// - Lost: grouping (was hidden/disabled), column-chooser and auto-filter row
    ///   (neither was enabled), DevExpress skins/themes, and best-fit context menu.
    ///   Search/date/status filtering is unchanged: it happens in ListPage before
    ///   binding, not in the grid.
    /// </summary>
    public static class NativeGridHelper
    {
        /// <summary>Creates a read-only, single full-row-select list grid.</summary>
        public static DataGridView CreateListGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                ReadOnly = true,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeColumns = true
            };
            BrandTheme.StyleGrid(grid);
            EnableDoubleBuffering(grid);
            EnableRowHover(grid);
            return grid;
        }

        // DataGridView.DoubleBuffered is protected; reflection is the
        // standard way to stop flicker on resize/scroll.
        private static void EnableDoubleBuffering(DataGridView grid)
        {
            typeof(DataGridView)
                .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(grid, true);
        }

        /// <summary>Soft palette tint on the row under the mouse (selection still wins).</summary>
        private static void EnableRowHover(DataGridView grid)
        {
            var hoverRow = -1;
            grid.MouseMove += (s, e) =>
            {
                var hit = grid.HitTest(e.X, e.Y);
                var row = hit.Type == DataGridViewHitTestType.Cell ? hit.RowIndex : -1;
                if (row == hoverRow) return;
                var previous = hoverRow;
                hoverRow = row;
                if (previous >= 0 && previous < grid.Rows.Count) grid.InvalidateRow(previous);
                if (hoverRow >= 0 && hoverRow < grid.Rows.Count) grid.InvalidateRow(hoverRow);
                grid.Cursor = hit.Type == DataGridViewHitTestType.ColumnHeader
                    ? Cursors.Hand
                    : Cursors.Default;
            };
            grid.MouseLeave += (s, e) =>
            {
                var previous = hoverRow;
                hoverRow = -1;
                if (previous >= 0 && previous < grid.Rows.Count) grid.InvalidateRow(previous);
            };
            grid.RowPrePaint += (s, e) =>
            {
                if (e.RowIndex != hoverRow) return;
                if ((e.State & DataGridViewElementStates.Selected) != 0) return;
                using var brush = new SolidBrush(
                    BrandTheme.Blend(BrandTheme.Surface, BrandTheme.Selection, 0.5));
                e.Graphics.FillRectangle(brush, e.RowBounds);
                e.PaintCells(e.RowBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.Background);
                e.Handled = true;
            };
            // Accent bar on the selected row so the current record is
            // obvious even when the selection tint is subtle.
            grid.RowPostPaint += (s, e) =>
            {
                if ((e.State & DataGridViewElementStates.Selected) == 0) return;
                using var accent = new SolidBrush(BrandTheme.Accent);
                e.Graphics.FillRectangle(accent,
                    new Rectangle(e.RowBounds.X, e.RowBounds.Y + 6, 4, e.RowBounds.Height - 12));
            };
        }

        /// <summary>
        /// Post-processes columns added by a derived page's ConfigureColumns:
        /// swaps bool columns for check-box columns, right-aligns numerics and
        /// enables header-click sorting on every column.
        /// </summary>
        public static void FinalizeColumns<T>(DataGridView grid)
        {
            for (int i = 0; i < grid.Columns.Count; i++)
            {
                var column = grid.Columns[i];
                column.SortMode = DataGridViewColumnSortMode.Automatic;

                var property = string.IsNullOrEmpty(column.DataPropertyName)
                    ? null
                    : typeof(T).GetProperty(column.DataPropertyName);
                if (property == null) continue;

                var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (type == typeof(bool) && column is not DataGridViewCheckBoxColumn)
                {
                    var checkColumn = new DataGridViewCheckBoxColumn
                    {
                        Name = column.Name,
                        DataPropertyName = column.DataPropertyName,
                        HeaderText = column.HeaderText,
                        Width = column.Width,
                        Visible = column.Visible,
                        DisplayIndex = column.DisplayIndex,
                        SortMode = DataGridViewColumnSortMode.Automatic,
                        ThreeState = false
                    };
                    checkColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    grid.Columns.RemoveAt(i);
                    grid.Columns.Insert(i, checkColumn);
                }
                else if (IsNumeric(type))
                {
                    column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                }
            }
        }

        /// <summary>
        /// Equivalent of DevExpress GridView.BestFitColumns(), clamped so long
        /// text columns (notes/descriptions) do not push everything off-screen.
        /// </summary>
        public static void BestFitColumns(DataGridView grid, int minWidth = 56, int maxWidth = 360)
        {
            if (grid.Columns.Count == 0) return;
            grid.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.DisplayedCells);
            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (column.Width < minWidth) column.Width = minWidth;
                if (column.Width > maxWidth) column.Width = maxWidth;
            }
        }


        /// <summary>
        /// Creates an editable detail grid (sale/stock lines): single-row
        /// select, no add/delete rows, alternating rows. Columns added via
        /// <see cref="TextColumn"/> are read-only unless
        /// <see cref="MakeEditable"/> is applied. Parse errors in numeric
        /// cells are swallowed (the cell reverts) instead of showing the
        /// default DataGridView error dialog, matching the old spin-editor
        /// behaviour of rejecting invalid input.
        /// </summary>
        public static DataGridView CreateEditableGrid()
        {
            var grid = CreateListGrid();
            grid.ReadOnly = false;
            grid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
            grid.DataError += (sender, e) => { e.ThrowException = false; };
            return grid;
        }

        /// <summary>Marks a column editable (others stay read-only).</summary>
        public static DataGridViewTextBoxColumn MakeEditable(DataGridViewTextBoxColumn column)
        {
            column.ReadOnly = false;
            return column;
        }

        /// <summary>Creates a sortable text column (Name = field name).</summary>
        public static DataGridViewTextBoxColumn TextColumn(string fieldName, string caption, int width, string? format = null)
        {
            var column = new DataGridViewTextBoxColumn
            {
                Name = fieldName,
                DataPropertyName = fieldName,
                HeaderText = caption,
                Width = width,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.Automatic
            };
            if (format != null) column.DefaultCellStyle.Format = format;
            return column;
        }

        /// <summary>
        /// Native equivalent of DevExpress GridView.PopulateColumns() + binding,
        /// used by the dashboard pages that bind anonymous-type rows: one column
        /// per public property (declaration order, header = property name, as
        /// PopulateColumns captioned them), check boxes for bools, right-aligned
        /// numerics, "C2" for the named currency fields, header-click sorting via
        /// <see cref="SortableBindingList{T}"/>.
        /// </summary>
        public static void BindAutoColumns(DataGridView grid, IEnumerable data, params string[] currencyFields)
        {
            var items = data.Cast<object>().ToList();
            var elementType = GetElementType(data.GetType()) ?? items.FirstOrDefault()?.GetType();

            grid.DataSource = null;
            grid.Columns.Clear();
            if (elementType == null) return;

            foreach (var property in elementType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                         .Where(prop => prop.CanRead && prop.GetIndexParameters().Length == 0))
            {
                var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                DataGridViewColumn column = type == typeof(bool)
                    ? new DataGridViewCheckBoxColumn { ThreeState = false }
                    : new DataGridViewTextBoxColumn();
                column.Name = property.Name;
                column.DataPropertyName = property.Name;
                column.HeaderText = property.Name;
                column.SortMode = DataGridViewColumnSortMode.Automatic;
                if (type == typeof(bool))
                    column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                else if (IsNumeric(type))
                    column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                if (currencyFields.Contains(property.Name))
                    column.DefaultCellStyle.Format = "C2";
                grid.Columns.Add(column);
            }

            var typedItems = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType))!;
            foreach (var item in items) typedItems.Add(item);
            grid.DataSource = Activator.CreateInstance(
                typeof(SortableBindingList<>).MakeGenericType(elementType), typedItems);
        }

        private static Type? GetElementType(Type type)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                return type.GetGenericArguments()[0];
            return type.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                .Select(i => i.GetGenericArguments()[0])
                .FirstOrDefault();
        }

        private static bool IsNumeric(Type type) =>
            type == typeof(byte) || type == typeof(short) || type == typeof(int) ||
            type == typeof(long) || type == typeof(float) || type == typeof(double) ||
            type == typeof(decimal);
    }

    /// <summary>
    /// BindingList that supports DataGridView header-click sorting (IBindingList),
    /// restoring the sort behaviour DevExpress GridView provided over a List&lt;T&gt;.
    /// Sorting is single-column, in-memory, by the bound property's IComparable value.
    /// </summary>
    public sealed class SortableBindingList<T> : BindingList<T>
    {
        private bool _isSorted;
        private ListSortDirection _sortDirection;
        private PropertyDescriptor? _sortProperty;

        public SortableBindingList(IEnumerable<T> items)
            : base(items?.ToList() ?? new List<T>())
        {
        }

        protected override bool SupportsSortingCore => true;
        protected override bool IsSortedCore => _isSorted;
        protected override ListSortDirection SortDirectionCore => _sortDirection;
        protected override PropertyDescriptor? SortPropertyCore => _sortProperty;

        protected override void ApplySortCore(PropertyDescriptor prop, ListSortDirection direction)
        {
            if (Items is not List<T> list) return;

            list.Sort((x, y) =>
            {
                var xValue = prop.GetValue(x);
                var yValue = prop.GetValue(y);
                int result = CompareValues(xValue, yValue);
                return direction == ListSortDirection.Ascending ? result : -result;
            });

            _sortProperty = prop;
            _sortDirection = direction;
            _isSorted = true;
            OnListChanged(new ListChangedEventArgs(ListChangedType.Reset, -1));
        }

        protected override void RemoveSortCore()
        {
            _isSorted = false;
            _sortProperty = null;
        }

        private static int CompareValues(object? x, object? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x == null) return -1;
            if (y == null) return 1;
            if (x is IComparable comparable) return comparable.CompareTo(y);
            return string.Compare(x.ToString(), y.ToString(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
