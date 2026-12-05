using ChessDroid.Models;
using ChessDroid.Services;
using ChessDroid.Views;

namespace ChessDroid.Modes.Training
{
    /// <summary>What Training's Drills need from the window, beyond <see cref="ITrainingHost"/>.</summary>
    internal interface IDrillHost : ITrainingHost
    {
        /// <summary>Training's Drills mode is the one selected (Training may still be opening).</summary>
        bool DrillsSelected { get; }
        /// <summary>A bot game is being played.</summary>
        bool BotActive { get; }
        void StopBot();
        /// <summary>No engine match is running; otherwise says <paramref name="message"/>.</summary>
        bool MatchIdle(string message);
        /// <summary>No bot game is being played; otherwise says <paramref name="message"/>.</summary>
        bool BotIdle(string message);
        /// <summary>The Play vs Bot dialog in its drill form; null when cancelled.</summary>
        BotSettings? AskBotSettings();
        void WarnEloUnsupported(string engineName);
        /// <summary>Training closes for a position put on the analysis board straight after.</summary>
        void LeaveTraining();
        /// <summary><paramref name="fen"/> on the board as a new game.</summary>
        void ShowPosition(string fen);
        /// <summary>A bot game from <paramref name="fen"/>: the board, move list and console cleared for it.</summary>
        BotSession PreparePractice(string fen, BotSettings settings);
        /// <summary>The practice game's engine is ready: it is the bot game, played as a challenge.</summary>
        void BeginPractice(BotSession bot);
        /// <summary>An engine game is being watched (the match controller runs it).</summary>
        void BeginWatch();
        /// <summary><paramref name="fen"/> on the board as a new game, the console cleared for the watched game.</summary>
        void PrepareWatch(string fen);
        Task StartWatchAsync(string name, string fen, string whiteEngine, string blackEngine);
    }

    /// <summary>
    /// Training's Drills: the studies and their positions, "Load position", "Practice vs Bot"
    /// (a bot game from the position, the panel locked until it ends) and "Watch engines".
    /// </summary>
    internal sealed class DrillController : IDisposable
    {
        private readonly IDrillHost _host;
        private List<EndgameChapter> _chapters = new();

        // Previews the position under the mouse in the open position list.
        private System.Windows.Forms.Timer? _hoverTimer;
        private int _hoverLastIndex = -1;

        public DrillController(IDrillHost host) => _host = host;

        private TrainingPanel P => _host.Panel;

        /// <summary>Loads the drills in <paramref name="folder"/>, if any, and lists their studies.</summary>
        public void UseFolder(string folder)
        {
            if (!EndgameDrillService.HasDrills(folder)) return;
            _chapters = EndgameDrillService.LoadFromFolder(folder);
            if (P._btnDrillMode != null) P._btnDrillMode.Visible = true;
            ListStudies();
        }

        // ── Lists ────────────────────────────────────────────────────────

        private List<EndgameChapter> ChaptersOf(string? study)
            => _chapters.Where(c => c.StudyName == study).ToList();

        private void ListStudies()
        {
            if (P._cmbDrillStudy == null) return;
            P._cmbDrillStudy.Items.Clear();
            foreach (var name in EndgameDrillService.GetStudyNames(_chapters))
                P._cmbDrillStudy.Items.Add(name);
            if (P._cmbDrillStudy.Items.Count > 0) P._cmbDrillStudy.SelectedIndex = 0;
        }

        /// <summary>The selected study's positions.</summary>
        public void ListPositions()
        {
            if (P._cmbDrillStudy == null || P._cmbDrillChapter == null) return;
            string? study = P._cmbDrillStudy.SelectedItem?.ToString();
            P._cmbDrillChapter.Items.Clear();
            int n = 1;
            foreach (var ch in ChaptersOf(study))
                P._cmbDrillChapter.Items.Add($"Ch.{n++}: {ch.ChapterName}");
            if (P._cmbDrillChapter.Items.Count > 0) P._cmbDrillChapter.SelectedIndex = 0;
        }

        private EndgameChapter? Selected()
        {
            if (P._cmbDrillStudy == null || P._cmbDrillChapter == null) return null;
            string? study = P._cmbDrillStudy.SelectedItem?.ToString();
            int idx = P._cmbDrillChapter.SelectedIndex;
            if (idx < 0) return null;
            var chapters = ChaptersOf(study);
            return idx < chapters.Count ? chapters[idx] : null;
        }

        /// <summary>A position was picked: its description, and (in Drills) the position on the board.</summary>
        public void PositionPicked()
        {
            var ch = Selected();
            SetDescription(ch?.Description ?? "");
            if (ch != null && _host.DrillsSelected)
                _host.Board.LoadFEN(ch.Fen);
        }

