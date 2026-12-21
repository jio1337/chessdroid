using System.Globalization;
using ChessDroid.Models;
using ChessDroid.Modes;
using ChessDroid.Services;

namespace ChessDroid.Views
{
    /// <summary>
    /// The Engine Match panel: the two engines, time control, games, Chess960 and opening-book
    /// options, Start/Stop, the clocks and the series score. Owns its layout (moved out of the
    /// form's designer code unchanged) and its own behaviour (which fields a time control
    /// shows, the Chess960 dice, the book options, locking while a match runs); the form
    /// reads it with <see cref="ReadSetup"/> and reacts to its buttons.
    /// </summary>
    internal sealed class MatchPanel : GroupBox
    {
        internal readonly Label lblWhiteEngine = new();
        internal readonly ComboBox cmbWhiteEngine = new();
        internal readonly Label lblBlackEngine = new();
        internal readonly ComboBox cmbBlackEngine = new();
        internal readonly Label lblTimeControl = new();
        internal readonly ComboBox cmbTimeControlType = new();
        internal readonly Panel pnlTimeParams = new();
        internal readonly Label lblDepth = new();
        internal readonly NumericUpDown numDepth = new();
        internal readonly Label lblMoveTime = new();
        internal readonly NumericUpDown numMoveTime = new();
        internal readonly Label lblTotalTime = new();
        internal readonly NumericUpDown numTotalTime = new();
        internal readonly Label lblIncrement = new();
        internal readonly NumericUpDown numIncrement = new();
        internal readonly Label lblWhiteClock = new();
        internal readonly Label lblBlackClock = new();
        internal readonly Button btnEngineProfiles = new();
        internal readonly Button btnStartMatch = new();
        internal readonly Button btnStopMatch = new();
        internal readonly CheckBox chkFromPosition = new();
        internal readonly Label lblGames = new();
        internal readonly NumericUpDown numGames = new();
        internal readonly Label lblSeriesScore = new();
        internal readonly CheckBox chkAdjudicate = new();
        internal readonly CheckBox chkAutoSavePgn = new();
        internal readonly CheckBox chkUseBook = new();
        internal readonly RadioButton rbBookRandom = new();
        internal readonly RadioButton rbBookChoose = new();
        internal readonly Label lblMatchOpening = new();
        // Chess960: variant picker, optional start-position number (empty = random) and the
        // dice, right of the Auto-adjudicate / Auto-save PGN checkboxes.
        internal readonly Label lblMatchVariant = new() { Text = "Variant:", AutoSize = true, Font = new Font("Segoe UI", 9F), Location = new Point(10, 134) };
        internal readonly ComboBox cmbMatchVariant = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F), Location = new Point(78, 131), Size = new Size(100, 23) };
        internal readonly Label lblMatch960Pos = new() { Text = "SP:", AutoSize = true, Font = new Font("Segoe UI", 9F), Location = new Point(190, 134), Visible = false };
        internal readonly TextBox txtMatch960Pos = new() { Font = new Font("Segoe UI", 9F), Location = new Point(216, 131), Size = new Size(56, 23), PlaceholderText = "random", Visible = false };
        internal readonly Button btnMatch960Roll = new() { Text = "🎲", Font = new Font("Segoe UI Emoji", 9F), Location = new Point(278, 128), Size = new Size(40, 29), Visible = false };

        private static readonly object[] TimeControlNames = { "Fixed Depth", "Time per Move", "Total + Increment", "CCRL Period" };
        private static readonly object[] VariantNames = { "Standard", "Chess960" };
        private string[] _engineFiles = [];

        /// <summary>Start Match was pressed.</summary>
        public event EventHandler? StartClicked;
        /// <summary>Stop was pressed.</summary>
        public event EventHandler? StopClicked;
        /// <summary>Profiles was pressed.</summary>
        public event EventHandler? ProfilesClicked;
        /// <summary>"Choose..." was picked: the form shows the opening explorer.</summary>
        public event EventHandler? ChooseOpeningRequested;

        /// <summary>Is a match running (some options can't change then).</summary>
        public Func<bool> IsMatchRunning { get; set; } = () => false;

        /// <summary>The opening picked with "Choose...", if any.</summary>
        public OpeningEntry? ChosenOpening { get; private set; }

        public MatchPanel()
        {
            SuspendLayout();
            pnlTimeParams.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)numDepth).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numGames).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numMoveTime).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numTotalTime).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numIncrement).BeginInit();

            Controls.Add(lblWhiteEngine);
            Controls.Add(cmbWhiteEngine);
            Controls.Add(lblBlackEngine);
            Controls.Add(cmbBlackEngine);
            Controls.Add(lblTimeControl);
            Controls.Add(cmbTimeControlType);
            Controls.Add(pnlTimeParams);
            Controls.Add(lblWhiteClock);
            Controls.Add(lblBlackClock);
            Controls.Add(btnEngineProfiles);
            Controls.Add(btnStartMatch);
            Controls.Add(btnStopMatch);
            Controls.Add(chkFromPosition);
            Controls.Add(lblGames);
            Controls.Add(numGames);
            Controls.Add(lblSeriesScore);
            Controls.Add(chkAdjudicate);
            Controls.Add(chkAutoSavePgn);
            Controls.Add(chkUseBook);
            Controls.Add(rbBookRandom);
            Controls.Add(rbBookChoose);
            Controls.Add(lblMatchOpening);

            lblWhiteEngine.Font = new Font("Segoe UI", 9F);
            lblWhiteEngine.Location = new Point(10, 22);
            lblWhiteEngine.Name = "lblWhiteEngine";
            lblWhiteEngine.Size = new Size(66, 20);
            lblWhiteEngine.TabIndex = 0;
            lblWhiteEngine.Text = "White:";

            cmbWhiteEngine.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            cmbWhiteEngine.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbWhiteEngine.Font = new Font("Segoe UI", 9F);
            cmbWhiteEngine.Location = new Point(78, 19);
            cmbWhiteEngine.Name = "cmbWhiteEngine";
            cmbWhiteEngine.Size = new Size(142, 23);
            cmbWhiteEngine.TabIndex = 1;

            lblBlackEngine.Font = new Font("Segoe UI", 9F);
            lblBlackEngine.Location = new Point(10, 50);
            lblBlackEngine.Name = "lblBlackEngine";
            lblBlackEngine.Size = new Size(66, 20);
            lblBlackEngine.TabIndex = 2;
            lblBlackEngine.Text = "Black:";

            cmbBlackEngine.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            cmbBlackEngine.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBlackEngine.Font = new Font("Segoe UI", 9F);
            cmbBlackEngine.Location = new Point(78, 47);
            cmbBlackEngine.Name = "cmbBlackEngine";
            cmbBlackEngine.Size = new Size(142, 23);
            cmbBlackEngine.TabIndex = 2;

            lblTimeControl.Font = new Font("Segoe UI", 9F);
            lblTimeControl.Location = new Point(10, 78);
            lblTimeControl.Name = "lblTimeControl";
            lblTimeControl.Size = new Size(66, 20);
            lblTimeControl.TabIndex = 4;
            lblTimeControl.Text = "Time:";

            cmbTimeControlType.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbTimeControlType.Font = new Font("Segoe UI", 9F);
            cmbTimeControlType.Items.AddRange(TimeControlNames);
            cmbTimeControlType.Location = new Point(78, 75);
            cmbTimeControlType.Name = "cmbTimeControlType";
            cmbTimeControlType.Size = new Size(142, 23);
            cmbTimeControlType.TabIndex = 4;
            cmbTimeControlType.SelectedIndexChanged += (_, _) => UpdateTimeControlParams();

            pnlTimeParams.Controls.Add(lblDepth);
            pnlTimeParams.Controls.Add(numDepth);
            pnlTimeParams.Controls.Add(lblMoveTime);
            pnlTimeParams.Controls.Add(numMoveTime);
            pnlTimeParams.Controls.Add(lblTotalTime);
            pnlTimeParams.Controls.Add(numTotalTime);
            pnlTimeParams.Controls.Add(lblIncrement);
            pnlTimeParams.Controls.Add(numIncrement);
            pnlTimeParams.Font = new Font("Segoe UI", 9F);
            pnlTimeParams.Location = new Point(10, 100);
            pnlTimeParams.Name = "pnlTimeParams";
            pnlTimeParams.Size = new Size(321, 27);
            pnlTimeParams.TabIndex = 5;

            lblDepth.Font = new Font("Segoe UI", 9F);
            lblDepth.Location = new Point(0, 6);
            lblDepth.Name = "lblDepth";
            lblDepth.Size = new Size(66, 20);
            lblDepth.TabIndex = 0;
            lblDepth.Text = "Depth:";

            numDepth.Font = new Font("Segoe UI", 9F);
            numDepth.Location = new Point(68, 3);
            numDepth.Maximum = 30;
            numDepth.Minimum = 1;
            numDepth.Name = "numDepth";
            numDepth.Size = new Size(60, 23);
            numDepth.TabIndex = 1;
            numDepth.Value = 15;

            lblMoveTime.Location = new Point(0, 6);
            lblMoveTime.Name = "lblMoveTime";
            lblMoveTime.Size = new Size(66, 20);
            lblMoveTime.TabIndex = 2;
            lblMoveTime.Text = "ms/move:";
            lblMoveTime.Visible = false;

            numMoveTime.Font = new Font("Segoe UI", 9F);
            numMoveTime.Increment = 100;
            numMoveTime.Location = new Point(68, 3);
            numMoveTime.Maximum = 60000;
            numMoveTime.Minimum = 100;
            numMoveTime.Name = "numMoveTime";
            numMoveTime.Size = new Size(70, 23);
            numMoveTime.TabIndex = 3;
            numMoveTime.Value = 1000;
            numMoveTime.Visible = false;

            lblTotalTime.Location = new Point(0, 6);
            lblTotalTime.Name = "lblTotalTime";
            lblTotalTime.Size = new Size(66, 20);
            lblTotalTime.TabIndex = 4;
            lblTotalTime.Text = "Time(s):";
            lblTotalTime.Visible = false;

            numTotalTime.Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point, 0);
            numTotalTime.Location = new Point(68, 3);
            numTotalTime.Maximum = 3600;
            numTotalTime.Minimum = 1;
            numTotalTime.Name = "numTotalTime";
            numTotalTime.Size = new Size(60, 23);
            numTotalTime.TabIndex = 5;
            numTotalTime.Value = 300;
            numTotalTime.Visible = false;

            lblIncrement.Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point, 0);
            lblIncrement.Location = new Point(138, 6);
            lblIncrement.Name = "lblIncrement";
            lblIncrement.Size = new Size(64, 20);
            lblIncrement.TabIndex = 6;
            lblIncrement.Text = "Inc(s):";
            lblIncrement.Visible = false;

            numIncrement.Font = new Font("Segoe UI", 9F);
            numIncrement.Location = new Point(204, 3);
            numIncrement.Maximum = 60;
            numIncrement.Name = "numIncrement";
            numIncrement.Size = new Size(50, 23);
            numIncrement.TabIndex = 7;
            numIncrement.Value = 2;
            numIncrement.Visible = false;

            btnEngineProfiles.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnEngineProfiles.FlatStyle = FlatStyle.Flat;
            btnEngineProfiles.Font = new Font("Segoe UI", 9F);
            btnEngineProfiles.Location = new Point(227, 19);
            btnEngineProfiles.Name = "btnEngineProfiles";
            btnEngineProfiles.Size = new Size(95, 51);
            btnEngineProfiles.TabIndex = 3;
            btnEngineProfiles.Text = "Profiles";
            btnEngineProfiles.Click += (_, e) => ProfilesClicked?.Invoke(this, e);

            lblWhiteClock.BorderStyle = BorderStyle.FixedSingle;
            lblWhiteClock.Font = new Font("Consolas", 14F, FontStyle.Bold);
            lblWhiteClock.Location = new Point(10, 279);
            lblWhiteClock.Name = "lblWhiteClock";
            lblWhiteClock.Size = new Size(120, 30);
            lblWhiteClock.TabIndex = 7;
            lblWhiteClock.Text = "W: --:--";
            lblWhiteClock.TextAlign = ContentAlignment.MiddleCenter;

            lblBlackClock.BorderStyle = BorderStyle.FixedSingle;
            lblBlackClock.Font = new Font("Consolas", 14F, FontStyle.Bold);
            lblBlackClock.Location = new Point(140, 279);
            lblBlackClock.Name = "lblBlackClock";
            lblBlackClock.Size = new Size(120, 30);
            lblBlackClock.TabIndex = 8;
            lblBlackClock.Text = "B: --:--";
            lblBlackClock.TextAlign = ContentAlignment.MiddleCenter;

            btnStartMatch.FlatStyle = FlatStyle.Flat;
            btnStartMatch.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnStartMatch.Location = new Point(10, 317);
            btnStartMatch.Name = "btnStartMatch";
            btnStartMatch.Size = new Size(120, 30);
            btnStartMatch.TabIndex = 16;
            btnStartMatch.Text = "Start Match";
            btnStartMatch.Click += (_, e) => StartClicked?.Invoke(this, e);

            btnStopMatch.FlatStyle = FlatStyle.Flat;
            btnStopMatch.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnStopMatch.Location = new Point(140, 317);
            btnStopMatch.Name = "btnStopMatch";
            btnStopMatch.Size = new Size(120, 30);
            btnStopMatch.TabIndex = 17;
            btnStopMatch.Text = "Stop";
            btnStopMatch.Visible = false;
            btnStopMatch.Click += (_, e) => StopClicked?.Invoke(this, e);

            chkFromPosition.AutoSize = true;
            chkFromPosition.Font = new Font("Segoe UI", 9F);
            chkFromPosition.Location = new Point(10, 190);
            chkFromPosition.Name = "chkFromPosition";
            chkFromPosition.Size = new Size(215, 19);
            chkFromPosition.TabIndex = 10;
            chkFromPosition.Text = "Start from current position";

            lblGames.Font = new Font("Segoe UI", 9F);
            lblGames.Location = new Point(10, 162);
            lblGames.Name = "lblGames";
            lblGames.Size = new Size(66, 20);
            lblGames.TabIndex = 13;
            lblGames.Text = "Games:";

            numGames.Font = new Font("Segoe UI", 9F);
            numGames.Location = new Point(78, 159);
            numGames.Minimum = 1;
            numGames.Maximum = 20;
            numGames.Value = 1;
            numGames.Name = "numGames";
            numGames.Size = new Size(60, 23);
            numGames.TabIndex = 9;

            lblSeriesScore.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            lblSeriesScore.Font = new Font("Consolas", 9F, FontStyle.Bold);
            lblSeriesScore.Location = new Point(145, 162);
            lblSeriesScore.Name = "lblSeriesScore";
            lblSeriesScore.Size = new Size(177, 20);
            lblSeriesScore.TabIndex = 15;
            lblSeriesScore.Text = "";
            lblSeriesScore.TextAlign = ContentAlignment.MiddleRight;

            chkAdjudicate.AutoSize = true;
            chkAdjudicate.Font = new Font("Segoe UI", 9F);
            chkAdjudicate.Location = new Point(10, 212);
            chkAdjudicate.Name = "chkAdjudicate";
            chkAdjudicate.TabIndex = 11;
            chkAdjudicate.Text = "Auto-adjudicate";

            chkAutoSavePgn.AutoSize = true;
            chkAutoSavePgn.Font = new Font("Segoe UI", 9F);
            chkAutoSavePgn.Location = new Point(150, 212);
            chkAutoSavePgn.Name = "chkAutoSavePgn";
            chkAutoSavePgn.TabIndex = 12;
            chkAutoSavePgn.Text = "Auto-save PGN";

            chkUseBook.AutoSize = true;
            chkUseBook.Font = new Font("Segoe UI", 9F);
            chkUseBook.Location = new Point(10, 234);
            chkUseBook.Name = "chkUseBook";
            chkUseBook.TabIndex = 13;
            chkUseBook.Text = "Use opening book";
            chkUseBook.CheckedChanged += (_, _) => UseBookChanged();

            rbBookRandom.AutoSize = true;
            rbBookRandom.Checked = true;
            rbBookRandom.Enabled = false;
            rbBookRandom.Font = new Font("Segoe UI", 9F);
            rbBookRandom.Location = new Point(150, 234);
            rbBookRandom.Name = "rbBookRandom";
            rbBookRandom.TabIndex = 14;
            rbBookRandom.Text = "Random";

            rbBookChoose.AutoSize = true;
            rbBookChoose.Enabled = false;
            rbBookChoose.Font = new Font("Segoe UI", 9F);
            rbBookChoose.Location = new Point(228, 234);
            rbBookChoose.Name = "rbBookChoose";
            rbBookChoose.TabIndex = 15;
            rbBookChoose.Text = "Choose...";
            rbBookChoose.CheckedChanged += (_, _) => BookChooseChanged();

            lblMatchOpening.AutoSize = false;
            lblMatchOpening.Font = new Font("Segoe UI", 8F);
            lblMatchOpening.ForeColor = SystemColors.GrayText;
            lblMatchOpening.Location = new Point(26, 255);
            lblMatchOpening.Name = "lblMatchOpening";
            lblMatchOpening.Size = new Size(300, 18);
            lblMatchOpening.TabIndex = 21;
            lblMatchOpening.Text = "";
            lblMatchOpening.Visible = false;

            // Colours that differ from their type's (see Views/Theming.cs).
            Theming.SetRole(lblWhiteClock, ThemeRole.WhiteClock);
            Theming.SetRole(lblBlackClock, ThemeRole.BlackClock);
            Theming.SetRole(btnStartMatch, ThemeRole.StartButton);
            Theming.SetRole(btnStopMatch, ThemeRole.StopButton);
            Theming.SetRole(lblMatchOpening, ThemeRole.Untouched);   // grey hint text

            ((System.ComponentModel.ISupportInitialize)numDepth).EndInit();
            ((System.ComponentModel.ISupportInitialize)numGames).EndInit();
            ((System.ComponentModel.ISupportInitialize)numMoveTime).EndInit();
            ((System.ComponentModel.ISupportInitialize)numTotalTime).EndInit();
            ((System.ComponentModel.ISupportInitialize)numIncrement).EndInit();
            pnlTimeParams.ResumeLayout(false);
            ResumeLayout(false);
            PerformLayout();
        }

        /// <summary>
        /// Adds the Chess960 options (variant, position number, dice) and the default time
        /// control. Called once the window is laid out, as these always were.
        /// </summary>
        public void AddChess960Options(ToolTip toolTip, ColorScheme scheme)
        {
            cmbTimeControlType.SelectedIndex = 0; // Fixed Depth
            UpdateTimeControlParams();

            cmbMatchVariant.Items.AddRange(VariantNames);
            cmbMatchVariant.SelectedIndex = 0;
            cmbMatchVariant.SelectedIndexChanged += (_, _) => UpdateVariantOptions();
            // The dice is the "random positions" switch: it clears the box, and stays lit while
            // the box is empty. Typing a number plays that one position in every game.
            btnMatch960Roll.Click += (_, _) => txtMatch960Pos.Text = "";
            btnMatch960Roll.FlatStyle = FlatStyle.Flat;
            txtMatch960Pos.TextChanged += (_, _) => ShowChess960RandomMode(btnMatch960Roll, txtMatch960Pos);
            ShowChess960RandomMode(btnMatch960Roll, txtMatch960Pos);
            toolTip.SetToolTip(cmbMatchVariant, "Standard chess or Chess960 (Fischer Random)");
            toolTip.SetToolTip(txtMatch960Pos, "Chess960 position number (0-959) to play in every game.\nEmpty (dice lit) = random positions, a new one every 2 games (each played with both colours).");
            toolTip.SetToolTip(btnMatch960Roll, "Random positions: a new one every 2 games (clears the position number)");
            var options = new Control[] { lblMatchVariant, cmbMatchVariant, lblMatch960Pos, txtMatch960Pos, btnMatch960Roll };
            Controls.AddRange(options);
            cmbMatchVariant.TabIndex = 6;
            txtMatch960Pos.TabIndex = 7;
            btnMatch960Roll.TabIndex = 8;
            // Added after the window was themed: theme them now.
            foreach (var c in options) Theming.Apply(c, scheme);
        }

        /// <summary>The engines to choose from (file names), labelled with their profiles.</summary>
        public void SetEngines(string[] engineFiles, IReadOnlyDictionary<string, EngineProfile> profiles)
        {
            _engineFiles = engineFiles;
            cmbWhiteEngine.Items.Clear();
            cmbBlackEngine.Items.Clear();
            foreach (var eng in engineFiles)
            {
                profiles.TryGetValue(eng, out var prof);
                string label = !string.IsNullOrEmpty(prof?.DisplayName)
                    ? prof.DisplayName : Path.GetFileNameWithoutExtension(eng);
                if (prof?.Elo > 0) label += $" ({prof.Elo})";
                cmbWhiteEngine.Items.Add(label);
                cmbBlackEngine.Items.Add(label);
            }
            if (engineFiles.Length > 0) cmbWhiteEngine.SelectedIndex = 0;
            if (engineFiles.Length > 1) cmbBlackEngine.SelectedIndex = 1;
            else if (engineFiles.Length > 0) cmbBlackEngine.SelectedIndex = 0;
        }

        /// <summary>The engine files offered, in list order.</summary>
        public IReadOnlyList<string> EngineFiles => _engineFiles;

        private bool Chess960Selected => cmbMatchVariant.SelectedIndex == 1;

        /// <summary>The match the panel describes; null when both engines aren't chosen.</summary>
        public MatchSetup? ReadSetup()
        {
            if (cmbWhiteEngine.SelectedIndex < 0 || cmbBlackEngine.SelectedIndex < 0 ||
                cmbWhiteEngine.SelectedIndex >= _engineFiles.Length ||
                cmbBlackEngine.SelectedIndex >= _engineFiles.Length)
                return null;

            return new MatchSetup(
                WhiteFile: _engineFiles[cmbWhiteEngine.SelectedIndex],
                BlackFile: _engineFiles[cmbBlackEngine.SelectedIndex],
                TimeControl: ReadTimeControl(),
                Games: (int)numGames.Value,
                Adjudicate: chkAdjudicate.Checked,
                FromPosition: chkFromPosition.Checked,
                Chess960: Chess960Selected,
                Chess960PositionText: txtMatch960Pos.Text,
                UseBook: chkUseBook.Checked,
                BookChoose: rbBookChoose.Checked,
                Opening: ChosenOpening);
        }

        private EngineMatchTimeControl ReadTimeControl()
        {
            var tc = new EngineMatchTimeControl();
            switch (cmbTimeControlType.SelectedIndex)
            {
                case 0: // Fixed Depth
                    tc.Type = TimeControlType.FixedDepth;
                    tc.Depth = (int)numDepth.Value;
                    break;
                case 1: // Time per Move
                    tc.Type = TimeControlType.FixedTimePerMove;
                    tc.MoveTimeMs = (int)numMoveTime.Value;
                    break;
                case 2: // Total + Increment
                    tc.Type = TimeControlType.TotalPlusIncrement;
                    tc.TotalTimeMs = (int)numTotalTime.Value * 1000;
                    tc.IncrementMs = (int)numIncrement.Value * 1000;
                    break;
                case 3: // CCRL Period (N moves / T seconds, repeating)
                    tc.Type = TimeControlType.RepeatingPeriod;
                    tc.TotalTimeMs = (int)numTotalTime.Value * 1000;
                    tc.MovesPerPeriod = (int)numIncrement.Value;
                    break;
            }
            return tc;
        }

        /// <summary>Locks the options while a match runs; shows Stop instead of Start.</summary>
        public void SetRunning(bool running)
        {
            cmbWhiteEngine.Enabled   = !running;
            cmbBlackEngine.Enabled   = !running;
            cmbTimeControlType.Enabled = !running;
            numDepth.Enabled         = !running;
            numMoveTime.Enabled      = !running;
            numTotalTime.Enabled     = !running;
            numIncrement.Enabled     = !running;
            numGames.Enabled         = !running;
            chkAdjudicate.Enabled    = !running;
            chkAutoSavePgn.Enabled   = !running;
            chkUseBook.Enabled       = !running && !Chess960Selected;
            cmbMatchVariant.Enabled  = !running;
            txtMatch960Pos.Enabled   = !running;
            btnMatch960Roll.Enabled  = !running;
            rbBookRandom.Enabled     = !running && chkUseBook.Checked;
            rbBookChoose.Enabled     = !running && chkUseBook.Checked;

            btnStartMatch.Visible = !running;
            btnStopMatch.Visible = running;
        }

        /// <summary>The clocks; the side to move is highlighted while a match runs.</summary>
        public void ShowClocks(long whiteMs, long blackMs, bool whiteToMove, ColorScheme? highlight)
        {
            lblWhiteClock.Text = $"W: {MatchController.FormatClock(whiteMs)}";
            lblBlackClock.Text = $"B: {MatchController.FormatClock(blackMs)}";
            if (highlight != null)
            {
                lblWhiteClock.BackColor = whiteToMove ? highlight.ClockActiveBackColor : highlight.ClockBackColor;
                lblBlackClock.BackColor = !whiteToMove ? highlight.ClockActiveBackColor : highlight.ClockBackColor;
            }
        }

        /// <summary>No clocks for this time control (fixed depth, time per move).</summary>
        public void ShowNoClocks()
        {
            lblWhiteClock.Text = "W: --:--";
            lblBlackClock.Text = "B: --:--";
        }

        public string SeriesScore
        {
            get => lblSeriesScore.Text;
            set => lblSeriesScore.Text = value;
        }

        public bool AutoSavePgn => chkAutoSavePgn.Checked;

        /// <summary>Shows the opening picked in the explorer; none falls back to Random.</summary>
        public void SetChosenOpening(OpeningEntry? opening)
        {
            ChosenOpening = opening;
            if (opening != null)
            {
                lblMatchOpening.Text = $"{opening.Eco}  {opening.Name}";
                lblMatchOpening.Visible = true;
            }
        }

        /// <summary>The book options went back to Random (no opening chosen).</summary>
        public void ChooseRandomOpening() => rbBookRandom.Checked = true;

        private void UpdateTimeControlParams()
        {
            int idx = cmbTimeControlType.SelectedIndex;

            // Fixed Depth
            lblDepth.Visible = idx == 0;
            numDepth.Visible = idx == 0;

            // Time per Move
            lblMoveTime.Visible = idx == 1;
            numMoveTime.Visible = idx == 1;

            // Total + Increment and CCRL Period both show the two time/count fields,
            // but with different labels and ranges.
            lblTotalTime.Visible = idx == 2 || idx == 3;
            numTotalTime.Visible = idx == 2 || idx == 3;
            lblIncrement.Visible = idx == 2 || idx == 3;
            numIncrement.Visible = idx == 2 || idx == 3;

            if (idx == 3)
            {
                lblTotalTime.Text = "Period(s):";
                lblIncrement.Text = "Moves/p: ";
                numIncrement.Maximum = 200;
                if (numTotalTime.Value == 300) numTotalTime.Value = 900;   // sensible default for CCRL
                if (numIncrement.Value <= 60)  numIncrement.Value = 40;
            }
            else
            {
                lblTotalTime.Text = "Time(s): ";
                lblIncrement.Text = "Inc(s):  ";
                numIncrement.Maximum = 60;
            }
        }

        /// <summary>Lights the Chess960 dice (green border) while random positions are on, i.e. the box is empty.</summary>
        internal static void ShowChess960RandomMode(Button dice, TextBox position)
        {
            bool random = position.Text.Trim().Length == 0;
            dice.FlatAppearance.BorderColor = random ? Color.FromArgb(76, 175, 80) : Color.FromArgb(100, 100, 105);
            dice.FlatAppearance.BorderSize  = random ? 2 : 1;
        }

        private void UpdateVariantOptions()
        {
            bool is960 = Chess960Selected;
            lblMatch960Pos.Visible = txtMatch960Pos.Visible = btnMatch960Roll.Visible = is960;
            // The books hold standard-chess openings only.
            chkUseBook.Enabled = !is960 && !IsMatchRunning();
            if (is960 && chkUseBook.Checked) chkUseBook.Checked = false;
        }

        private void UseBookChanged()
        {
            bool on = chkUseBook.Checked;
            rbBookRandom.Enabled = on;
            rbBookChoose.Enabled = on;
            if (!on) lblMatchOpening.Visible = false;
            // Opening book and "start from current position" are mutually exclusive
            chkFromPosition.Enabled = !on;
            if (on) chkFromPosition.Checked = false;
        }

        private void BookChooseChanged()
        {
            if (!rbBookChoose.Checked) { lblMatchOpening.Visible = false; return; }
            ChooseOpeningRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
