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
    public bool Is960 => Get<bool>("_chess960Active");
    public bool BoardIs960 => Board.Chess960Mode;
    public bool BadgeVisible => Get<Label>("lblChess960Badge").Visible;
    public bool TrainingOpen => Get<bool>("_trainingUiVisible");
    public IReadOnlyList<string> MoveListRows
        => Get<ListBox>("moveListBox").Items.Cast<object>().Select(o => o.ToString() ?? "").ToList();
    public int SelectedRow => Get<ListBox>("moveListBox").SelectedIndex;
    public string CurrentSan => Tree.CurrentNode.SanMove ?? "";
    public IReadOnlyList<string> LegalMoves => Board.GetAllLegalMovesUci();

    /// <summary>Is the toolbar button for this action enabled? Names are the user-facing buttons.</summary>
    public bool Enabled(string button) => Get<Button>(ButtonField(button)).Enabled;

    // ── Actions ──────────────────────────────────────────────────────────
    public void LoadFen(string fen) { Get<TextBox>("txtFen").Text = fen; Click("Load FEN"); }
    public void ImportPgn(string pgn) => Invoke("ImportPgn", pgn);
    public string ExportPgn() => (string)Invoke("GeneratePgn", null, null)!;
    public void Click(string button) => Get<Button>(ButtonField(button)).PerformClick();
    public bool Key(Keys keys)
    {
        var msg = Message.Create(_form.Handle, 0x0100, (IntPtr)(int)(keys & Keys.KeyCode), IntPtr.Zero);
        return (bool)typeof(AnalysisBoardForm).GetMethod("ProcessCmdKey", Flags)!.Invoke(_form, new object[] { msg, keys })!;
    }

    // ── Internals ────────────────────────────────────────────────────────
    private ChessBoardControl Board => Get<ChessBoardControl>("boardControl");
    private MoveTree Tree => Get<MoveTree>("moveTree");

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
        _ => throw new ArgumentException("Unknown button: " + button),
    };

    private T Get<T>(string field)
        => (T)(typeof(AnalysisBoardForm).GetField(field, Flags)
               ?? throw new MissingFieldException(nameof(AnalysisBoardForm), field)).GetValue(_form)!;

    private object? Invoke(string method, params object?[] args)
        => (typeof(AnalysisBoardForm).GetMethod(method, Flags)
            ?? throw new MissingMethodException(nameof(AnalysisBoardForm), method)).Invoke(_form, args);
}