        /// <summary>The position list opened: the position under the mouse is previewed.</summary>
        public void PositionListOpened()
        {
            _hoverLastIndex = -1;
            if (_hoverTimer == null)
            {
                _hoverTimer = new System.Windows.Forms.Timer { Interval = 50 };
                _hoverTimer.Tick += HoverTimer_Tick;
            }
            _hoverTimer.Start();
        }

        public void PositionListClosed() => _hoverTimer?.Stop();

        private void HoverTimer_Tick(object? sender, EventArgs e)
        {
            if (P._cmbDrillChapter == null) return;
            int? idx = ChessDroid.Controls.ComboBoxHoverHelper.GetHoveredIndex(P._cmbDrillChapter);
            if (idx == null || idx == _hoverLastIndex) return;
            _hoverLastIndex = idx.Value;
            string study = P._cmbDrillStudy?.SelectedItem?.ToString() ?? "";
            var chapters = ChaptersOf(study);
            var ch = idx.Value < chapters.Count ? chapters[idx.Value] : null;
            if (ch == null) return;
            SetDescription(ch.Description);
            _host.Board.LoadFEN(ch.Fen);
        }

        /// <summary>Shows <paramref name="text"/> under the position list, the panel sized to it.</summary>
        public void SetDescription(string text)
        {
            if (P._lblDrillDesc == null || P._pnlDrillSettings == null) return;
            P._lblDrillDesc.Text = text;
            const int baseHeight = 152; // panel height without the description
            const int maxDescHeight = 120; // max visible lines before scrollbar kicks in
            if (string.IsNullOrEmpty(text))
            {
                P._lblDrillDesc.Height = 0;
            }
            else
            {
                int w = Math.Max(P._pnlDrillSettings.ClientSize.Width, 80);
                var sz = TextRenderer.MeasureText(text, P._lblDrillDesc.Font,
                    new Size(w, 9999), TextFormatFlags.WordBreak);
                P._lblDrillDesc.Height = Math.Min(sz.Height + 6, maxDescHeight);
            }
            P._pnlDrillSettings.Height = baseHeight + P._lblDrillDesc.Height;
        }

        /// <summary>Re-measures the description (the panel now has its real width).</summary>
        public void RefreshDescription() => SetDescription(P._lblDrillDesc?.Text ?? "");

        private void SetControlsEnabled(bool enabled)
        {
            if (P._cmbDrillStudy         != null) P._cmbDrillStudy.Enabled         = enabled;
            if (P._cmbDrillChapter       != null) P._cmbDrillChapter.Enabled       = enabled;
            if (P._btnTrainingStart      != null) P._btnTrainingStart.Enabled      = enabled;
            if (P._btnDrillWatchEngines  != null) P._btnDrillWatchEngines.Enabled  = enabled;
            // Lock mode-switcher buttons so the user can't leave drill mode mid-game
            if (P._btnSqMode     != null) P._btnSqMode.Enabled     = enabled;
            if (P._btnOpMode     != null) P._btnOpMode.Enabled     = enabled;
            if (P._btnPuzzleMode != null) P._btnPuzzleMode.Enabled = enabled;
            if (P._btnVisionMode != null) P._btnVisionMode.Enabled = enabled;
            if (P._btnDrillMode  != null) P._btnDrillMode.Enabled  = enabled;
        }

        /// <summary>The board seen from the side to move.</summary>
        private void FaceSideToMove(bool whiteToMove)
        {
            if (!whiteToMove && !_host.Board.IsFlipped) _host.Board.FlipBoard();
            else if (whiteToMove && _host.Board.IsFlipped) _host.Board.FlipBoard();
        }

        // ── Load position ────────────────────────────────────────────────

        /// <summary>"Load position": Training closes with the position on the analysis board.</summary>
        public void Start()
        {
            var chapter = Selected();
            if (chapter == null) { _host.SetStatus("Select a position first."); return; }

            _host.LeaveTraining();
            _host.ShowPosition(chapter.Fen);
            FaceSideToMove(chapter.WhiteToMove);
            _host.SetStatus(chapter.ChapterName);
            _host.AnalyzeBoard();
        }

        // ── Practice vs Bot ──────────────────────────────────────────────

