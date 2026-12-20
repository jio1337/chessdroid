namespace ChessDroid.Views
{
    /// <summary>The Analyze button's dialog: "Analyzing N moves. Engine depth:" with Analyze / Cancel.</summary>
    internal static class AnalyzeDepthDialog
    {
        /// <summary>Asks for the review's engine depth; -1 when cancelled.</summary>
        public static int Ask(IWin32Window owner, int moveCount, int defaultDepth, bool isDark)
        {
            Color bg    = isDark ? Color.FromArgb(30, 30, 30) : SystemColors.Control;
            Color fg    = isDark ? Color.White                 : Color.Black;
            Color btnBg = isDark ? Color.FromArgb(55, 55, 55) : SystemColors.ButtonFace;

            using var fnt = new Font("Segoe UI", 9f);

            // Layout constants
            const int pad  = 10;
            const int btnH = 24;
            const int w    = 258;

            using var dlg = new Form
            {
                Text            = "Analyze Game",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition   = FormStartPosition.CenterParent,
                MinimizeBox     = false,
                MaximizeBox     = false,
                ShowInTaskbar   = false,
                ClientSize      = new Size(w, 95),
                BackColor       = bg,
                ForeColor       = fg,
                Font            = fnt,
            };

            var lblInfo = new Label
            {
                Text      = $"Analyzing {moveCount} moves. Engine depth:",
                AutoSize  = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Bounds    = new Rectangle(pad, 10, w - pad * 2, 18),
                ForeColor = fg,
                BackColor = Color.Transparent,
            };

            var numDepth = new NumericUpDown
            {
                Minimum   = 1,
                Maximum   = 40,
                Value     = Math.Clamp(defaultDepth, 1, 40),
                Bounds    = new Rectangle((w - 68) / 2, 32, 68, 22),
                BackColor = isDark ? Color.FromArgb(45, 45, 45) : SystemColors.Window,
                ForeColor = fg,
            };

            int btnW = (w - pad * 2 - 8) / 2;  // two equal buttons with a small gap
            var btnOk = new Button
            {
                Text         = "Analyze",
                DialogResult = DialogResult.OK,
                Bounds       = new Rectangle(pad, 95 - pad - btnH, btnW, btnH),
                BackColor    = btnBg,
                ForeColor    = fg,
                FlatStyle    = FlatStyle.Flat,
            };
            var btnCancel = new Button
            {
                Text         = "Cancel",
                DialogResult = DialogResult.Cancel,
                Bounds       = new Rectangle(pad + btnW + 8, 95 - pad - btnH, btnW, btnH),
                BackColor    = btnBg,
                ForeColor    = fg,
                FlatStyle    = FlatStyle.Flat,
            };

            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnCancel;
            dlg.Controls.AddRange([lblInfo, numDepth, btnOk, btnCancel]);

            ControlLook.Apply(dlg);
            return dlg.ShowDialog(owner) == DialogResult.OK ? (int)numDepth.Value : -1;
        }
    }
}
