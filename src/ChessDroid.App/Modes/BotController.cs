using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Modes
{
    /// <summary>What playing the bot needs from the window.</summary>
    internal interface IBotControllerHost
    {
        AppConfig Config { get; }
        ChessBoardControl Board { get; }
        IWin32Window Window { get; }
        /// <summary>How a bot game shows on the window (BotSession's host).</summary>
        IBotHost SessionHost { get; }
        bool Chess960 { get; }
        void SetStatus(string text);
        void CancelReview();
        void CancelAnalysis();
        void ClearArrows();
        void ApplyModeGating();
        /// <summary>True when no match runs; otherwise shows <paramref name="blockedMessage"/>.</summary>
        bool RequireMatchNotRunning(string blockedMessage);
        /// <summary>The game's starting position (a Chess960 game's own).</summary>
        string GameStartFen();
        /// <summary>A new game from <paramref name="fen"/>: the move list, console, analysis, record and review start over.</summary>
        void ResetPosition(string fen);
        /// <summary>The Play Bot button as Stop (a game on) or Play vs Bot.</summary>
        void ShowBotButton(bool playing);
        void AppendConsole(string text);
        /// <summary>Clears the console; its pinned header stays.</summary>
        void ClearConsole();
        /// <summary>Lines kept at the top of the console through every analysis update; null for none.</summary>
        void SetConsoleHeader(string? header);
        void ResetEvalBar();
        void ArrangeBoard();
        void ApplyTheme();
        void ApplyConsoleFont();
        void PlayGameEndSound();
        void Analyze();
        /// <summary>A drill's practice game has ended: back to the drill.</summary>
        void DrillPracticeEnded();
    }

    /// <summary>
    /// Playing the bot: the Play vs Bot dialog, starting and stopping a game (a drill's too),
    /// its end, and Challenge mode (the analysis aids off for the game, back after it).
    /// </summary>
    internal sealed class BotController
    {
        private readonly IBotControllerHost host;
        // The settings before a Challenge game turned the aids off; null when none is on.
        private AppConfig? _challengeSnapshot;

        public BotController(IBotControllerHost host) => this.host = host;

        /// <summary>The game against the bot (Modes/BotSession.cs); null when none is being played.</summary>
        public BotSession? Session { get; private set; }
        public bool Active => Session != null;
        /// <summary>A drill's Practice vs Bot is running (it keeps the Training panel open).</summary>
        public bool DrillActive => Session?.IsDrill == true;
        /// <summary>A Challenge game has the analysis aids off.</summary>
        public bool ChallengeOn => _challengeSnapshot != null;

        /// <summary>The Play Bot button: stops the game, or asks for one and starts it.</summary>
        public async Task ToggleAsync()
        {
            var config = host.Config;
            if (Active) { Stop(); return; }
            if (!host.RequireMatchNotRunning("Stop the engine match first")) return;
            if (string.IsNullOrEmpty(config?.SelectedEngine))
            {
                host.SetStatus("No engine configured — click ⚙ to set up");
                return;
            }

            var settings = Ask();
            if (settings == null) return;

            await StartAsync(settings, resetBoard: true);
        }

        /// <summary>A game from the board's position (asks its settings; says so with no engine).</summary>
        public async Task PlayFromHereAsync(IWin32Window owner)
        {
            if (string.IsNullOrEmpty(host.Config?.SelectedEngine))
            {
                host.SetStatus("No engine configured — click ⚙ to set up");
                return;
            }
            var settings = Ask(owner: owner);
            if (settings == null) return;
            await StartAsync(settings, resetBoard: false);
        }

        /// <summary>The Play vs Bot dialog; null when cancelled.</summary>
        public BotSettings? Ask(IWin32Window? owner = null, bool drillMode = false)
        {
            var config = host.Config;
            string[] availableEngines = Directory.Exists(config.GetEnginesPath())
                ? Directory.GetFiles(config.GetEnginesPath(), "*.exe").Select(Path.GetFileName).Where(f => f != null).Cast<string>().ToArray()
                : Array.Empty<string>();
            using var dialog = new BotSettingsDialog(ThemeService.IsDarkTheme(config?.Theme),
                availableEngines, config?.EngineProfiles ?? new(), config?.SelectedEngine ?? "", drillMode);
            return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Settings : null;
        }

        /// <summary>Starts a game: from the game's start (Play Bot) or from the board's position (the 960 browser).</summary>
        public async Task StartAsync(BotSettings settings, bool resetBoard)
        {
            var board = host.Board;
            host.CancelReview();
            host.CancelAnalysis();

            var bot = new BotSession(host.SessionHost, host.Config!, settings, isDrill: false);
            Session = bot;
            host.ApplyModeGating();
            host.ClearArrows();

            if (resetBoard)
            {
                // Chess960: a new bot game starts from this game's 960 position, not standard chess.
                string startFen = host.GameStartFen();
                board.LoadFEN(startFen);
                host.ResetPosition(startFen);
            }

            bot.Begin(board.GetFEN());

            bool userPlaysBlack = settings.BotPlaysWhite;
            if (userPlaysBlack != board.IsFlipped)
                board.FlipBoard();

            host.SetStatus("Starting bot engine...");
            var (error, eloUnsupported) = await bot.StartEngineAsync(host.Chess960);
            if (error != null)
            {
                host.SetStatus(error);
                Session = null;
                host.ApplyModeGating();
                return;
            }
            if (eloUnsupported != null) WarnEloUnsupported(eloUnsupported);

            host.ShowBotButton(playing: true);
            board.InteractionEnabled = true;

            if (settings.ChallengeMode) ApplyChallengeMode();

            string diffLabel  = bot.DifficultyLabel();
            string colorLabel = userPlaysBlack ? "Black" : "White";
            string typeLabel  = settings.ChallengeMode ? "Challenge" : "Friendly";
            // Stays at the top of the console for the whole game (analysis updates used to
            // wipe it with the first line they wrote).
            host.SetConsoleHeader($"Bot Mode: You play {colorLabel} vs {bot.EngineLabel()}\n" +
                                  $"Difficulty: {diffLabel}  |  {typeLabel}\n");
            host.ClearConsole();
            host.SetStatus($"Bot mode — {diffLabel}");

            if (settings.BotPlaysWhite)
                bot.RequestBotMove();
            else
                host.Analyze();
        }

        /// <summary>A drill's Practice vs Bot game, set up by the drill: on, as a Challenge.</summary>
        public void BeginDrill(BotSession bot)
        {
            Session = bot;
            host.ShowBotButton(playing: true);
            host.Board.InteractionEnabled = true;
            host.ApplyModeGating();

            // Always challenge mode for drills — no eval bar, no engine lines, no hints
            ApplyChallengeMode();
        }

        public static void WarnEloUnsupported(string engineName)
            => MessageBox.Show(
                $"{engineName} doesn't support Elo targeting (UCI_LimitStrength).\n" +
                "The engine will play at full strength regardless of the Elo setting.",
                "Elo Targeting Not Supported",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);

        /// <summary>The game has ended (mate, draw, or the bot's engine gave up).</summary>
        public void GameOver(string result, bool checkmate)
        {
            var board = host.Board;
            bool drill = DrillActive;
            Session = null;
            host.SetConsoleHeader(null);

            host.AppendConsole($"\n{result}\n");
            if (checkmate) board.TriggerParticles();
            host.PlayGameEndSound();
            // Back to analysis: the board takes moves again, so the game can be gone through
            // and other moves tried (the bot's last "thinking" switched it off). In the final
            // position of a mate or stalemate there is no move to make anyway.
            board.InteractionEnabled = true;
            host.ShowBotButton(playing: false);
            host.ApplyModeGating();

            if (drill)
                FinishDrillPractice();
            else
                RestoreChallengeSnapshot();
            host.SetStatus(result);
        }

        /// <summary>Ends the bot game (a drill's goes back to its drill).</summary>
        public void Stop()
        {
            bool drill = DrillActive;
            Session?.Stop();
            Session = null;
            host.SetConsoleHeader(null);

            host.ShowBotButton(playing: false);
            host.ApplyModeGating();
            host.Board.InteractionEnabled = true;

            if (drill)
            {
                FinishDrillPractice();
                host.SetStatus("Drill stopped");
            }
            else
            {
                RestoreChallengeSnapshot();
            }
        }

        /// <summary>A drill's Practice vs Bot has ended or been stopped: back to the drill panel.</summary>
        private void FinishDrillPractice()
        {
            RestoreChallengeSnapshot(triggerAnalysis: false);
            host.DrillPracticeEnded();
        }

        private void RestoreChallengeSnapshot(bool triggerAnalysis = true)
        {
            if (_challengeSnapshot == null) return;
            host.Config?.CopyFrom(_challengeSnapshot);
            _challengeSnapshot = null;
            host.ApplyTheme();
            host.ApplyConsoleFont();
            host.ArrangeBoard();
            host.ResetEvalBar();
            if (triggerAnalysis)
            {
                host.SetStatus("Bot mode stopped — analysis restored");
                host.Analyze();
            }
        }

        private void ApplyChallengeMode()
        {
            var config = host.Config;
            if (config == null) return;
            _challengeSnapshot = new AppConfig();
            _challengeSnapshot.CopyFrom(config);

            config.ShowBestLine = false;
            config.ShowSecondLine = false;
            config.ShowThirdLine = false;
            config.ShowEngineArrows = false;
            config.ShowEvalBar = false;
            host.ArrangeBoard();
            config.ShowTacticalAnalysis = false;
            config.ShowPositionalAnalysis = false;
            config.ShowEndgameAnalysis = false;
            config.ShowOpeningPrinciples = false;
            config.ShowThreats = false;
            config.ShowWDL = false;
            config.PlayStyleEnabled = false;
            config.ShowOpeningName = false;
            config.ShowMoveQuality = false;
            config.ContinuousAnalysis = false;
            config.ShowBookMoves = false;

            host.Board.ClearEngineArrows();
            host.ResetEvalBar();
            host.ClearConsole();
        }

        public void Dispose() => Session?.Dispose();
    }
}
