using ChessDroid.Controls;
using ChessDroid.Services;

namespace ChessDroid.Views
{
    /// <summary>What applying the settings to the window needs from it.</summary>
    internal interface IAppearanceHost
    {
        AppConfig Config { get; }
        /// <summary>The window (themed as a whole).</summary>
        Control Window { get; }
        ChessBoardControl Board { get; }
        MaterialStripControl? StripTop { get; }
        MaterialStripControl? StripBottom { get; }
        Label WhitePlayer { get; }
        Label BlackPlayer { get; }
        RichTextBox Console { get; }
        MoveListView MoveList { get; }
        EvalGraphControl? EvalGraph { get; }
        BoardLayout Layout { get; }
        BoardStylePickers? Pickers { get; }
        void ShowFen();
        void RefreshEvalGraph();
        void ApplyTrainingTheme();
        /// <summary>The console emptied (its text was in the old theme's colours).</summary>
        void ClearConsole();
        void Analyze();
        /// <summary>The window's handle exists (posted work can run).</summary>
        bool CanPost { get; }
        void Post(Action action);
    }

    /// <summary>
    /// The settings on the window: its theme, the console and move list font, the board's
    /// options and effects — at start-up, and again after Settings.
    /// </summary>
    internal sealed class Appearance
    {
        private readonly IAppearanceHost host;

        public Appearance(IAppearanceHost host) => this.host = host;

        /// <summary>The console and move list font (managed here to allow proper disposal on change).</summary>
        public Font ConsoleFont { get; private set; } = new Font("Consolas", 10f);

        public void ApplyTheme()
        {
            var config = host.Config;
            var scheme = ThemeService.GetColorScheme(config?.Theme ?? "Dark");
            bool isDarkMode = ThemeService.IsDarkTheme(config?.Theme);

            // The whole window in one pass (Views/Theming.cs); roles set in AssignThemeRoles.
            Theming.Apply(host.Window, scheme);

            // Engine info overlay labels
            Color infoLabelColor = isDarkMode ? Color.FromArgb(200, 200, 200) : Color.FromArgb(70, 70, 70);
            host.BlackPlayer.ForeColor = infoLabelColor;
            host.WhitePlayer.ForeColor = infoLabelColor;

            // Material strips text color
            Color stripTextColor = isDarkMode ? Color.FromArgb(200, 200, 200) : Color.FromArgb(70, 70, 70);
            host.StripTop?.SetTextColor(stripTextColor);
            host.StripBottom?.SetTextColor(stripTextColor);
            host.StripTop?.SetDarkMode(isDarkMode);
            host.StripBottom?.SetDarkMode(isDarkMode);

            // Update FEN display
            host.ShowFen();

            var graph = host.EvalGraph;
            if (graph != null) graph.Visible = config?.ShowEvalGraph ?? true;
            host.RefreshEvalGraph();
            ApplyConsoleFont();
            host.ApplyTrainingTheme();
        }

        public void ApplyConsoleFont()
        {
            var config = host.Config;
            string family = config?.ConsoleFontFamily ?? "Consolas";
            float size = config?.ConsoleFontSize ?? 10.0f;

            // Unchanged: keep it. A control ignores a new font equal to the one it has, so it
            // would keep drawing with the old one, which is disposed below (the move list then
            // fell back to plain text: no review symbols or colours after Settings was saved).
            // (Compared after creating it: a family that isn't installed comes back substituted.)
            var newFont = new Font(family, size);
            Font? oldFont = null;
            if (newFont.Equals(ConsoleFont))
                newFont.Dispose();
            else
            {
                oldFont = ConsoleFont;
                ConsoleFont = newFont;
            }

            host.Console.Font = ConsoleFont;
            host.MoveList.ApplyFont(ConsoleFont);
            if (oldFont == null) return;

            // Defer disposal so any in-flight WM_DRAWITEM messages finish before the font is freed.
            // If the handle doesn't exist yet (startup), dispose immediately — no draw messages possible.
            if (host.CanPost)
                host.Post(() => oldFont?.Dispose());
            else
                oldFont?.Dispose();
        }

        /// <summary>The board as the saved settings have it (at start-up).</summary>
        public void ApplyStartupBoard()
        {
            var config = host.Config;
            var board = host.Board;
            board.SetSquareColors(
                ColorTranslator.FromHtml(config.LightSquareColor),
                ColorTranslator.FromHtml(config.DarkSquareColor));
            board.MonochromeMode  = config.MonochromeBoard;
            board.ShowSquareLabels = config.ShowSquareLabels;
            board.HideCoordinates  = !config.ShowCoordinates;
            board.ShowLastMoveHighlight = config.ShowLastMoveHighlight;
            board.ShowLegalMoves = config.ShowLegalMoves;
            board.MovementMode = config.MovementMode;
            board.AnimationDurationMs = config.AnimationDurationMs;
            ApplyBoardFx();
        }

        /// <summary>The window after Settings closed with OK.</summary>
        public void ApplySettings(bool themeChanged)
        {
            var config = host.Config;
            var board = host.Board;
            var layout = host.Layout;
            ApplyTheme();
            if (themeChanged)
            {
                host.ClearConsole();
                host.Analyze();
            }
            layout.ArrangeBoard();
            board.SetSquareColors(
                ColorTranslator.FromHtml(config.LightSquareColor),
                ColorTranslator.FromHtml(config.DarkSquareColor));
            host.Pickers!.ListBoardColors(); // re-sync preset selector after custom color edits
            board.ShowSquareLabels = config.ShowSquareLabels;
            board.HideCoordinates  = !config.ShowCoordinates;
            board.ShowLastMoveHighlight = config.ShowLastMoveHighlight;
            board.ShowLegalMoves = config.ShowLegalMoves;
            board.MovementMode = config.MovementMode;
            layout.ApplyPanelLayout(config.PanelLayout);
            if (!config.ShowThreatArrows) board.ClearThreatArrows();
            var graph = host.EvalGraph;
            if (graph != null) graph.Visible = config.ShowEvalGraph;
            board.AnimationDurationMs = config.AnimationDurationMs;
            ApplyBoardFx();
        }

        private void ApplyBoardFx()
        {
            var config = host.Config;
            var board = host.Board;
            board.GradientBoard    = config.GradientBoard;
            board.VignetteEnabled  = config.BoardVignette;
            board.VignetteAlpha    = config.VignetteAlpha;
            board.PieceGlowEnabled = config.PieceGlow;
            board.BoardFrameEnabled = config.BoardFrame;
            board.BoardFrameWidth  = config.BoardFrameWidth;
            try { board.BoardFrameColor = ColorTranslator.FromHtml(config.BoardFrameColor); }
            catch { board.BoardFrameColor = System.Drawing.Color.FromArgb(80, 50, 25); }
        }
    }
}
