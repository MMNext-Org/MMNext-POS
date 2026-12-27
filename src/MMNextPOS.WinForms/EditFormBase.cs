using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;


namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Base class for edit forms with standard OK/Cancel buttons and validation.
    /// Inherits from AsyncFormBase to get async helpers, ShowInfo, ShowError, ShowConfirm, SetWaitCursor, etc.
    /// </summary>
    public abstract class EditFormBase : AsyncFormBase
    {
        protected Button _okButton = null!;
        protected Button _cancelButton = null!;
        protected Panel _buttonPanel = null!;

        /// <summary>
        /// Scrollable content container added above the button panel. Derived forms
        /// should add their controls to this panel so they never get covered by
        /// the bottom button bar.
        /// </summary>
        protected Panel ContentPanel { get; private set; } = null!;

        private readonly ErrorProvider _errorProvider = new();
        private readonly HashSet<Control> _controlsWithErrors = new();

        protected EditFormBase()
        {
            InitializeBaseComponents();
        }

        protected virtual void InitializeBaseComponents()
        {
            _okButton = new Button
            {
                Text = "✓ Save",
                // No preset DialogResult: a preset OK closed the modal on
                // click, before async-save forms (stock entry/issue/
                // adjustment/movement) had finished saving.
                Width = 170,
                Height = 52,
                Margin = new Padding(8, 2, 2, 2),
                Font = BrandTheme.TouchButtonFont
            };
            BrandTheme.StylePrimaryButton(_okButton);
            _okButton.Click += (s, e) => { if (ValidateForm() && CloseOnSaveClick) DialogResult = DialogResult.OK; };

            _cancelButton = new Button
            {
                Text = "Cancel",
                DialogResult = DialogResult.Cancel,
                Width = 150,
                Height = 52,
                Margin = new Padding(8, 2, 2, 2)
            };
            _cancelButton.Font = BrandTheme.TouchButtonFont;
            BrandTheme.StyleGhostButton(_cancelButton);

            // Scrollable content panel – docked Fill so derived content fills the
            // area above the button panel.
            ContentPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = BrandTheme.Surface,
                AutoScroll = true
            };

            // Button panel docked to the bottom; added AFTER ContentPanel so it
            // stays on top and is never covered by derived content.
            _buttonPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 76,
                BorderStyle = BorderStyle.None,
                BackColor = BrandTheme.Cream
            };
            // Hairline above the button bar.
            _buttonPanel.Controls.Add(new Panel
            {
                Dock = DockStyle.Top,
                Height = 2,
                BackColor = BrandTheme.Blend(BrandTheme.Accent, BrandTheme.Border, 0.45)
            });

            // Right-aligned flow layout for OK/Cancel buttons (DPI/localization resilient).
            var buttonFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                AutoSize = true,
                Padding = new Padding(10, 8, 10, 8)
            };
            buttonFlow.Controls.Add(_cancelButton);
            buttonFlow.Controls.Add(_okButton);
            _buttonPanel.Controls.Add(buttonFlow);

            // Cream frame around the surface content area.
            Padding = new Padding(12, 12, 12, 0);
            Controls.Add(ContentPanel);
            Controls.Add(_buttonPanel);

            // Wire standard accept/cancel buttons.
            AcceptButton = _okButton;
            CancelButton = _cancelButton;
        }

        /// <summary>
        /// Sets a field-level error shown via the shared ErrorProvider.
        /// </summary>
        protected void SetFieldError(Control control, string errorText)
        {
            if (string.IsNullOrEmpty(errorText))
            {
                _errorProvider.SetError(control, string.Empty);
                _controlsWithErrors.Remove(control);
            }
            else
            {
                _errorProvider.SetError(control, errorText);
                _controlsWithErrors.Add(control);
            }
        }

        /// <summary>
        /// Clears all field-level errors from the shared ErrorProvider.
        /// </summary>
        protected void ClearErrors()
        {
            foreach (var control in _controlsWithErrors)
                _errorProvider.SetError(control, string.Empty);
            _controlsWithErrors.Clear();
        }

        /// <summary>
        /// True (default): clicking Save closes with DialogResult.OK once
        /// validation passes and the caller persists the entity. Forms that
        /// save asynchronously themselves override this to false and set
        /// DialogResult.OK only after the save succeeds, so a failed save
        /// keeps the form open with the user's input intact.
        /// </summary>
        protected virtual bool CloseOnSaveClick => true;

        /// <summary>
        /// Validates the form. Override in derived classes.
        /// </summary>
        protected override bool ValidateForm()
        {
            return true;
        }

        /// <summary>
        /// Loads entity data into form controls. Override in derived classes.
        /// </summary>
        public override void LoadEntityData(object entity)
        {
            // Default implementation does nothing
        }

        /// <summary>
        /// Saves form data to entity. Override in derived classes.
        /// </summary>
        public override void SaveEntityData(object entity)
        {
            // Default implementation does nothing
        }
    }
}
