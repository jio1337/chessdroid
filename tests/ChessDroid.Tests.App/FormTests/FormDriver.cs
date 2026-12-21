using System.Reflection;
using ChessDroid.Controls;
using ChessDroid.Models;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// The only place the form tests know <see cref="AnalysisBoardForm"/>'s internals. The tests
/// say what a user does and sees ("load this FEN", "the move list shows ..."); this class maps
/// that onto today's fields and handlers. When an extraction moves something, only this file
/// changes, and the unchanged tests prove the behaviour did not.
/// </summary>
internal sealed class FormDriver
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private readonly AnalysisBoardForm _form;

    public FormDriver(AnalysisBoardForm form) => _form = form;

    // ── State ────────────────────────────────────────────────────────────
    public string Fen => Board.GetFEN();
    public string FenBox => Get<TextBox>("txtFen").Text;
    public string Status => Get<Label>("lblStatus").Text;
    public string TurnLabel => Get<Label>("lblTurn").Text;
    public bool Is960 => Read<bool>("Chess960Active");
    public bool BoardIs960 => Board.Chess960Mode;
    public bool BadgeVisible => Get<Label>("lblChess960Badge").Visible;
    public bool TrainingOpen => Training.IsOpen;
    public IReadOnlyList<string> MoveListRows
        => Get<ListBox>("moveListBox").Items.Cast<object>().Select(o => o.ToString() ?? "").ToList();
    public int SelectedRow => Get<ListBox>("moveListBox").SelectedIndex;
    public string CurrentSan => Tree.CurrentNode.SanMove ?? "";
    /// <summary>The position the game in the move list starts from.</summary>
    public string StartFen => Tree.Root.FEN;
    /// <summary>The position of the move list's current move.</summary>
    public string CurrentNodeFen => Tree.CurrentNode.FEN;
    public IReadOnlyList<string> LegalMoves => Board.GetAllLegalMovesUci();

    /// <summary>Is the toolbar button for this action enabled? Names are the user-facing buttons.</summary>
    public bool Enabled(string button) => Get<Button>(ButtonField(button)).Enabled;

    // ── Actions ──────────────────────────────────────────────────────────
    public void LoadFen(string fen) { Get<TextBox>("txtFen").Text = fen; Click("Load FEN"); }
    public void ImportPgn(string pgn) => Game.Import(pgn);
    public string ExportPgn() => Game.Pgn();
    public void Click(string button) => Get<Button>(ButtonField(button)).PerformClick();
    public bool Key(Keys keys)
    {
        var msg = Message.Create(_form.Handle, 0x0100, (IntPtr)(int)(keys & Keys.KeyCode), IntPtr.Zero);
        return (bool)typeof(AnalysisBoardForm).GetMethod("ProcessCmdKey", Flags)!.Invoke(_form, new object[] { msg, keys })!;
    }

    /// <summary>Clicks the left (white) or right (black) half of a move-list row, as a user would.</summary>
    public void ClickMoveListRow(int row, bool blackHalf)
    {
        var list = Get<ListBox>("moveListBox");
        var r = list.GetItemRectangle(row);
        int x = blackHalf ? r.Right - 10 : r.Left + 10, y = r.Top + r.Height / 2;
        IntPtr lParam = (IntPtr)((y << 16) | (x & 0xFFFF));
        SendMessage(list.Handle, 0x0201, (IntPtr)1, lParam);   // WM_LBUTTONDOWN (MK_LBUTTON)
        SendMessage(list.Handle, 0x0202, IntPtr.Zero, lParam); // WM_LBUTTONUP
        Application.DoEvents();
    }

    /// <summary>
    /// Presses a key with the move list focused, through the real message loop (the same path
    /// as a keyboard press: the list, then the form, get to process it).
    /// </summary>
    public void PressKeyInMoveList(Keys key)
    {
        var list = Get<ListBox>("moveListBox");
        list.Focus();
        ReleaseModifierKeys();
        PostMessage(list.Handle, 0x0100, (IntPtr)(int)key, IntPtr.Zero);   // WM_KEYDOWN
        PostMessage(list.Handle, 0x0101, (IntPtr)(int)key, IntPtr.Zero);   // WM_KEYUP
        Application.DoEvents();
    }

    /// <summary>
    /// Shift, Ctrl and Alt up, for this thread only: one held on the real keyboard turned a
    /// posted Right into Shift+Right, which isn't a shortcut.
    /// </summary>
    private static void ReleaseModifierKeys()
    {
        var keys = new byte[256];
        if (!GetKeyboardState(keys)) return;
        foreach (int vk in new[] { 0x10, 0x11, 0x12, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5 }) keys[vk] = 0;
        SetKeyboardState(keys);
    }

    /// <summary>Holds Shift down as this thread sees it (not on the real keyboard).</summary>
    public static void HoldShift()
    {
        var keys = new byte[256];
        GetKeyboardState(keys);
        keys[0x10] = 0x80;
        SetKeyboardState(keys);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetKeyboardState(byte[] state);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetKeyboardState(byte[] state);

    public bool MoveListFocused => Get<ListBox>("moveListBox").Focused;

    /// <summary>Makes <paramref name="puzzle"/> the training's current (solved) puzzle.</summary>
    public void SetCurrentPuzzle(ChessDroid.Services.LichessPuzzle puzzle)
        => typeof(ChessDroid.Modes.Training.PuzzleController).GetProperty("Current")!.SetValue(Puzzles, puzzle);

    /// <summary>Presses the puzzle panel's "Analyze" button (shown after solving a puzzle).</summary>
    public void ClickPuzzleAnalyze()
    {
        var panel = Get<object>("_trainingPanel");
        var button = (Button)panel.GetType().GetField("_btnPuzzleAnalyze", Flags)!.GetValue(panel)!;
        typeof(Button).GetMethod("OnClick", Flags)!.Invoke(button, new object[] { EventArgs.Empty });
        Application.DoEvents();
    }

    public bool TrainingPanelVisible => ((Control)Get<object>("_trainingPanel")).Visible;

    /// <summary>Opens Training and starts the Daily puzzle from <paramref name="puzzlesFolder"/>.</summary>
    public async Task StartDailyPuzzleAsync(string puzzlesFolder)
    {
        Click("Training");
        UsePuzzleFolder(puzzlesFolder);
        Training.SetMode(TrainingSubMode.Puzzle);
        Puzzles.SetSubMode("daily");
        Puzzles.Start();
        await Task.Delay(1500);   // the opponent's first move plays after a short delay
    }

    /// <summary>Plays the player's solution moves on the board, waiting for each reply.</summary>
    public async Task SolveCurrentPuzzleAsync()
    {
        for (int guard = 0; guard < 20; guard++)
        {
            var puzzle = Puzzles.Current;
            int next = Puzzles.MoveIndex;
            if (puzzle == null || Puzzles.Locked || next >= puzzle.Moves.Length) return;
            Board.MakeMove(puzzle.Moves[next]);
            await Task.Delay(1500);
        }
    }

    /// <summary>
    /// Opens Training's Puzzles with <paramref name="puzzlesFolder"/> as the puzzle database,
    /// picks a sub-mode ("training", "rush", "gauntlet", "daily") with its button, and
    /// presses Start; returns once the player is to move.
    /// </summary>
    public async Task StartPuzzlesAsync(string puzzlesFolder, string subMode, Action? beforeStart = null)
    {
        OpenPuzzles(puzzlesFolder);
        ClickPuzzleSubMode(subMode);
        beforeStart?.Invoke();
        PanelControl<Button>("_btnTrainingStart").PerformClick();
        // A finished session leaves its last puzzle behind: wait for this session's first one.
        await WaitUntil(() => PanelText("_lblPuzzleRating").StartsWith("Puzzle #1 ", StringComparison.Ordinal)
                              && PanelControl<Control>("_pnlPuzzleGame").Visible, "the session's first puzzle", 10);
        await WaitForPuzzleTurnAsync();
    }

    /// <summary>Opens Training on Puzzles (its settings screen), with <paramref name="puzzlesFolder"/> as the database.</summary>
    public void OpenPuzzles(string puzzlesFolder)
    {
        Click("Training");
        UsePuzzleFolder(puzzlesFolder);
        PanelControl<Button>("_btnPuzzleMode").PerformClick();
    }

    /// <summary>Clicks a Puzzles sub-mode button: "training", "rush", "gauntlet" or "daily".</summary>
    public void ClickPuzzleSubMode(string subMode)
        => PanelControl<Button>(subMode switch
        {
            "rush" => "_btnPuzzleSubRush", "gauntlet" => "_btnPuzzleSubGauntlet",
            "daily" => "_btnPuzzleSubDaily", _ => "_btnPuzzleSubTraining",
        }).PerformClick();

    /// <summary>Waits until a puzzle is on the board and the player is to move.</summary>
    public Task WaitForPuzzleTurnAsync()
        => WaitUntil(() => CurrentPuzzle != null && !Puzzles.Locked, "the player's turn in the puzzle", 10);

    public ChessDroid.Services.LichessPuzzle? CurrentPuzzle => Puzzles.Current;
    private int PuzzleMoveIndex => Puzzles.MoveIndex;
    private ChessDroid.Modes.Training.PuzzleController Puzzles => Get<ChessDroid.Modes.Training.PuzzleController>("_puzzles");
    // Training points Puzzles at the app's Puzzles folder when it opens (and offers Puzzles
    // only if that has some); tests point it at their own, the same way. Setting the folder
    // alone left the Puzzles button hidden where the app has no puzzles (CI), so it did nothing.
    private void UsePuzzleFolder(string folder) => Puzzles.UseFolder(folder);

    /// <summary>Plays the puzzle's next expected move (the player's), as a user would.</summary>
    public void PlayPuzzleMove() => UserMove(CurrentPuzzle!.Moves[PuzzleMoveIndex]);

    /// <summary>Plays a legal move that isn't the puzzle's answer.</summary>
    public void PlayWrongPuzzleMove()
    {
        string expected = CurrentPuzzle!.Moves[PuzzleMoveIndex];
        UserMove(LegalMoves.First(m => m != expected));
    }

    /// <summary>Plays the whole solution, waiting for each reply; returns when the last move is in.</summary>
    public async Task SolvePuzzleAsync()
    {
        var puzzle = CurrentPuzzle!;
        while (CurrentPuzzle == puzzle && PuzzleMoveIndex < puzzle.Moves.Length)
        {
            PlayPuzzleMove();
            if (PuzzleMoveIndex >= puzzle.Moves.Length) return;
            await WaitUntil(() => !Puzzles.Locked || CurrentPuzzle != puzzle, "the opponent's reply", 10);
        }
    }

    /// <summary>The Training panel's control <paramref name="field"/> (e.g. "_lblPuzzleStats").</summary>
    public T PanelControl<T>(string field) where T : Control
    {
        var panel = Get<object>("_trainingPanel");
        return (T)panel.GetType().GetField(field, Flags)!.GetValue(panel)!;
    }

    public string PanelText(string field) => PanelControl<Control>(field).Text;
    public bool PanelVisible(string field) => PanelControl<Control>(field).Visible;

    /// <summary>Sets Puzzle Rush's length in seconds (the panel offers whole minutes).</summary>
    public void SetRushSeconds(int seconds)
        => typeof(ChessDroid.Modes.Training.PuzzleController).GetField("_rushDurationSeconds", Flags)!.SetValue(Puzzles, seconds);

    // ── Square training and Board Vision ────────────────────────────────
    /// <summary>Opens Training on <paramref name="mode"/> (Square or Vision), its settings screen.</summary>
    public void OpenTrainingMode(TrainingSubMode mode)
    {
        Click("Training");
        PanelControl<Button>(mode == TrainingSubMode.Vision ? "_btnVisionMode" : "_btnSqMode").PerformClick();
    }

    public void PressTrainingStart() => PanelControl<Button>("_btnTrainingStart").PerformClick();

    /// <summary>Clicks 960 and loads Chess960 position <paramref name="position"/> from its browser.</summary>
    public async Task PickChess960Async(int position, bool vsBot = false)
    {
        WithDialogs(() => Click("960"), () =>
        {
            var browser = Application.OpenForms.OfType<Chess960BrowserDialog>().FirstOrDefault(f => f.Visible);
            if (browser == null) return false;
            AllControls(browser).OfType<TextBox>().First().Text = position.ToString(System.Globalization.CultureInfo.InvariantCulture);
            (vsBot ? AllControls(browser).OfType<Button>().Single(b => b.Text == "vs Bot") : (Button)browser.AcceptButton!).PerformClick();
            return true;
        });
        await WaitUntil(() => Is960 && Fen == ChessDroid.Services.Chess960Service.GetStartFen(position), "the Chess960 game");
    }

    /// <summary>The board's display options, as one line (what the config and Settings set).</summary>
    public string BoardOptions
    {
        get
        {
            var b = Board;
            Color Sq(string f) => (Color)typeof(ChessBoardControl).GetField(f, Flags)!.GetValue(b)!;
            return $"labels={b.ShowSquareLabels} noCoords={b.HideCoordinates} lastMove={b.ShowLastMoveHighlight} legal={b.ShowLegalMoves} " +
                   $"movement={b.MovementMode} anim={b.AnimationDurationMs} mono={b.MonochromeMode} gradient={b.GradientBoard} " +
                   $"vignette={b.VignetteEnabled}/{b.VignetteAlpha} glow={b.PieceGlowEnabled} frame={b.BoardFrameEnabled}/{b.BoardFrameWidth}/{b.BoardFrameColor.ToArgb()} " +
                   $"squares={Sq("lightSquareColor").ToArgb()}/{Sq("darkSquareColor").ToArgb()}";
        }
    }

    /// <summary>Clicks Edit Position, presses <paramref name="button"/> in the editor (e.g. "btnStartPos"), then Apply or Cancel.</summary>
    public void EditPosition(string? button, bool apply)
        => WithDialogs(() => Click("Edit Position"), () =>
        {
            var editor = Application.OpenForms.OfType<PositionEditorForm>().FirstOrDefault(f => f.Visible);
            if (editor == null) return false;
            Button B(string name) => (Button)typeof(PositionEditorForm).GetField(name, Flags)!.GetValue(editor)!;
            if (button != null) B(button).PerformClick();
            B(apply ? "btnApply" : "btnCancel").PerformClick();
            return true;
        });

    /// <summary>Opens the 960 browser, returns its title (it names the current position), and cancels it.</summary>
    public string Chess960BrowserTitle()
    {
        string title = "";
        WithDialogs(() => Click("960"), () =>
        {
            var browser = Application.OpenForms.OfType<Chess960BrowserDialog>().FirstOrDefault(f => f.Visible);
            if (browser == null) return false;
            title = browser.Text;
            ((Button)browser.CancelButton!).PerformClick();
            return true;
        });
        return title;
    }

    /// <summary>
    /// Clicks Play Bot and presses Start in its dialog (closing the notice for an engine without
    /// Elo limiting); returns once the game is on or has failed to start.
    /// </summary>
    public async Task ClickPlayBotAsync()
    {
        bool answered = false;
        var pick = new System.Windows.Forms.Timer { Interval = 100 };
        pick.Tick += (_, _) =>
        {
            var notice = FindWindow(null, "Elo Targeting Not Supported");
            if (notice != IntPtr.Zero) PostMessage(notice, 0x0010, IntPtr.Zero, IntPtr.Zero);   // WM_CLOSE
            var dialog = Application.OpenForms.OfType<BotSettingsDialog>().FirstOrDefault();
            if (dialog == null || answered) return;
            answered = true;
            dialog.btnStart.PerformClick();
        };
        pick.Start();
        try
        {
            Click("Play Bot");
            await WaitUntil(() => answered, "the Play vs Bot dialog", 10);
            await WaitUntil(() => Status != "Starting bot engine...", "the bot to start or fail", 30);
        }
        finally { pick.Dispose(); }
    }

    /// <summary>A material strip's text colour and dark-mode flag (top or bottom).</summary>
    public (int text, bool dark) StripLook(bool top)
    {
        var strip = Get<object>(top ? "_materialTop" : "_materialBottom");
        var t = strip.GetType();
        var brush = (SolidBrush)t.GetField("_brush", Flags)!.GetValue(strip)!;
        return (brush.Color.ToArgb(), (bool)t.GetField("_isDarkMode", Flags)!.GetValue(strip)!);
    }
    public (int white, int black) PlayerLabelColors => (Get<Label>("_lblWhiteEngineInfo").ForeColor.ToArgb(), Get<Label>("_lblBlackEngineInfo").ForeColor.ToArgb());
    public float MoveListFontSize => Get<ListBox>("moveListBox").Font.Size;

    /// <summary>The console offers its "[← Game Review]" link (a review is the active one).</summary>
    public bool ReviewLinkShown
    {
        get
        {
            var formatter = Get<object>("consoleFormatter");
            return formatter.GetType().GetField("_activeClassification", Flags)!.GetValue(formatter) != null;
        }
    }

    /// <summary>A toolbar button's tooltip.</summary>
    public string? ToolTipOf(string button) => Get<ToolTip>("toolTip").GetToolTip(Get<Button>(ButtonField(button)));
    /// <summary>A toolbar button's background (the theme's text colour when highlighted).</summary>
    public Color ButtonBack(string button) => Get<Button>(ButtonField(button)).BackColor;

    /// <summary>The square Square training asks for (row 0 = rank 8, col 0 = a-file).</summary>
    public (int row, int col) SquareTarget
        => (ReadTraining<int>("_trainingTargetRow"), ReadTraining<int>("_trainingTargetCol"));

    /// <summary>Clicks a board square as a user does in Square training (the board's SquareClicked).</summary>
    public void ClickSquare(int row, int col)
    {
        var handler = (Action<int, int>?)typeof(ChessBoardControl).GetField("SquareClicked", Flags)!.GetValue(Board);
        handler?.Invoke(row, col);
        Application.DoEvents();
    }

    /// <summary>Answers the current Square question right, or (with <paramref name="right"/> false) wrong.</summary>
    public void AnswerSquare(bool right)
    {
        var (row, col) = SquareTarget;
        if (right) ClickSquare(row, col); else ClickSquare(row, (col + 1) % 8);
    }

    /// <summary>The square Board Vision asks about ("e4").</summary>
    public string VisionSquare => ReadTraining<string>("_visionCurrentSquare");

    /// <summary>Answers the current Board Vision question right or wrong with its Light/Dark buttons.</summary>
    public void AnswerVision(bool right)
    {
        string sq = VisionSquare;
        bool light = ((sq[0] - 'a') + (sq[1] - '0')) % 2 == 0;
        PanelControl<Button>(light == right ? "_btnVisionLight" : "_btnVisionDark").PerformClick();
    }

    /// <summary>Sets Board Vision's Timed-mode length in seconds (the panel offers 1, 3 or 5 minutes).</summary>
    public void SetVisionTimedSeconds(int seconds) => WriteTraining("_visionGlobalDurationSeconds", seconds);

    // ── Opening training ────────────────────────────────────────────────
    /// <summary>
    /// Opens Training on Opening with <paramref name="watches"/> autoplays before recreating,
    /// on <paramref name="opening"/> as if chosen with "Choose…" ("Selected"), or with null a
    /// random one from the catalog.
    /// </summary>
    public void OpenOpeningTraining(ChessDroid.Services.OpeningEntry? opening, int watches)
    {
        Click("Training");
        PanelControl<Button>("_btnOpMode").PerformClick();
        PanelControl<RadioButton>(watches switch
        {
            1 => "_rbWatches1", 2 => "_rbWatches2", 3 => "_rbWatches3", _ => "_rbWatchesNone",
        }).Checked = true;
        if (opening == null) PanelControl<RadioButton>("_rbOpRandom").Checked = true;
        else PickOpening(opening);
    }

    /// <summary>Picks <paramref name="opening"/> as "Choose…" does (it also selects "Selected").</summary>
    public void PickOpening(ChessDroid.Services.OpeningEntry opening)
    {
        WriteTraining("_pickedOpening", opening);
        PanelControl<RadioButton>("_rbOpSelected").Checked = true;
    }

    /// <summary>The opening being trained (the one picked, or the random one of the run).</summary>
    public ChessDroid.Services.OpeningEntry? TrainingOpening
        => ReadTraining<ChessDroid.Services.OpeningEntry?>("_runOpening");

    public void ClickOpeningHint() => PanelControl<Button>("_btnOpHint").PerformClick();

    /// <summary>Waits until a wrong recreate move's red flash is over (moves count again).</summary>
    public Task WaitForOpeningUnlockAsync()
        => WaitUntil(() => !ReadTraining<bool>("_openingRecreateLocked"), "the wrong move's flash to end", 5);

    /// <summary>A wrong recreate move's flash (or the last move's pause) is on: moves are ignored.</summary>
    public bool OpeningRecreateLocked => ReadTraining<bool>("_openingRecreateLocked");

    public bool BoardMonochrome => Board.MonochromeMode;
    public bool BoardCoordinatesHidden => Board.HideCoordinates;
    public bool BoardTrainingMode => Board.TrainingMode;
    public bool MaterialStripsVisible => Get<Control>("_materialTop").Visible;

    // Square/Vision state, in Modes/Training/SquareController.cs and VisionController.cs.
    private static readonly Dictionary<string, (string controller, string field)> TrainingFields = new()
    {
        ["_trainingTargetRow"] = ("_square", "_targetRow"),
        ["_trainingTargetCol"] = ("_square", "_targetCol"),
        ["_visionCurrentSquare"] = ("_vision", "_currentSquare"),
        ["_visionGlobalDurationSeconds"] = ("_vision", "_globalDurationSeconds"),
        ["_pickedOpening"] = ("_opening", "_pickedOpening"),
        ["_runOpening"] = ("_opening", "_runOpening"),
        ["_openingRecreateLocked"] = ("_opening", "_recreateLocked"),
    };

    private (object owner, FieldInfo field) TrainingField(string name)
    {
        var (controllerName, fieldName) = TrainingFields[name];
        var controller = Get<object>(controllerName);
        return (controller, controller.GetType().GetField(fieldName, Flags)!);
    }

    private T ReadTraining<T>(string name) { var (o, f) = TrainingField(name); return (T)f.GetValue(o)!; }
    private void WriteTraining(string name, object value) { var (o, f) = TrainingField(name); f.SetValue(o, value); }

    public bool PuzzleAnalyzeVisible
    {
        get
        {
            var panel = Get<object>("_trainingPanel");
            return ((Button)panel.GetType().GetField("_btnPuzzleAnalyze", Flags)!.GetValue(panel)!).Visible;
        }
    }

    /// <summary>Switches the colour theme, as Settings does when closed with OK.</summary>
    public void SetTheme(string theme)
    {
        Get<AppConfig>("config").Theme = theme;
        Get<ChessDroid.Views.Appearance>("_appearance").ApplyTheme();
    }

    /// <summary>Every control in the window, the hidden ones (Match, Training panels) included.</summary>
    public IEnumerable<Control> AllControls()
    {
        var stack = new Stack<Control>(new[] { (Control)_form });
        while (stack.Count > 0)
        {
            var c = stack.Pop();
            yield return c;
            foreach (Control child in c.Controls) stack.Push(child);
        }
    }

    public Control MatchGamesBox => Panel.numGames;
    public Control MatchDepthBox => Panel.numDepth;

    /// <summary>Shows a drill description in the Training panel's Drill mode; returns the box showing it.</summary>
    public Control ShowDrillDescription(string text)
    {
        Training.SetMode(TrainingSubMode.Drill);
        Drills.SetDescription(text);
        var panel = Get<object>("_trainingPanel");
        return (Control)panel.GetType().GetField("_lblDrillDesc", Flags)!.GetValue(panel)!;
    }

    // ── Engine matches ───────────────────────────────────────────────────
    /// <summary>Fills in the Engine Match panel (open it first with the Match button).</summary>
    public void SetUpMatch(string whiteEngine, string blackEngine, int depth, int games = 1,
        bool adjudicate = true, bool chess960 = false, string chess960Position = "",
        bool useBook = false, bool fromPosition = false)
    {
        var files = Panel.EngineFiles.ToArray();
        Panel.cmbWhiteEngine.SelectedIndex = Array.IndexOf(files, whiteEngine);
        Panel.cmbBlackEngine.SelectedIndex = Array.IndexOf(files, blackEngine);
        Panel.cmbTimeControlType.SelectedIndex = 0;   // fixed depth
        Panel.numDepth.Value = depth;
        Panel.numGames.Value = games;
        Panel.chkAdjudicate.Checked = adjudicate;
        Panel.cmbMatchVariant.SelectedIndex = chess960 ? 1 : 0;
        Panel.txtMatch960Pos.Text = chess960Position;
        Panel.chkUseBook.Checked = useBook;
        Panel.chkFromPosition.Checked = fromPosition;
    }

    private ChessDroid.Views.MatchPanel Panel => Get<ChessDroid.Views.MatchPanel>("grpEngineMatch");

    /// <summary>A control of the Engine Match panel by its field name.</summary>
    public Control MatchControl(string field)
        => (Control)typeof(ChessDroid.Views.MatchPanel).GetField(field, Flags)!.GetValue(Panel)!;

    public void StartMatch() => Panel.btnStartMatch.PerformClick();
    public void StopMatch() => Panel.btnStopMatch.PerformClick();
    /// <summary>Disposes the match controller, as closing the window does.</summary>
    public void DisposeMatchController() => Get<ChessDroid.Modes.MatchController>("_match").Dispose();
    /// <summary>A match is on (the panel shows Stop instead of Start).</summary>
    public bool MatchOn => Panel.btnStopMatch.Visible;
    public bool MatchPanelVisible => Get<Control>("grpEngineMatch").Visible;
    public string SeriesScore => Panel.lblSeriesScore.Text;
    public string AnalysisText => Get<RichTextBox>("analysisOutput").Text;
    /// <summary>Replaces the console's text (what an analysis of a browsed position does).</summary>
    public void SetAnalysisText(string text) => Get<RichTextBox>("analysisOutput").Text = text;
    public Color WhiteClockBack => Panel.lblWhiteClock.BackColor;
    public Color BlackClockBack => Panel.lblBlackClock.BackColor;

    /// <summary>Waits for the match (or series) to start and then to finish.</summary>
    public async Task WaitForMatchEndAsync(int seconds = 240)
    {
        await WaitUntil(() => MatchOn, "the match to start", 30);
        await WaitUntil(() => !MatchOn, "the match to end", seconds);
    }

    // ── Drill Watch Engines ──────────────────────────────────────────────
    /// <summary>
    /// Opens Training's Drills and starts Watch Engines on the first position, picking the
    /// engines in its dialog as a user would.
    /// </summary>
    public async Task StartDrillWatchAsync(string whiteEngine, string blackEngine)
    {
        Click("Training");
        Training.SetMode(TrainingSubMode.Drill);
        var pick = new System.Windows.Forms.Timer { Interval = 100 };
        pick.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.OfType<DrillWatchDialog>().FirstOrDefault();
            if (dialog == null) return;
            pick.Stop();
            var names = (string[])typeof(DrillWatchDialog).GetField("_engineFileNames", Flags)!.GetValue(dialog)!;
            ((ComboBox)typeof(DrillWatchDialog).GetField("cmbWhite", Flags)!.GetValue(dialog)!).SelectedIndex = Array.IndexOf(names, whiteEngine);
            ((ComboBox)typeof(DrillWatchDialog).GetField("cmbBlack", Flags)!.GetValue(dialog)!).SelectedIndex = Array.IndexOf(names, blackEngine);
            ((Button)typeof(DrillWatchDialog).GetField("btnStart", Flags)!.GetValue(dialog)!).PerformClick();
        };
        pick.Start();
        _ = Drills.WatchAsync();
        await WaitUntil(() => DrillWatchActive, "Watch Engines to start", 30);
        pick.Dispose();
    }

    // ── Drills ───────────────────────────────────────────────────────────
    /// <summary>Opens Training on Drills, its study and position lists.</summary>
    public void OpenDrills()
    {
        Click("Training");
        PanelControl<Button>("_btnDrillMode").PerformClick();
    }

    public IReadOnlyList<string> DrillStudies => ComboItems("_cmbDrillStudy");
    public IReadOnlyList<string> DrillPositions => ComboItems("_cmbDrillChapter");
    public void SelectDrillStudy(int index) => PanelControl<ComboBox>("_cmbDrillStudy").SelectedIndex = index;
    public void SelectDrillPosition(int index) => PanelControl<ComboBox>("_cmbDrillChapter").SelectedIndex = index;
    public string DrillDescription => PanelControl<RichTextBox>("_lblDrillDesc").Text;
    public int DrillDescriptionHeight => PanelControl<RichTextBox>("_lblDrillDesc").Height;

    /// <summary>
    /// The drill panel's "Practice vs Bot" / "Stop Practice" button, when no dialog is expected
    /// (stopping, or a refusal): a Play vs Bot dialog it opens is cancelled and fails the test.
    /// </summary>
    public void ClickDrillPractice()
    {
        bool opened = false;
        var guard = new System.Windows.Forms.Timer { Interval = 100 };
        guard.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.OfType<BotSettingsDialog>().FirstOrDefault();
            if (dialog == null) return;
            opened = true;
            dialog.DialogResult = DialogResult.Cancel;
        };
        guard.Start();
        try { PanelControl<Button>("_btnDrillVsBot").PerformClick(); }
        finally { guard.Dispose(); }
        if (opened) throw new InvalidOperationException("Practice vs Bot opened its dialog");
    }
    public string DrillPracticeButtonText => PanelControl<Button>("_btnDrillVsBot").Text;
    public bool DrillBotActive => Read<bool>("DrillBotActive");

    /// <summary>The drill panel's controls a drill game locks, by user-facing name, with whether each is enabled.</summary>
    public IReadOnlyDictionary<string, bool> DrillLocks => new Dictionary<string, bool>
    {
        ["Study"] = PanelControl<Control>("_cmbDrillStudy").Enabled,
        ["Position"] = PanelControl<Control>("_cmbDrillChapter").Enabled,
        ["Load position"] = PanelControl<Control>("_btnTrainingStart").Enabled,
        ["Watch engines"] = PanelControl<Control>("_btnDrillWatchEngines").Enabled,
        ["Square"] = PanelControl<Control>("_btnSqMode").Enabled,
        ["Opening"] = PanelControl<Control>("_btnOpMode").Enabled,
        ["Puzzles"] = PanelControl<Control>("_btnPuzzleMode").Enabled,
        ["Vision"] = PanelControl<Control>("_btnVisionMode").Enabled,
        ["Drills"] = PanelControl<Control>("_btnDrillMode").Enabled,
    };

    /// <summary>Engines are looked for in <paramref name="folder"/>, with <paramref name="selected"/> the configured one.</summary>
    public void UseEngines(string folder, string selected)
    {
        Config.EnginesFolder = folder;
        Config.SelectedEngine = selected;
    }

    /// <summary>
    /// Presses "Practice vs Bot" and answers its dialog as a user would (Start, or Cancel with
    /// <paramref name="cancel"/>), dismissing the "Elo targeting not supported" notice if shown.
    /// </summary>
    public async Task StartDrillPracticeAsync(bool cancel = false)
    {
        bool answered = false;
        var pick = new System.Windows.Forms.Timer { Interval = 100 };
        pick.Tick += (_, _) =>
        {
            var notice = FindWindow(null, "Elo Targeting Not Supported");
            if (notice != IntPtr.Zero) PostMessage(notice, 0x0010, IntPtr.Zero, IntPtr.Zero);   // WM_CLOSE
            var dialog = Application.OpenForms.OfType<BotSettingsDialog>().FirstOrDefault();
            if (dialog == null || answered) return;
            answered = true;
            if (cancel) dialog.DialogResult = DialogResult.Cancel;
            else dialog.btnStart.PerformClick();
        };
        pick.Start();
        try
        {
            PanelControl<Button>("_btnDrillVsBot").PerformClick();
            await WaitUntil(() => answered, "the Practice vs Bot dialog", 10);
            await WaitUntil(() => cancel || DrillBotActive || DrillPracticeButtonText == "⚔ Practice vs Bot",
                "the practice game to start or fail", 30);
        }
        finally { pick.Dispose(); }
    }

    private List<string> ComboItems(string field)
        => PanelControl<ComboBox>(field).Items.Cast<object>().Select(o => o.ToString() ?? "").ToList();

    public bool DrillWatchActive => Read<bool>("DrillWatchActive");
    private Button DrillWatchButton
        => (Button)Get<object>("_trainingPanel").GetType().GetField("_btnDrillWatchEngines", Flags)!.GetValue(Get<object>("_trainingPanel"))!;
    public string DrillWatchButtonText => DrillWatchButton.Text;
    /// <summary>The drill panel's Watch/Stop Watch button.</summary>
    public void ClickDrillWatchButton() => DrillWatchButton.PerformClick();

    // ── Bot games ────────────────────────────────────────────────────────
    /// <summary>
    /// Starts a bot game against Stockfish 18 as the Play vs Bot dialog's OK does, from the
    /// standard start (or from the current position, as the Chess960 browser does).
    /// </summary>
    public Task StartBotAsync(ChessDroid.Models.BotSettings settings, bool fromCurrentPosition = false)
    {
        var config = Get<AppConfig>("config");
        config.EnginesFolder = EngineFactAttribute.EnginesFolder;
        config.SelectedEngine = "stockfish18.exe";
        settings.EngineFileName = "stockfish18.exe";
        return Get<ChessDroid.Modes.BotController>("_botGame").StartAsync(settings, !fromCurrentPosition);
    }

    public bool BotActive => Read<bool>("BotActive");
    public bool BoardInteractive => Board.InteractionEnabled;
    public bool BoardFlipped => Board.IsFlipped;
    public string PlayBotButton => Get<Button>("btnPlayBot").Text;
    public AppConfig Config => Get<AppConfig>("config");
    public int MoveCount => MainLine().Count;

    /// <summary>The main line's moves (SAN), first to last.</summary>
    public List<string> MainLine()
    {
        var sans = new List<string>();
        for (var n = Tree.Root; n.Children.Count > 0; n = n.Children[0]) sans.Add(n.Children[0].SanMove ?? "");
        return sans;
    }

    // ── Navigation ───────────────────────────────────────────────────────
    /// <summary>The move highlighted as the last one played (squares; row 0 = rank 8), or null.</summary>
    public (int fromRow, int fromCol, int toRow, int toCol)? LastMoveShown => Board.LastMove;

    /// <summary>The review symbol drawn on the board at the current move ("" when none).</summary>
    public string BoardAnnotation
        => (string)typeof(ChessBoardControl).GetField("_moveAnnotationSymbol", Flags)!.GetValue(Board)!;

    /// <summary>The square the review symbol is drawn on (row 0 = rank 8), or (-1, -1).</summary>
    public (int row, int col) BoardAnnotationSquare
        => ((int)typeof(ChessBoardControl).GetField("_annotationRow", Flags)!.GetValue(Board)!,
            (int)typeof(ChessBoardControl).GetField("_annotationCol", Flags)!.GetValue(Board)!);

    /// <summary>Gives the main line's move <paramref name="ply"/> (1-based) the review symbol <paramref name="symbol"/>.</summary>
    public void SetReviewSymbol(int ply, string symbol)
    {
        var node = Tree.GetMainLine()[ply - 1];
        Analysis.ReviewLookup ??= new Dictionary<MoveNode, MoveReviewResult>();
        Analysis.ReviewLookup[node] = new MoveReviewResult { Node = node, Symbol = symbol };
    }

    /// <summary>What the console is told about the move into the board's position ("recaptures" vs "wins"); null when unknown.</summary>
    public ChessDroid.Services.PreviousMove? PreviousMoveForBoard =>
        Get<ChessDroid.Services.ConsoleOutputFormatter>("consoleFormatter").PreviousMoveFor?.Invoke(Board.GetFEN());

    /// <summary>Clicks an engine line in the console to play it into the move list (<paramref name="pvUci"/> from the current position).</summary>
    public void ClickConsoleLine(string pvUci)
    {
        var formatter = Get<ChessDroid.Services.ConsoleOutputFormatter>("consoleFormatter");
        var handler = (Delegate?)typeof(ChessDroid.Services.ConsoleOutputFormatter).GetField("OnSeeLineClicked", Flags)!.GetValue(formatter);
        handler!.DynamicInvoke(pvUci, Tree.CurrentNode.FEN);
    }

    /// <summary>Clicks the eval graph at the main line's move <paramref name="ply"/> (1-based).</summary>
    public void ClickEvalGraph(int ply)
    {
        var graph = Get<EvalGraphControl>("_evalGraph");
        var handler = (Delegate?)typeof(EvalGraphControl).GetField("MoveNodeSelected", Flags)!.GetValue(graph);
        handler!.DynamicInvoke(Tree.GetMainLine()[ply - 1]);
    }

    public string AutoPlayButton => Get<Button>("btnAutoPlay").Text;

    /// <summary>Presses Backspace with the board focused, through the real message loop.</summary>
    public void PressBackspace()
    {
        Board.Focus();
        PostMessage(Board.Handle, 0x0100, (IntPtr)(int)Keys.Back, IntPtr.Zero);   // WM_KEYDOWN
        PostMessage(Board.Handle, 0x0101, (IntPtr)(int)Keys.Back, IntPtr.Zero);   // WM_KEYUP
        Application.DoEvents();
    }

    // ── Layout ───────────────────────────────────────────────────────────
    /// <summary>The three main panels left to right: B = board, M = moves, A = analysis ("BMA").</summary>
    public string PanelOrder
    {
        get
        {
            char Code(Control slot) => slot.Controls.Count == 0 ? '?'
                : slot.Controls[0] == Get<Panel>("leftPanel") ? 'B'
                : slot.Controls[0] == Get<Panel>("middlePanel") ? 'M'
                : slot.Controls[0] == Get<Panel>("rightPanel") ? 'A' : '?';
            var outer = Get<SplitContainer>("outerSplit");
            var inner = Get<SplitContainer>("splitRightPanels");
            return new string(new[] { Code(outer.Panel1), Code(inner.Panel1), Code(inner.Panel2) });
        }
    }

    /// <summary>Drags the splitter left of the second panel (outer) or between the right two (inner) to <paramref name="distance"/>.</summary>
    public void MoveSplitter(bool outer, int distance)
        => Get<SplitContainer>(outer ? "outerSplit" : "splitRightPanels").SplitterDistance = distance;

    public int SplitterDistance(bool outer) => Get<SplitContainer>(outer ? "outerSplit" : "splitRightPanels").SplitterDistance;

    /// <summary>A control's bounds in window coordinates, by its field name ("boardControl", "evalBar", ...).</summary>
    public Rectangle BoundsOf(string field)
    {
        var c = Get<Control>(field);
        return _form.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
    }

    /// <summary>A control's bounds within its parent, by field name.</summary>
    public Rectangle LocalBoundsOf(string field) => Get<Control>(field).Bounds;
    public bool VisibleOf(string field) => Get<Control>(field).Visible;
    /// <summary>Whether a control would show (its own Visible flag, whatever its parents do).</summary>
    public bool ShownFlag(string field)
        => (bool)typeof(Control).GetMethod("GetState", Flags)!.Invoke(Get<Control>(field), new object[] { 2 })!;

    public void SetWindowSize(int width, int height) { _form.Size = new Size(width, height); Application.DoEvents(); }

    /// <summary>The captured pieces and material lead shown above and below the board.</summary>
    public (string top, int topLead, string bottom, int bottomLead) MaterialStrips
    {
        get
        {
            (string, int) Read(string field)
            {
                var strip = Get<MaterialStripControl>(field);
                var pieces = (char[])typeof(MaterialStripControl).GetField("_pieces", Flags)!.GetValue(strip)!;
                return (new string(pieces), (int)typeof(MaterialStripControl).GetField("_advantage", Flags)!.GetValue(strip)!);
            }
            var (t, tl) = Read("_materialTop");
            var (b, bl) = Read("_materialBottom");
            return (t, tl, b, bl);
        }
    }

    /// <summary>The piece set on the board and on the two material strips.</summary>
    public (string board, string top, string bottom) PieceSets
    {
        get
        {
            string Strip(string field) => (string)typeof(MaterialStripControl).GetField("_templateSet", Flags)!.GetValue(Get<MaterialStripControl>(field))!;
            return ((string)typeof(ChessBoardControl).GetField("currentTemplateSet", Flags)!.GetValue(Board)!, Strip("_materialTop"), Strip("_materialBottom"));
        }
    }

    public IReadOnlyList<string> PieceSetChoices => Get<ComboBox>("cmbPieces").Items.Cast<object>().Select(o => o.ToString() ?? "").ToList();
    public string PieceSetPicked => Get<ComboBox>("cmbPieces").SelectedItem?.ToString() ?? "";
    public void PickPieceSet(string name) => Get<ComboBox>("cmbPieces").SelectedItem = name;

    public IReadOnlyList<string> BoardColorChoices => Get<ComboBox>("cmbBoardColor").Items.Cast<object>().Select(o => o.ToString() ?? "").ToList();
    public int BoardColorPicked => Get<ComboBox>("cmbBoardColor").SelectedIndex;
    public void PickBoardColor(int index) => Get<ComboBox>("cmbBoardColor").SelectedIndex = index;

    /// <summary>The board's square colours and colour modes.</summary>
    public (Color light, Color dark, bool rainbow, bool wave, bool mono) BoardColors
        => ((Color)typeof(ChessBoardControl).GetField("lightSquareColor", Flags)!.GetValue(Board)!,
            (Color)typeof(ChessBoardControl).GetField("darkSquareColor", Flags)!.GetValue(Board)!,
            Board.RainbowMode, Board.WaveMode, Board.MonochromeMode);

    /// <summary>
    /// Opens a picker's list ("pieces" or "colors"), lets <paramref name="whileOpen"/> change the
    /// board as hovering does, and closes it with Escape (nothing picked).
    /// </summary>
    public void BrowsePickerWithoutPicking(string picker, Action<ChessBoardControl> whileOpen)
    {
        var combo = Get<ComboBox>(picker == "pieces" ? "cmbPieces" : "cmbBoardColor");
        Raise(combo, "OnDropDown");
        whileOpen(Board);
        Raise(combo, "OnDropDownClosed");
    }

    private static void Raise(Control c, string method)
        => c.GetType().GetMethod(method, Flags, new[] { typeof(EventArgs) })!.Invoke(c, new object[] { EventArgs.Empty });

    // ── Analysis ─────────────────────────────────────────────────────────
    /// <summary>
    /// Starts the analysis engine (Stockfish 18) at a fixed depth, as choosing it in Settings
    /// does, and waits for the start position's analysis.
    /// </summary>
    public async Task StartAnalysisEngineAsync(int depth)
    {
        var config = Get<AppConfig>("config");
        config.EnginesFolder = EngineFactAttribute.EnginesFolder;
        config.SelectedEngine = "stockfish18.exe";
        config.EngineDepth = depth;
        await (Task)Invoke("InitializeEngineAsync")!;
        if (config.ContinuousAnalysis)   // live lines never complete: wait for the first depth
            await WaitUntil(() => Status.StartsWith("depth ", StringComparison.Ordinal), "the live analysis", 30);
        else
            await WaitForAnalysisAsync();
    }

    /// <summary>Takes the analysis engine's process away: from here on only what is already known can be shown.</summary>
    public void StopAnalysisEngineProcess() => Get<ChessDroid.Services.ChessEngineService>("engineService").Dispose();

    private ChessDroid.Models.CachedAnalysis CurrentCached
        => Analysis.Cache[ChessDroid.Modes.AnalysisController.PositionKey(Tree.CurrentNode.FEN)];
    /// <summary>Match positions whose judge was cut short and that still wait for the full depth.</summary>
    public int ProvisionalCount => Analysis.Cache.Values.Count(a => a.Provisional);
    public int CurrentLineCount => CurrentCached.PVs.Count;
    public double? CurrentCachedEval => ChessDroid.Services.MovesExplanation.ParseEvaluation(CurrentCached.Evaluation);
    public double? CurrentNodeEval => Tree.CurrentNode.Evaluation;

    /// <summary>Does <paramref name="action"/> (a move, a key, loading a position) and waits for the new position's analysis.</summary>
    public Task AnalyseAfter(Action action)
    {
        Get<Label>("lblStatus").Text = "";   // the previous position's "Analysis complete" must not count
        action();
        return WaitForAnalysisAsync();
    }

    /// <summary>Waits until the position on the board has been analysed (fixed depth).</summary>
    public Task WaitForAnalysisAsync()
        => WaitUntil(() => Status.StartsWith("Analysis complete", StringComparison.Ordinal)
                           || Status.StartsWith("Checkmate", StringComparison.Ordinal)
                           || Status.StartsWith("Stalemate", StringComparison.Ordinal), "the analysis", 30);

    /// <summary>The board's arrows (from-to squares, e.g. "e2e4"): engine lines, book moves, threats.</summary>
    public List<string> EngineArrows => Arrows("engineArrows");
    public List<string> BookArrows => Arrows("_bookArrows");
    public List<string> ThreatArrows => Arrows("_threatArrows");

    private List<string> Arrows(string field)
    {
        var list = (System.Collections.IEnumerable)typeof(ChessBoardControl).GetField(field, Flags)!.GetValue(Board)!;
        var result = new List<string>();
        foreach (var o in list)
        {
            var t = (System.Runtime.CompilerServices.ITuple)o;
            result.Add($"{(char)('a' + (int)t[1]!)}{8 - (int)t[0]!}{(char)('a' + (int)t[3]!)}{8 - (int)t[2]!}");
        }
        return result;
    }

    /// <summary>
    /// Clicks Analyze, sets the depth in its dialog and presses Analyze there, as a user
    /// does; returns once the review is running.
    /// </summary>
    public async Task ClickAnalyzeAsync(int depth)
    {
        var pick = new System.Windows.Forms.Timer { Interval = 50 };
        pick.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == "Analyze Game");
            if (dialog == null) return;
            pick.Stop();
            dialog.Controls.OfType<NumericUpDown>().Single().Value = depth;
            ((Button)dialog.AcceptButton!).PerformClick();
        };
        pick.Start();
        try
        {
            Click("Analyze");
            await WaitUntil(() => ReviewRunning, "the review to start");
        }
        finally { pick.Dispose(); }
    }

    public string ButtonText(string button) => Get<Button>(ButtonField(button)).Text;

    /// <summary>Starts Analyze (game review) of the main line at <paramref name="depth"/>, as its dialog's OK does.</summary>
    public Task StartReview(int depth) => (Task)Invoke("ClassifyMoves", Tree.GetMainLine(), depth)!;
    public bool ReviewRunning => Analysis.ReviewRunning;
    public void CancelReview() => Invoke("CancelClassification");
    /// <summary>
    /// The move list's font can still draw. A disposed one makes every row fall back to plain
    /// text: no review symbols, no colours.
    /// </summary>
    public bool MoveListFontUsable
    {
        get
        {
            try { _ = Get<ChessDroid.Views.MoveListView>("moveListBox").Font.GetHeight(); return true; }
            catch (ArgumentException) { return false; }
        }
    }

    /// <summary>The review symbol ("??", "!", ...) shown next to the main line's move <paramref name="ply"/> (1-based).</summary>
    public string? ReviewSymbol(int ply)
    {
        // Read through the move list's own provider: what its rows are drawn from.
        var node = Tree.GetMainLine()[ply - 1];
        var list = Get<ChessDroid.Views.MoveListView>("moveListBox");
        return AnalysisBoardForm.ReviewSymbolFor(list.ReviewProvider(), node);
    }
    /// <summary>The eval graph's point for the main line's move <paramref name="ply"/> (1-based).</summary>
    public double? MoveEval(int ply) => Tree.GetMainLine()[ply - 1].Evaluation;
    public void SetMoveEval(int ply, double pawns) => Tree.GetMainLine()[ply - 1].Evaluation = pawns;

    /// <summary>Runs auto-play to its end; the eval bar as it stood when each move gave way to the next.</summary>
    public async Task<Dictionary<string, string>> EvalBarDuringAutoPlayAsync(int intervalMs)
    {
        Config.AutoPlayInterval = intervalMs;
        var seen = new Dictionary<string, string>();
        Click("Auto Play");
        while (AutoPlayButton == "||")
        {
            if (CurrentSan != "") seen[CurrentSan] = EvalBar;
            await Task.Delay(10);
        }
        return seen;
    }

    /// <summary>What the eval bar heads for: centipawns (White's view), or "M3" / "M-2" for a mate.</summary>
    public string EvalBar
    {
        get
        {
            var bar = Get<EvalBarControl>("evalBar");
            T F<T>(string name) => (T)typeof(EvalBarControl).GetField(name, Flags)!.GetValue(bar)!;
            return F<bool>("isMate") ? "M" + F<int>("mateIn") : F<double>("_targetEvaluation").ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    // ── Settings ─────────────────────────────────────────────────────────
    /// <summary>
    /// Opens Settings (⚙), lets <paramref name="change"/> set its controls by name as a user
    /// would ("cmbArrowCount", "chkShowExplanations", ...), presses Save and closes the
    /// "Settings saved" message.
    /// </summary>
    public async Task ApplySettingsAsync(Action<Func<string, Control>> change)
    {
        bool changed = false;
        var timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += (_, _) =>
        {
            var settings = Application.OpenForms.OfType<SettingsForm>().FirstOrDefault();
            if (settings != null && settings.Visible && !changed)
            {
                changed = true;
                change(name => (Control)typeof(SettingsForm).GetField(name, Flags)!.GetValue(settings)!);
                ((Button)typeof(SettingsForm).GetField("btnSave", Flags)!.GetValue(settings)!).PerformClick();
            }
            IntPtr box = FindWindow(null, "Success");
            if (box != IntPtr.Zero) PostMessage(box, 0x0010, IntPtr.Zero, IntPtr.Zero);   // WM_CLOSE
        };
        timer.Start();
        try
        {
            Invoke("BtnSettings_Click", null, EventArgs.Empty);
            await WaitUntil(() => changed && !Application.OpenForms.OfType<SettingsForm>().Any(), "Settings to close");
        }
        finally { timer.Dispose(); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string windowName);

    /// <summary>Plays a move on the board as the user would (drag/click).</summary>
    public void UserMove(string uci) { Board.MakeMove(uci); Application.DoEvents(); }

    /// <summary>
    /// Plays <paramref name="uci"/> by clicking its two squares with the mouse: unlike
    /// <see cref="UserMove"/>, refused when the board takes no moves.
    /// </summary>
    public void ClickMove(string uci)
    {
        var board = Board;
        int square = Math.Min(board.Width, board.Height) / 8;
        foreach (var at in new[] { uci[..2], uci[2..4] })
        {
            int col = at[0] - 'a', row = '8' - at[1];              // from White's side
            if (board.IsFlipped) { col = 7 - col; row = 7 - row; }
            int x = (board.Width - 8 * square) / 2 + col * square + square / 2;
            int y = (board.Height - 8 * square) / 2 + row * square + square / 2;
            var lParam = (IntPtr)((y << 16) | x);
            SendMessage(board.Handle, 0x0201, (IntPtr)1, lParam);   // WM_LBUTTONDOWN (MK_LBUTTON)
            SendMessage(board.Handle, 0x0202, IntPtr.Zero, lParam); // WM_LBUTTONUP
            Application.DoEvents();
        }
    }

    /// <summary>The moves (SAN) played from the start position: the game's first move and its variations.</summary>
    public IReadOnlyList<string> StartChildren => Tree.Root.Children.Select(c => c.SanMove ?? "").ToList();

    /// <summary>Waits (pumping messages) until <paramref name="done"/> holds; fails after <paramref name="seconds"/>.</summary>
    public static async Task WaitUntil(Func<bool> done, string what, int seconds = 20)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (!done())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException("Timed out waiting for: " + what);
            await Task.Delay(50);
        }
    }

    // A field, or (after an extraction) a property of the same name.
    private T Read<T>(string name)
    {
        var f = typeof(AnalysisBoardForm).GetField(name, Flags);
        if (f != null) return (T)f.GetValue(_form)!;
        var p = typeof(AnalysisBoardForm).GetProperty(name, Flags)
                ?? throw new MissingMemberException(nameof(AnalysisBoardForm), name);
        return (T)p.GetValue(_form)!;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    // ── PGN, library, openings ───────────────────────────────────────────
    /// <summary>The players shown on the board (White's label, Black's label; null when hidden).</summary>
    public (string? white, string? black) PlayerLabels
    {
        get
        {
            string? Shown(string field) { var l = Get<Label>(field); return l.Visible ? l.Text : null; }
            return (Shown("_lblWhiteEngineInfo"), Shown("_lblBlackEngineInfo"));
        }
    }

    /// <summary>The evaluation stored on the main line's move <paramref name="ply"/> (1-based; the eval graph's).</summary>
    public double? MoveEvaluation(int ply) => Tree.GetMainLine()[ply - 1].Evaluation;

    /// <summary>Opens Import PGN and cancels it; returns its background and text box colours.</summary>
    public (Color dialog, Color box) ImportDialogColors()
    {
        Color dialog = default, box = default;
        WithDialogs(() => Click("Import PGN"), ImportDialogStep(d => { dialog = d.BackColor; box = PasteBox(d).BackColor; }, cancel: true));
        return (dialog, box);
    }

    /// <summary>Points Save / Library at a library in <paramref name="folder"/> (its Games/ subfolder), not the app's.</summary>
    public void UseLibrary(string folder) => SetLibrary(new ChessDroid.Services.GameLibraryService(folder));

    /// <summary>Clicks Import PGN, pastes <paramref name="text"/> and presses Import (or Cancel).</summary>
    public void ClickImportPgn(string text, bool cancel = false, params Func<bool>[] then)
        => WithDialogs(() => Click("Import PGN"), new[] { ImportDialogStep(d => PasteBox(d).Text = text, cancel) }.Concat(then).ToArray());

    /// <summary>Clicks Import PGN, uses its Open File... button on <paramref name="path"/>, then presses Import.</summary>
    public void ClickImportPgnFromFile(string path)
    {
        bool opened = false;
        WithDialogs(() => Click("Import PGN"),
            () =>
            {
                var d = OpenDialog("Import PGN");
                if (d == null || opened) return false;
                opened = true;
                // The file dialog is modal inside this click: queue its handling first.
                d.BeginInvoke(() => d.Controls.OfType<Button>().Single(b => b.Text == "Open File...").PerformClick());
                return true;
            },
            FileDialogStep(path),
            ImportDialogStep(_ => { }, cancel: false));
    }

    /// <summary>A step for the multi-game picker: selects games (0-based rows) and presses Load.</summary>
    public static Func<bool> PickGame(int row) => () =>
    {
        var picker = Application.OpenForms.OfType<PgnGamePickerDialog>().FirstOrDefault(f => f.Visible);
        if (picker == null) return false;
        SelectRows(picker, row);
        AllControls(picker).OfType<Button>().Single(b => b.Text == "Load").PerformClick();
        return true;
    };

    /// <summary>A step for the multi-game picker: selects games, presses Save to Library, then Cancel.</summary>
    public static Func<bool> SaveGamesToLibraryFromPicker(params int[] rows) => () =>
    {
        var picker = Application.OpenForms.OfType<PgnGamePickerDialog>().FirstOrDefault(f => f.Visible);
        if (picker == null) return false;
        SelectRows(picker, rows);
        AllControls(picker).OfType<Button>().Single(b => b.Text == "Save to Library").PerformClick();
        ((Button)picker.CancelButton!).PerformClick();
        return true;
    };

    /// <summary>Clicks Export PGN and saves to <paramref name="path"/> in its file dialog.</summary>
    public void ClickExportPgn(string path) => WithDialogs(() => Click("Export PGN"), FileDialogStep(path));

    /// <summary>Clicks Library and opens the saved game with this id.</summary>
    public void OpenFromLibrary(string id) => WithDialogs(() => Click("Library"), () =>
    {
        var dialog = Application.OpenForms.OfType<GameLibraryDialog>().FirstOrDefault(f => f.Visible);
        if (dialog == null) return false;
        var list = AllControls(dialog).OfType<ListView>().Single();
        foreach (ListViewItem item in list.Items) item.Selected = ((SavedGame)item.Tag!).Id == id;
        AllControls(dialog).OfType<Button>().Single(b => b.Text == "Open").PerformClick();
        return true;
    });

    /// <summary>Clicks Openings, searches <paramref name="search"/>, loads the first match; returns its moves.</summary>
    public string LoadOpening(string search)
    {
        string moves = "";
        WithDialogs(() => Click("Openings"), () =>
        {
            var dialog = Application.OpenForms.OfType<OpeningExplorerDialog>().FirstOrDefault(f => f.Visible);
            if (dialog == null) return false;
            T F<T>(string name) => (T)typeof(OpeningExplorerDialog).GetField(name, Flags)!.GetValue(dialog)!;
            F<TextBox>("txtSearch").Text = search;
            var grid = F<DataGridView>("grid");
            grid.ClearSelection();
            grid.Rows[0].Selected = true;
            moves = F<Label>("lblMoves").Text;
            F<Button>("btnLoad").PerformClick();
            return true;
        });
        return moves;
    }

    /// <summary>Clicks a toolbar button; true if a dialog opened (it is closed again).</summary>
    public bool ClickShowsADialog(string button)
    {
        bool shown = false;
        var timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += (_, _) =>
        {
            foreach (var f in Application.OpenForms.Cast<Form>().Where(f => f is not AnalysisBoardForm && f.Visible).ToList())
            { shown = true; f.Close(); }
        };
        timer.Start();
        try { Click(button); }
        finally { timer.Dispose(); }
        return shown;
    }

    // Opens a dialog with `open` (modal) and plays `steps` in order as its dialogs appear. A
    // dialog left open after 15 s is closed so the test fails instead of hanging.
    private static void WithDialogs(Action open, params Func<bool>[] steps)
    {
        int next = 0;
        Exception? error = null;
        var deadline = DateTime.UtcNow.AddSeconds(15);
        var timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += (_, _) =>
        {
            // A step's error must fail the test, not reach WinForms (its "unhandled exception"
            // window would wait for a click): keep it, close the dialogs, rethrow after.
            try { if (error == null && next < steps.Length && steps[next]()) next++; }
            catch (Exception ex) { error = ex; deadline = DateTime.MinValue; }
            if (DateTime.UtcNow > deadline)
            {
                foreach (var f in Application.OpenForms.Cast<Form>().Where(f => f is not AnalysisBoardForm).ToList()) f.Close();
                IntPtr native = ThreadDialog();
                if (native != IntPtr.Zero) PostMessage(native, 0x0010, IntPtr.Zero, IntPtr.Zero);   // WM_CLOSE
            }
        };
        timer.Start();
        try { open(); }
        finally { timer.Dispose(); }
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        if (next < steps.Length)
            throw new InvalidOperationException($"Dialog step {next + 1} of {steps.Length} never happened");
    }

    private static Form? OpenDialog(string title)
        => Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == title && f.Visible);

    private static TextBox PasteBox(Form importDialog) => importDialog.Controls.OfType<TextBox>().Single(t => t.Multiline);

    private static Func<bool> ImportDialogStep(Action<Form> fill, bool cancel) => () =>
    {
        var d = OpenDialog("Import PGN");
        if (d == null || ThreadDialog() != IntPtr.Zero) return false;
        fill(d);
        ((Button)(cancel ? d.CancelButton! : d.AcceptButton!)).PerformClick();
        return true;
    };

    // A step for the Windows Open/Save file dialog: types the path and presses its OK button.
    private static Func<bool> FileDialogStep(string path) => () =>
    {
        IntPtr dialog = ThreadDialog();
        if (dialog == IntPtr.Zero) return false;
        IntPtr name = FileNameBox(dialog);
        if (name == IntPtr.Zero) return false;
        // Typed, as a user would: the Save dialog ignores text set directly (WM_SETTEXT).
        SendMessage(name, 0x00B1, IntPtr.Zero, (IntPtr)(-1));  // EM_SETSEL: all, so typing replaces it
        foreach (char ch in path) SendMessage(name, 0x0102, (IntPtr)ch, IntPtr.Zero);   // WM_CHAR
        if (WindowText(name, path.Length + 2) != path) return false;
        PostMessage(name, 0x0100, (IntPtr)0x0D, IntPtr.Zero);   // Enter in the box (WM_KEYDOWN VK_RETURN)
        PostMessage(name, 0x0101, (IntPtr)0x0D, IntPtr.Zero);
        return true;
    };

    // The file name box: control id cmb13 (0x47C) in the Open dialog; in the Save dialog an
    // Edit with id 1001 inside a combo box. Its text is set on the Edit inside it.
    private static IntPtr FileNameBox(IntPtr dialog)
    {
        IntPtr box = IntPtr.Zero, saveEdit = IntPtr.Zero;
        EnumChildWindows(dialog, (h, _) =>
        {
            int id = GetDlgCtrlID(h);
            if (id == 0x47C) { box = h; return false; }
            if (id == 1001 && saveEdit == IntPtr.Zero && ClassName(h) == "Edit")
                saveEdit = h;
            return true;
        }, IntPtr.Zero);
        if (box == IntPtr.Zero) return saveEdit;
        IntPtr edit = FindWindowEx(box, IntPtr.Zero, "Edit", null);
        if (edit == IntPtr.Zero)
        {
            IntPtr combo = FindWindowEx(box, IntPtr.Zero, "ComboBox", null);
            if (combo != IntPtr.Zero) edit = FindWindowEx(combo, IntPtr.Zero, "Edit", null);
        }
        return edit != IntPtr.Zero ? edit : box;
    }

    private static void SelectRows(Form dialog, params int[] rows)
    {
        var list = AllControls(dialog).OfType<ListView>().Single();
        foreach (ListViewItem item in list.Items) item.Selected = rows.Contains(item.Index);
    }

    private static IEnumerable<Control> AllControls(Control root)
        => root.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(AllControls(c)));

    // A visible Windows common dialog (class #32770) opened by this thread.
    private static IntPtr ThreadDialog()
    {
        IntPtr found = IntPtr.Zero;
        EnumThreadWindows(GetCurrentThreadId(), (h, _) =>
        {
            if (ClassName(h) == "#32770" && IsWindowVisible(h)) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool EnumThreadWindows(uint threadId, EnumWindowsProc callback, IntPtr lParam);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, char[] name, int max);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetDlgItem(IntPtr dialog, int id);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetDlgCtrlID(IntPtr hWnd);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, char[] text, int max);
    private static string ClassName(IntPtr hWnd) { var b = new char[64]; int n = GetClassName(hWnd, b, b.Length); return n > 0 ? new string(b, 0, n) : ""; }
    private static string WindowText(IntPtr hWnd, int max) { var b = new char[max]; int n = GetWindowText(hWnd, b, b.Length); return n > 0 ? new string(b, 0, n) : ""; }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? windowName);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr SendMessageText(IntPtr hWnd, int msg, IntPtr wParam, string text);

    private void SetLibrary(ChessDroid.Services.GameLibraryService library) => Game.Library = library;

    // ── Internals ────────────────────────────────────────────────────────
    private ChessBoardControl Board => Get<ChessBoardControl>("boardControl");
    private MoveTree Tree => Get<MoveTree>("moveTree");
    private ChessDroid.Modes.Training.DrillController Drills => Get<ChessDroid.Modes.Training.DrillController>("_drills");
    private ChessDroid.Modes.AnalysisController Analysis => Get<ChessDroid.Modes.AnalysisController>("_analysis");
    private ChessDroid.Modes.GameRecordController Game => Get<ChessDroid.Modes.GameRecordController>("_game");
    private ChessDroid.Modes.Training.TrainingShell Training => Get<ChessDroid.Modes.Training.TrainingShell>("_training");

    private static string ButtonField(string button) => button switch
    {
        "New Game" => "btnNewGame",
        "Flip" => "btnFlipBoard",
        "Take Back" => "btnTakeBack",
        "Previous" => "btnPrevMove",
        "Next" => "btnNextMove",
        "Auto Play" => "btnAutoPlay",
        "Play Bot" => "btnPlayBot",
        "Edit Position" => "btnEditPosition",
        "Training" => "btnTraining",
        "Match" => "btnMatch",
        "Tournament" => "btnTournament",
        "960" => "btnChess960",
        "Load FEN" => "btnLoadFen",
        "Import PGN" => "btnImportPgn",
        "Export PGN" => "btnExportPgn",
        "Save" => "btnSaveToLibrary",
        "Library" => "btnOpenLibrary",
        "Openings" => "btnOpenings",
        "Analyze" => "btnClassifyMoves",
        "Settings" => "btnSettings",
        "Copy FEN" => "btnCopyFen",
        _ => throw new ArgumentException("Unknown button: " + button),
    };

    private T Get<T>(string field)
        => (T)(typeof(AnalysisBoardForm).GetField(field, Flags)
               ?? throw new MissingFieldException(nameof(AnalysisBoardForm), field)).GetValue(_form)!;

    private object? Invoke(string method, params object?[] args)
        => (typeof(AnalysisBoardForm).GetMethod(method, Flags)
            ?? throw new MissingMethodException(nameof(AnalysisBoardForm), method)).Invoke(_form, args);
}