        /// <summary>"Practice vs Bot", or "Stop Practice" while one is played.</summary>
        public async Task PracticeAsync()
        {
            var chapter = Selected();
            if (chapter == null) { _host.SetStatus("Select a position first."); return; }

            // Button acts as toggle — stop if already running
            if (_host.BotActive) { _host.StopBot(); return; }

            if (!_host.MatchIdle("Stop the engine match first")) return;
            if (string.IsNullOrEmpty(_host.Config?.SelectedEngine)) { _host.SetStatus("No engine configured — click ⚙ to set up"); return; }

            var settings = _host.AskBotSettings();
            if (settings == null) return;
            // User always plays the active side in the drill position
            settings.BotPlaysWhite = !chapter.WhiteToMove;

            // Lock down drill controls — training panel stays visible the whole session
            SetControlsEnabled(false);
            if (P._btnDrillVsBot != null) { P._btnDrillVsBot.Text = "⏹ Stop Practice"; P._btnDrillVsBot.Enabled = true; }

            var bot = _host.PreparePractice(chapter.Fen, settings);

            // Flip board so user plays the active side
            bool userPlaysBlack = settings.BotPlaysWhite;
            if (userPlaysBlack != _host.Board.IsFlipped) _host.Board.FlipBoard();

            _host.SetStatus("Starting bot engine...");
            var (error, eloUnsupported) = await bot.StartEngineAsync(chess960: false);
            if (error != null)
            {
                _host.SetStatus(error);
                SetControlsEnabled(true);
                if (P._btnDrillVsBot != null) P._btnDrillVsBot.Text = "⚔ Practice vs Bot";
                return;
            }
            if (eloUnsupported != null) _host.WarnEloUnsupported(eloUnsupported);

            _host.BeginPractice(bot);

            string colorLabel = userPlaysBlack ? "Black" : "White";
            _host.SetStatus($"Drill — {chapter.ChapterName}  |  {bot.DifficultyLabel()}  |  You play {colorLabel}");

            // Bot moves first only if it's their turn in the drill starting position
            bool botMovesFirst = settings.BotPlaysWhite == chapter.WhiteToMove;
            if (botMovesFirst)
                bot.RequestBotMove();
            // No analysis — challenge mode suppresses it anyway
        }

        /// <summary>The practice game has ended or been stopped: the drill panel is usable again.</summary>
        public void PracticeEnded()
        {
            SetControlsEnabled(true);
            if (P._btnDrillVsBot != null) P._btnDrillVsBot.Text = "⚔ Practice vs Bot";
        }

        // ── Watch engines ────────────────────────────────────────────────

        /// <summary>"Watch engines": two engines play the position out (60+0).</summary>
        public async Task WatchAsync()
        {
            var chapter = Selected();
            if (chapter == null) { _host.SetStatus("Select a position first."); return; }

            if (!_host.MatchIdle("Stop the engine match first")) return;
            if (!_host.BotIdle("Stop bot mode first")) return;

            var config = _host.Config;
            string[] availableEngines = Directory.Exists(config?.GetEnginesPath())
                ? Directory.GetFiles(config!.GetEnginesPath(), "*.exe")
                    .Select(Path.GetFileName).Where(f => f != null).Cast<string>().ToArray()
                : Array.Empty<string>();

            if (availableEngines.Length == 0) { _host.SetStatus("No engines found in Engines folder"); return; }

            using var dlg = new DrillWatchDialog(ThemeService.IsDarkTheme(config?.Theme),
                availableEngines, config?.EngineProfiles ?? new(), config?.SelectedEngine ?? "");
            if (dlg.ShowDialog() != DialogResult.OK) return;

            string enginesPath = config!.GetEnginesPath();
            string whitePath = Path.Combine(enginesPath, dlg.WhiteEngine);
            string blackPath = Path.Combine(enginesPath, dlg.BlackEngine);
            if (!File.Exists(whitePath) || !File.Exists(blackPath))
            { _host.SetStatus("Engine file not found"); return; }

            // Lock drill controls
            SetControlsEnabled(false);
            _host.BeginWatch();
            if (P._btnDrillWatchEngines != null) { P._btnDrillWatchEngines.Text = "⏹ Stop Watch"; P._btnDrillWatchEngines.Enabled = true; }

            _host.PrepareWatch(chapter.Fen);
            FaceSideToMove(chapter.WhiteToMove);

            await _host.StartWatchAsync(chapter.ChapterName, chapter.Fen, dlg.WhiteEngine, dlg.BlackEngine);
        }

        /// <summary>The watched game has ended or been stopped: the drill panel is usable again.</summary>
        public void WatchEnded()
        {
            SetControlsEnabled(true);
            if (P._btnDrillWatchEngines != null) { P._btnDrillWatchEngines.Text = "⚙ Watch engines"; P._btnDrillWatchEngines.Enabled = true; }
        }

        /// <summary>The window is gone: releases the timers.</summary>
        public void Dispose()
        {
            _hoverTimer?.Dispose();
        }
    }
}
