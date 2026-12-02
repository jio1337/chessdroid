using ChessDroid.Controls;

namespace ChessDroid
{
    partial class AnalysisBoardForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(AnalysisBoardForm));
            components = new System.ComponentModel.Container();
            toolTip = new System.Windows.Forms.ToolTip(components);
            outerSplit = new SplitContainer();
            leftPanel = new Panel();
            evalBar = new EvalBarControl();
            boardControl = new ChessBoardControl();
            _materialTop = new MaterialStripControl();
            _materialBottom = new MaterialStripControl();
            lblTurn = new Label();
            lblPieces = new Label();
            cmbPieces = new ComboBox();
            cmbBoardColor = new ComboBox();
            btnSettings = new Button();
            btnNewGame = new Button();
            btnFlipBoard = new Button();
            btnTakeBack = new Button();
            btnPrevMove = new Button();
            btnNextMove = new Button();
            btnAutoPlay = new Button();
            btnPlayBot = new Button();
            btnEditPosition = new Button();
            btnTraining = new Button();
            btnMatch = new Button();
            btnTournament = new Button();
            btnChess960 = new Button();
            btnStats = new Button();
            lblFen = new Label();
            txtFen = new TextBox();
            btnLoadFen = new Button();
            btnCopyFen = new Button();
            lblStatus = new Label();
            splitRightPanels = new SplitContainer();
            middlePanel = new Panel();
            moveListBox = new Views.MoveListView();
            pnlPgnButtons = new TableLayoutPanel();
            btnClassifyMoves = new Button();
            btnExportPgn = new Button();
            btnImportPgn = new Button();
            btnSaveToLibrary = new Button();
            btnOpenLibrary = new Button();
            btnOpenings = new Button();
            lblMoves = new Label();
            rightPanel = new Panel();
            pnlBoardControls = new Panel();
            analysisOutput = new RichTextBox();
            grpEngineMatch = new Views.MatchPanel();
            lblAnalysis = new Label();
            outerSplit.Panel1.SuspendLayout();
            outerSplit.Panel2.SuspendLayout();
            outerSplit.SuspendLayout();
            leftPanel.SuspendLayout();
            splitRightPanels.Panel1.SuspendLayout();
            splitRightPanels.Panel2.SuspendLayout();
            splitRightPanels.SuspendLayout();
            middlePanel.SuspendLayout();
            pnlPgnButtons.SuspendLayout();
            rightPanel.SuspendLayout();
            pnlBoardControls.SuspendLayout();
            grpEngineMatch.SuspendLayout();
            SuspendLayout();
            //
            // outerSplit
            //
            outerSplit.Dock = DockStyle.Fill;
            outerSplit.Orientation = Orientation.Vertical;
            outerSplit.Name = "outerSplit";
            outerSplit.TabIndex = 0;
            outerSplit.Panel1.Controls.Add(leftPanel);
            outerSplit.Panel2.Controls.Add(splitRightPanels);
            outerSplit.SplitterMoved += OuterSplit_SplitterMoved;
            // 
            // leftPanel
            // 
            leftPanel.Controls.Add(evalBar);
            leftPanel.Controls.Add(boardControl);
            leftPanel.Controls.Add(_materialTop);
            leftPanel.Controls.Add(_materialBottom);
            leftPanel.Dock = DockStyle.Fill;
            leftPanel.Location = new Point(8, 8);
            leftPanel.Name = "leftPanel";
            leftPanel.Size = new Size(569, 630);
            leftPanel.TabIndex = 0;
            leftPanel.Resize += LeftPanel_Resize;
            // 
            // evalBar
            // 
            evalBar.Location = new Point(10, 10);
            evalBar.Name = "evalBar";
            evalBar.Size = new Size(24, 480);
            evalBar.TabIndex = 20;
            // 
            // boardControl
            // 
            boardControl.InteractionEnabled = true;
            boardControl.Location = new Point(38, 10);
            boardControl.Name = "boardControl";
            boardControl.Size = new Size(480, 480);
            boardControl.TabIndex = 0;
            boardControl.MoveMade += BoardControl_MoveMade;
            boardControl.MoveAttempted += BoardControl_MoveAttempted;
            boardControl.BoardChanged += BoardControl_BoardChanged;
            //
            // _materialTop
            //
            _materialTop.Location = new Point(38, 10);
            _materialTop.Name = "_materialTop";
            _materialTop.Size = new Size(480, 22);
            _materialTop.TabIndex = 32;
            //
            // _materialBottom
            //
            _materialBottom.Location = new Point(38, 490);
            _materialBottom.Name = "_materialBottom";
            _materialBottom.Size = new Size(480, 22);
            _materialBottom.TabIndex = 33;
            //
            // lblTurn
            //
            lblTurn.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
            lblTurn.Location = new Point(10, 500);
            lblTurn.Name = "lblTurn";
            lblTurn.Size = new Size(123, 25);
            lblTurn.TabIndex = 1;
            lblTurn.Text = "White to move";
            // 
            // lblPieces
            // 
            lblPieces.Font = new Font("Courier New", 8.25F);
            lblPieces.Location = new Point(407, 537);
            lblPieces.Name = "lblPieces";
            lblPieces.Size = new Size(50, 20);
            lblPieces.TabIndex = 21;
            lblPieces.Text = "Pieces:";
            // 
            // cmbBoardColor
            //
            cmbBoardColor.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBoardColor.Font = new Font("Courier New", 8.25F);
            cmbBoardColor.Location = new Point(10, 0);
            cmbBoardColor.Name = "cmbBoardColor";
            cmbBoardColor.Size = new Size(120, 22);
            cmbBoardColor.TabIndex = 35;
            cmbBoardColor.SelectedIndexChanged += CmbBoardColor_SelectedIndexChanged;
            //
            // cmbPieces
            //
            cmbPieces.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbPieces.Font = new Font("Courier New", 8.25F);
            cmbPieces.Location = new Point(462, 534);
            cmbPieces.Name = "cmbPieces";
            cmbPieces.Size = new Size(93, 22);
            cmbPieces.TabIndex = 22;
            cmbPieces.SelectedIndexChanged += CmbPieces_SelectedIndexChanged;
            // 
            // btnSettings
            // 
            btnSettings.FlatStyle = FlatStyle.Flat;
            btnSettings.Font = new Font("Segoe UI", 10F);
            btnSettings.Location = new Point(10, 530);
            btnSettings.Name = "btnSettings";
            btnSettings.Size = new Size(28, 28);
            btnSettings.TabIndex = 23;
            btnSettings.Text = "⚙";
            btnSettings.Click += BtnSettings_Click;
            // 
            // btnNewGame
            // 
            btnNewGame.FlatStyle = FlatStyle.Flat;
            btnNewGame.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
            btnNewGame.Location = new Point(4, 28);
            btnNewGame.Name = "btnNewGame";
            btnNewGame.Size = new Size(30, 28);
            btnNewGame.TabIndex = 2;
            btnNewGame.Text = "✚";
            btnNewGame.Click += BtnNewGame_Click;
            //
            // btnFlipBoard
            //
            btnFlipBoard.FlatStyle = FlatStyle.Flat;
            btnFlipBoard.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
            btnFlipBoard.Location = new Point(38, 28);
            btnFlipBoard.Name = "btnFlipBoard";
            btnFlipBoard.Size = new Size(30, 28);
            btnFlipBoard.TabIndex = 3;
            btnFlipBoard.Text = "⇅";
            btnFlipBoard.Click += BtnFlipBoard_Click;
            //
            // btnTakeBack
            //
            btnTakeBack.FlatStyle = FlatStyle.Flat;
            btnTakeBack.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
            btnTakeBack.Location = new Point(72, 28);
            btnTakeBack.Name = "btnTakeBack";
            btnTakeBack.Size = new Size(30, 28);
            btnTakeBack.TabIndex = 4;
            btnTakeBack.Text = "↩";
            btnTakeBack.Click += BtnTakeBack_Click;
            // 
            // btnPrevMove
            // 
            btnPrevMove.FlatStyle = FlatStyle.Flat;
            btnPrevMove.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            btnPrevMove.Location = new Point(328, 530);
            btnPrevMove.Name = "btnPrevMove";
            btnPrevMove.Size = new Size(35, 28);
            btnPrevMove.TabIndex = 12;
            btnPrevMove.Text = "◀";
            btnPrevMove.Click += BtnPrevMove_Click;
            // 
            // btnNextMove
            // 
            btnNextMove.FlatStyle = FlatStyle.Flat;
            btnNextMove.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            btnNextMove.Location = new Point(368, 530);
            btnNextMove.Name = "btnNextMove";
            btnNextMove.Size = new Size(35, 28);
            btnNextMove.TabIndex = 13;
            btnNextMove.Text = "▶";
            btnNextMove.Click += BtnNextMove_Click;
            // 
            // btnAutoPlay
            // 
            btnAutoPlay.FlatStyle = FlatStyle.Flat;
            btnAutoPlay.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            btnAutoPlay.Location = new Point(230, 28);
            btnAutoPlay.Name = "btnAutoPlay";
            btnAutoPlay.Size = new Size(38, 28);
            btnAutoPlay.TabIndex = 25;
            btnAutoPlay.Text = ">>";
            btnAutoPlay.Click += BtnAutoPlay_Click;
            //
            // btnPlayBot
            //
            btnPlayBot.FlatStyle = FlatStyle.Flat;
            btnPlayBot.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
            btnPlayBot.Location = new Point(272, 28);
            btnPlayBot.Name = "btnPlayBot";
            btnPlayBot.Size = new Size(30, 28);
            btnPlayBot.TabIndex = 24;
            btnPlayBot.Text = "♞";
            btnPlayBot.Click += BtnPlayBot_Click;
            // 
            // btnEditPosition
            // 
            btnEditPosition.FlatStyle = FlatStyle.Flat;
            btnEditPosition.Font = new Font("Segoe UI", 10F);
            btnEditPosition.Location = new Point(478, 530);
            btnEditPosition.Name = "btnEditPosition";
            btnEditPosition.Size = new Size(28, 28);
            btnEditPosition.TabIndex = 25;
            btnEditPosition.Text = "✏";
            btnEditPosition.Click += BtnEditPosition_Click;
            //
            // btnTraining
            //
            btnTraining.FlatStyle = FlatStyle.Flat;
            btnTraining.Font = new Font("Segoe UI", 10F);
            btnTraining.Location = new Point(510, 530);
            btnTraining.Name = "btnTraining";
            btnTraining.Size = new Size(28, 28);
            btnTraining.TabIndex = 26;
            btnTraining.Text = "♟";
            btnTraining.Click += BtnTraining_Click;
            //
            // btnMatch
            //
            btnMatch.FlatStyle = FlatStyle.Flat;
            btnMatch.Font = new Font("Segoe UI", 10F);
            btnMatch.Location = new Point(544, 530);
            btnMatch.Name = "btnMatch";
            btnMatch.Size = new Size(28, 28);
            btnMatch.TabIndex = 27;
            btnMatch.Text = "⚔";
            btnMatch.Click += BtnMatch_Click;
            //
            // btnTournament
            //
            btnTournament.FlatStyle = FlatStyle.Flat;
            btnTournament.Font = new Font("Segoe UI", 10F);
            btnTournament.Location = new Point(578, 530);
            btnTournament.Name = "btnTournament";
            btnTournament.Size = new Size(28, 28);
            btnTournament.TabIndex = 28;
            btnTournament.Text = "🏆";
            btnTournament.Click += BtnTournament_Click;
            //
            // btnChess960
            //
            btnChess960.FlatStyle = FlatStyle.Flat;
            btnChess960.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            btnChess960.Location = new Point(610, 530);
            btnChess960.Name = "btnChess960";
            btnChess960.Size = new Size(36, 28);
            btnChess960.TabIndex = 29;
            btnChess960.Text = "960";
            btnChess960.Click += BtnChess960_Click;
            //
            // btnStats
            //
            btnStats.FlatStyle = FlatStyle.Flat;
            btnStats.Font = new Font("Segoe UI", 10F);
            btnStats.Location = new Point(650, 530);
            btnStats.Name = "btnStats";
            btnStats.Size = new Size(28, 28);
            btnStats.TabIndex = 30;
            btnStats.Text = "📊";
            btnStats.Click += BtnStats_Click;
            //
            // lblFen
            // 
            lblFen.Font = new Font("Courier New", 8.25F, FontStyle.Regular, GraphicsUnit.Point, 0);
            lblFen.Location = new Point(10, 574);
            lblFen.Name = "lblFen";
            lblFen.Size = new Size(35, 23);
            lblFen.TabIndex = 7;
            lblFen.Text = "FEN:";
            // 
            // txtFen
            // 
            txtFen.Font = new Font("Consolas", 9F);
            txtFen.Location = new Point(45, 571);
            txtFen.Name = "txtFen";
            txtFen.Size = new Size(310, 22);
            txtFen.TabIndex = 8;
            // 
            // btnLoadFen
            // 
            btnLoadFen.FlatStyle = FlatStyle.Flat;
            btnLoadFen.Font = new Font("Courier New", 8.25F);
            btnLoadFen.Location = new Point(360, 569);
            btnLoadFen.Name = "btnLoadFen";
            btnLoadFen.Size = new Size(55, 28);
            btnLoadFen.TabIndex = 9;
            btnLoadFen.Text = "Load";
            btnLoadFen.Click += BtnLoadFen_Click;
            // 
            // btnCopyFen
            // 
            btnCopyFen.FlatStyle = FlatStyle.Flat;
            btnCopyFen.Font = new Font("Courier New", 8.25F);
            btnCopyFen.Location = new Point(420, 569);
            btnCopyFen.Name = "btnCopyFen";
            btnCopyFen.Size = new Size(55, 28);
            btnCopyFen.TabIndex = 10;
            btnCopyFen.Text = "Copy";
            btnCopyFen.Click += BtnCopyFen_Click;
            // 
            // lblStatus
            // 
            lblStatus.Font = new Font("Courier New", 10F, FontStyle.Bold, GraphicsUnit.Point, 0);
            lblStatus.Location = new Point(10, 603);
            lblStatus.Name = "lblStatus";
            lblStatus.Size = new Size(391, 22);
            lblStatus.TabIndex = 11;
            lblStatus.Text = "Ready";
            //
            // splitRightPanels
            //
            splitRightPanels.Dock = DockStyle.Fill;
            splitRightPanels.Orientation = Orientation.Vertical;
            splitRightPanels.Name = "splitRightPanels";
            splitRightPanels.TabIndex = 1;
            splitRightPanels.Panel1.Controls.Add(middlePanel);
            splitRightPanels.Panel2.Controls.Add(rightPanel);
            splitRightPanels.SplitterMoved += SplitRightPanels_SplitterMoved;
            //
            // middlePanel
            //
            middlePanel.Controls.Add(moveListBox);
            middlePanel.Controls.Add(pnlPgnButtons);
            middlePanel.Controls.Add(lblMoves);
            middlePanel.Dock = DockStyle.Fill;
            middlePanel.Location = new Point(583, 8);
            middlePanel.Name = "middlePanel";
            middlePanel.Padding = new Padding(5);
            middlePanel.Size = new Size(124, 630);
            middlePanel.TabIndex = 1;
            // 
            // moveListBox
            // 
            moveListBox.BorderStyle = BorderStyle.FixedSingle;
            moveListBox.Dock = DockStyle.Fill;
            moveListBox.DrawMode = DrawMode.OwnerDrawFixed;
            moveListBox.Font = new Font("Consolas", 10F);
            moveListBox.ItemHeight = 18;
            moveListBox.Location = new Point(5, 30);
            moveListBox.Name = "moveListBox";
            moveListBox.Size = new Size(114, 500);
            moveListBox.TabIndex = 1;
            // 
            // pnlPgnButtons
            //
            // pnlPgnButtons — 2-col TableLayoutPanel
            //
            pnlPgnButtons.ColumnCount = 2;
            pnlPgnButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            pnlPgnButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            pnlPgnButtons.RowCount = 3;
            pnlPgnButtons.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            pnlPgnButtons.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            pnlPgnButtons.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            pnlPgnButtons.Controls.Add(btnExportPgn, 0, 0);
            pnlPgnButtons.Controls.Add(btnImportPgn, 1, 0);
            pnlPgnButtons.Controls.Add(btnSaveToLibrary, 0, 1);
            pnlPgnButtons.Controls.Add(btnOpenLibrary, 1, 1);
            pnlPgnButtons.Controls.Add(btnOpenings, 0, 2);
            pnlPgnButtons.Controls.Add(btnClassifyMoves, 1, 2);
            pnlPgnButtons.Dock = DockStyle.Bottom;
            pnlPgnButtons.Name = "pnlPgnButtons";
            pnlPgnButtons.Padding = new Padding(0);
            pnlPgnButtons.Size = new Size(114, 84);
            pnlPgnButtons.TabIndex = 2;
            //
            // btnClassifyMoves
            //
            btnClassifyMoves.Dock = DockStyle.Fill;
            btnClassifyMoves.FlatStyle = FlatStyle.Flat;
            btnClassifyMoves.Font = new Font("Courier New", 8.25F);
            btnClassifyMoves.Margin = new Padding(1);
            btnClassifyMoves.Name = "btnClassifyMoves";
            btnClassifyMoves.TabIndex = 0;
            btnClassifyMoves.Text = "Analyze";
            btnClassifyMoves.Click += BtnClassifyMoves_Click;
            //
            // btnExportPgn
            //
            btnExportPgn.Dock = DockStyle.Fill;
            btnExportPgn.FlatStyle = FlatStyle.Flat;
            btnExportPgn.Font = new Font("Courier New", 8.25F);
            btnExportPgn.Margin = new Padding(1);
            btnExportPgn.Name = "btnExportPgn";
            btnExportPgn.TabIndex = 1;
            btnExportPgn.Text = "Export PGN";
            btnExportPgn.Click += BtnExportPgn_Click;
            //
            // btnImportPgn
            //
            btnImportPgn.Dock = DockStyle.Fill;
            btnImportPgn.FlatStyle = FlatStyle.Flat;
            btnImportPgn.Font = new Font("Courier New", 8.25F);
            btnImportPgn.Margin = new Padding(1);
            btnImportPgn.Name = "btnImportPgn";
            btnImportPgn.TabIndex = 2;
            btnImportPgn.Text = "Import PGN";
            btnImportPgn.Click += BtnImportPgn_Click;
            //
            // btnSaveToLibrary
            //
            btnSaveToLibrary.Dock = DockStyle.Fill;
            btnSaveToLibrary.FlatStyle = FlatStyle.Flat;
            btnSaveToLibrary.Font = new Font("Courier New", 8.25F);
            btnSaveToLibrary.Margin = new Padding(1);
            btnSaveToLibrary.Name = "btnSaveToLibrary";
            btnSaveToLibrary.TabIndex = 3;
            btnSaveToLibrary.Text = "💾 Save";
            btnSaveToLibrary.Click += BtnSaveToLibrary_Click;
            //
            // btnOpenLibrary
            //
            btnOpenLibrary.Dock = DockStyle.Fill;
            btnOpenLibrary.FlatStyle = FlatStyle.Flat;
            btnOpenLibrary.Font = new Font("Courier New", 8.25F);
            btnOpenLibrary.Margin = new Padding(1);
            btnOpenLibrary.Name = "btnOpenLibrary";
            btnOpenLibrary.TabIndex = 4;
            btnOpenLibrary.Text = "📚 Library";
            btnOpenLibrary.Click += BtnOpenLibrary_Click;
            //
            // btnOpenings
            //
            btnOpenings.Dock = DockStyle.Fill;
            btnOpenings.FlatStyle = FlatStyle.Flat;
            btnOpenings.Font = new Font("Courier New", 8.25F);
            btnOpenings.Margin = new Padding(1);
            btnOpenings.Name = "btnOpenings";
            btnOpenings.TabIndex = 5;
            btnOpenings.Text = "📖 Openings";
            btnOpenings.Click += BtnOpenings_Click;
            //
            // lblMoves
            // 
            lblMoves.Dock = DockStyle.Top;
            lblMoves.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            lblMoves.Location = new Point(5, 5);
            lblMoves.Name = "lblMoves";
            lblMoves.Size = new Size(114, 25);
            lblMoves.TabIndex = 0;
            lblMoves.Text = "Moves";
            // 
            // rightPanel
            //
            rightPanel.Controls.Add(analysisOutput);
            rightPanel.Controls.Add(grpEngineMatch);
            rightPanel.Controls.Add(lblAnalysis);
            rightPanel.Controls.Add(pnlBoardControls); // last = docks to very top
            rightPanel.Dock = DockStyle.Fill;
            rightPanel.Location = new Point(713, 8);
            rightPanel.Name = "rightPanel";
            rightPanel.Padding = new Padding(5);
            rightPanel.Size = new Size(347, 630);
            rightPanel.TabIndex = 2;
            //
            // pnlBoardControls
            //
            pnlBoardControls.Controls.Add(lblTurn);
            pnlBoardControls.Controls.Add(cmbBoardColor);
            pnlBoardControls.Controls.Add(lblPieces);
            pnlBoardControls.Controls.Add(cmbPieces);
            pnlBoardControls.Controls.Add(btnNewGame);
            pnlBoardControls.Controls.Add(btnFlipBoard);
            pnlBoardControls.Controls.Add(btnTakeBack);
            pnlBoardControls.Controls.Add(btnPrevMove);
            pnlBoardControls.Controls.Add(btnNextMove);
            pnlBoardControls.Controls.Add(btnAutoPlay);
            pnlBoardControls.Controls.Add(btnPlayBot);
            pnlBoardControls.Controls.Add(btnEditPosition);
            pnlBoardControls.Controls.Add(btnTraining);
            pnlBoardControls.Controls.Add(btnMatch);
            pnlBoardControls.Controls.Add(btnTournament);
            pnlBoardControls.Controls.Add(btnChess960);
            pnlBoardControls.Controls.Add(btnStats);
            pnlBoardControls.Controls.Add(lblFen);
            pnlBoardControls.Controls.Add(txtFen);
            pnlBoardControls.Controls.Add(btnLoadFen);
            pnlBoardControls.Controls.Add(btnCopyFen);
            pnlBoardControls.Controls.Add(btnSettings);
            pnlBoardControls.Controls.Add(lblStatus);
            pnlBoardControls.Dock = DockStyle.Top;
            pnlBoardControls.Height = 110;
            pnlBoardControls.Name = "pnlBoardControls";
            pnlBoardControls.TabIndex = 5;
            pnlBoardControls.Resize += PnlBoardControls_Resize;
            toolTip.SetToolTip(btnNewGame,  "New Game (standard chess; use 960 for a Chess960 game)");
            toolTip.SetToolTip(btnFlipBoard, "Flip Board");
            toolTip.SetToolTip(btnTakeBack, "Take Back");
            toolTip.SetToolTip(btnPrevMove, "Previous Move");
            toolTip.SetToolTip(btnNextMove, "Next Move");
            toolTip.SetToolTip(btnAutoPlay, "Auto-play");
            toolTip.SetToolTip(btnPlayBot,  "Play vs Bot");
            toolTip.SetToolTip(btnEditPosition, "Edit Position");
            toolTip.SetToolTip(btnTraining, "Training");
            toolTip.SetToolTip(btnMatch, "Engine Match");
            toolTip.SetToolTip(btnTournament, "Tournament");
            toolTip.SetToolTip(btnStats, "Training Stats");
            toolTip.SetToolTip(btnSettings, "Settings");
            toolTip.SetToolTip(btnSaveToLibrary, "Save current game to library");
            toolTip.SetToolTip(btnOpenLibrary, "Open game library");
            toolTip.SetToolTip(btnOpenings, "Opening Explorer");
            //
            // analysisOutput
            // 
            analysisOutput.BorderStyle = BorderStyle.FixedSingle;
            analysisOutput.Dock = DockStyle.Fill;
            analysisOutput.Font = new Font("Consolas", 10F);
            analysisOutput.Location = new Point(5, 265);
            analysisOutput.Name = "analysisOutput";
            analysisOutput.ReadOnly = true;
            analysisOutput.ScrollBars = RichTextBoxScrollBars.Vertical;
            analysisOutput.Size = new Size(337, 360);
            analysisOutput.TabIndex = 1;
            analysisOutput.Text = "";
            // 
            // grpEngineMatch
            // 
            grpEngineMatch.Dock = DockStyle.Top;
            grpEngineMatch.Font = new Font("Courier New", 9F, FontStyle.Bold, GraphicsUnit.Point, 0);
            grpEngineMatch.Location = new Point(5, 25);
            grpEngineMatch.Name = "grpEngineMatch";
            grpEngineMatch.Size = new Size(337, 375);
            grpEngineMatch.TabIndex = 2;
            grpEngineMatch.TabStop = false;
            grpEngineMatch.Text = "Engine Match";
            //
            // lblAnalysis
            // 
            lblAnalysis.Dock = DockStyle.Top;
            lblAnalysis.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            lblAnalysis.Location = new Point(5, 5);
            lblAnalysis.Name = "lblAnalysis";
            lblAnalysis.Size = new Size(337, 20);
            lblAnalysis.TabIndex = 0;
            lblAnalysis.Text = "Engine Analysis";
            // 
            // AnalysisBoardForm
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1068, 646);
            Controls.Add(outerSplit);
            Icon = (Icon)resources.GetObject("$this.Icon");
            KeyPreview = true;
            MinimumSize = new Size(1000, 600);
            Name = "AnalysisBoardForm";
            StartPosition = FormStartPosition.CenterScreen;
            // Version comes from Directory.Build.props's single <Version> (CHESSDROID_AUDIT.md
            // §6.4/§8) instead of a hardcoded literal here that drifts out of sync with it.
            Text = $"chessdroid v{System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)}";
            KeyDown += AnalysisBoardForm_KeyDown;
            outerSplit.Panel1.ResumeLayout(false);
            outerSplit.Panel2.ResumeLayout(false);
            outerSplit.ResumeLayout(false);
            leftPanel.ResumeLayout(false);
            leftPanel.PerformLayout();
            splitRightPanels.Panel1.ResumeLayout(false);
            splitRightPanels.Panel2.ResumeLayout(false);
            splitRightPanels.ResumeLayout(false);
            middlePanel.ResumeLayout(false);
            pnlPgnButtons.ResumeLayout(false);
            pnlPgnButtons.PerformLayout();
            pnlBoardControls.ResumeLayout(false);
            pnlBoardControls.PerformLayout();
            rightPanel.ResumeLayout(false);
            grpEngineMatch.ResumeLayout(false);
            grpEngineMatch.PerformLayout();
            ResumeLayout(false);
        }

        #endregion

        // Layout panels
        private SplitContainer outerSplit;
        private Panel leftPanel;
        private SplitContainer splitRightPanels;
        private Panel middlePanel;
        internal Panel rightPanel;
        private Panel pnlBoardControls;
        private System.Windows.Forms.ToolTip toolTip;

        // Left panel - Board and controls
        private EvalBarControl evalBar;
        internal ChessBoardControl boardControl;
        private MaterialStripControl _materialTop;
        private MaterialStripControl _materialBottom;
        private Label lblTurn;
        private Label lblPieces;
        private ComboBox cmbPieces;
        private ComboBox cmbBoardColor;
        private Button btnSettings;
        private Button btnNewGame;
        private Button btnFlipBoard;
        private Button btnTakeBack;
        private Button btnPrevMove;
        private Button btnNextMove;
        private Button btnAutoPlay;
        private Button btnPlayBot;
        private Button btnEditPosition;
        private Button btnTraining;
        private Button btnMatch;
        private Button btnTournament;
        private Button btnChess960;
        private Button btnStats;

        private Label lblFen;
        private TextBox txtFen;
        private Button btnLoadFen;
        private Button btnCopyFen;
        private Label lblStatus;

        // Middle panel - Move list
        private Label lblMoves;
        private Views.MoveListView moveListBox;
        private TableLayoutPanel pnlPgnButtons;
        private Button btnClassifyMoves;
        private Button btnExportPgn;
        private Button btnImportPgn;
        private Button btnSaveToLibrary;
        private Button btnOpenLibrary;
        private Button btnOpenings;

        // Right panel - Engine Match
        private Views.MatchPanel grpEngineMatch;

        // Right panel - Analysis
        private Label lblAnalysis;
        private RichTextBox analysisOutput;
    }
}
