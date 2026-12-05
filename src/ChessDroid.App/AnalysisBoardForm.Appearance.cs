using ChessDroid.Controls;
using ChessDroid.Views;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form, IAppearanceHost
    {
        #region What Views/Appearance uses of the window

        AppConfig IAppearanceHost.Config => config;
        Control IAppearanceHost.Window => this;
        ChessBoardControl IAppearanceHost.Board => boardControl;
        MaterialStripControl? IAppearanceHost.StripTop => _materialTop;
        MaterialStripControl? IAppearanceHost.StripBottom => _materialBottom;
        Label IAppearanceHost.WhitePlayer => _lblWhiteEngineInfo;
        Label IAppearanceHost.BlackPlayer => _lblBlackEngineInfo;
        RichTextBox IAppearanceHost.Console => analysisOutput;
        MoveListView IAppearanceHost.MoveList => moveListBox;
        EvalGraphControl? IAppearanceHost.EvalGraph => _evalGraph;
        BoardLayout IAppearanceHost.Layout => _layout;
        BoardStylePickers? IAppearanceHost.Pickers => _pickers;
        void IAppearanceHost.ShowFen() => UpdateFenDisplay();
        void IAppearanceHost.RefreshEvalGraph() => RefreshEvalGraph();
        void IAppearanceHost.ApplyTrainingTheme() => _training.ApplyTheme();
        void IAppearanceHost.ClearConsole() => consoleFormatter?.Clear();
        void IAppearanceHost.Analyze() => _ = TriggerAutoAnalysis();
        bool IAppearanceHost.CanPost => IsHandleCreated;
        void IAppearanceHost.Post(Action action) => BeginInvoke(action);

        #endregion
    }
}
