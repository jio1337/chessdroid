using ChessDroid.Services;
using System.Diagnostics;
using ChessDroid.Controls;

namespace ChessDroid.Views
{
    /// <summary>
    /// The toolbar's piece-set and board-colour pickers: what they list, what a pick applies
    /// (and saves), and the preview while hovering an open list, put back when it closes
    /// without a pick.
    /// </summary>
    internal sealed class BoardStylePickers : IDisposable
    {
        private readonly AppConfig config;
        private readonly ComboBox cmbPieces;
        private readonly ComboBox cmbBoardColor;
        private readonly ChessBoardControl boardControl;
        private readonly MaterialStripControl? _materialTop;
        private readonly MaterialStripControl? _materialBottom;

        // Piece set before the list opened (put back when it closes without a pick).
        private string _hoverPreviewSaved = "";
        private int    _pieceSavedIndex = -1;
        private System.Windows.Forms.Timer? _hoverPreviewTimer;

        // Board colours before the list opened.
        private string _boardColorSavedLight = "";
        private string _boardColorSavedDark = "";
        private bool _boardColorSavedRainbow;
        private bool _boardColorSavedWave;
        private bool _boardColorSavedMonochrome;
        private int  _boardColorSavedIndex = -1;
        private System.Windows.Forms.Timer? _boardColorHoverTimer;

        public BoardStylePickers(AppConfig config, ComboBox pieces, ComboBox boardColor, ChessBoardControl board,
            MaterialStripControl? stripTop, MaterialStripControl? stripBottom)
        {
            this.config = config;
            cmbPieces = pieces;
            cmbBoardColor = boardColor;
            boardControl = board;
            _materialTop = stripTop;
            _materialBottom = stripBottom;
        }

        // ── Piece sets ───────────────────────────────────────────────────

        /// <summary>Lists the piece sets in Templates/ and shows the configured one (or the first).</summary>
        public void ListPieceSets()
        {
            // Wire hover-preview events once (guard against double-subscribe on re-populate)
            cmbPieces.DropDown     -= CmbPieces_DropDown;
            cmbPieces.DropDownClosed -= CmbPieces_DropDownClosed;
            cmbPieces.DropDown     += CmbPieces_DropDown;
            cmbPieces.DropDownClosed += CmbPieces_DropDownClosed;

            if (_hoverPreviewTimer == null)
            {
                _hoverPreviewTimer = new System.Windows.Forms.Timer { Interval = 50 };
                _hoverPreviewTimer.Tick += HoverPreviewTimer_Tick;
            }

            try
            {
                string templatesFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Templates");
                cmbPieces.Items.Clear();

                if (Directory.Exists(templatesFolder))
                {
                    string[] siteFolders = Directory.GetDirectories(templatesFolder);
                    foreach (string folder in siteFolders)
                    {
                        cmbPieces.Items.Add(Path.GetFileName(folder));
                    }
                }

                // Select configured site or default to first available
                string? templateToUse = null;
                if (!string.IsNullOrEmpty(config?.SelectedSite) && cmbPieces.Items.Contains(config.SelectedSite))
                {
                    cmbPieces.SelectedItem = config.SelectedSite;
                    templateToUse = config.SelectedSite;
                }
                else if (cmbPieces.Items.Count > 0)
                {
                    // The saved set is gone (or none was saved): Lichess, the default, if it is there.
                    // The config follows, since the position editor and tournament boards read it.
                    templateToUse = cmbPieces.Items.Contains("Lichess") ? "Lichess" : cmbPieces.Items[0]?.ToString();
                    cmbPieces.SelectedItem = templateToUse;
                    if (config != null && templateToUse != null) config.SelectedSite = templateToUse;
                }

                // Explicitly update the board (event might not fire during init)
                if (!string.IsNullOrEmpty(templateToUse))
                {
                    boardControl.SetTemplateSet(templateToUse);
                    _materialTop?.SetTemplateSet(templateToUse);
                    _materialBottom?.SetTemplateSet(templateToUse);
                }
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "Piece templates");
            }
        }

        /// <summary>A piece set was picked: on the board and strips, and saved.</summary>
        public void PieceSetPicked()
        {
            string? selectedTemplate = cmbPieces.SelectedItem?.ToString();
            if (!string.IsNullOrEmpty(selectedTemplate))
            {
                boardControl.SetTemplateSet(selectedTemplate);
                _materialTop?.SetTemplateSet(selectedTemplate);
                _materialBottom?.SetTemplateSet(selectedTemplate);

                if (config != null && config.SelectedSite != selectedTemplate)
                {
                    config.SelectedSite = selectedTemplate;
                    config.Save();
                }
            }
        }

        private void CmbPieces_DropDown(object? sender, EventArgs e)
        {
            _hoverPreviewSaved = cmbPieces.SelectedItem?.ToString() ?? "";
            _pieceSavedIndex   = cmbPieces.SelectedIndex;
            boardControl.PreloadTemplateSets(cmbPieces.Items.Cast<object>().Select(i => i.ToString() ?? "").Where(s => s != ""));
            _hoverPreviewTimer?.Start();
        }

        private void HoverPreviewTimer_Tick(object? sender, EventArgs e)
        {
            int? idx = ComboBoxHoverHelper.GetHoveredIndex(cmbPieces);
            if (idx == null) return;
            string? hovered = cmbPieces.Items[idx.Value]?.ToString();
            if (string.IsNullOrEmpty(hovered)) return;
            boardControl.SetTemplateSet(hovered);
            _materialTop?.SetTemplateSet(hovered);
            _materialBottom?.SetTemplateSet(hovered);
        }

        private void CmbPieces_DropDownClosed(object? sender, EventArgs e)
        {
            _hoverPreviewTimer?.Stop();

            // If index changed, user committed — SelectedIndexChanged will apply and save
            if (cmbPieces.SelectedIndex != _pieceSavedIndex) return;

            // User cancelled — revert board visuals (combo is already at saved index)
            if (!string.IsNullOrEmpty(_hoverPreviewSaved))
            {
                boardControl.SetTemplateSet(_hoverPreviewSaved);
                _materialTop?.SetTemplateSet(_hoverPreviewSaved);
                _materialBottom?.SetTemplateSet(_hoverPreviewSaved);
            }
        }

        // ── Board colours ────────────────────────────────────────────────

        /// <summary>Lists the colour presets (then Rainbow, Wave, Monochromatic) and shows the board's current one.</summary>
        public void ListBoardColors()
        {
            cmbBoardColor.DropDown     -= CmbBoardColor_DropDown;
            cmbBoardColor.DropDownClosed -= CmbBoardColor_DropDownClosed;
            cmbBoardColor.DropDown     += CmbBoardColor_DropDown;
            cmbBoardColor.DropDownClosed += CmbBoardColor_DropDownClosed;

            if (_boardColorHoverTimer == null)
            {
                _boardColorHoverTimer = new System.Windows.Forms.Timer { Interval = 50 };
                _boardColorHoverTimer.Tick += BoardColorHoverTimer_Tick;
            }

            cmbBoardColor.Items.Clear();
            foreach (var (name, _, _) in SettingsForm.ColorPresets)
                cmbBoardColor.Items.Add(name);
            cmbBoardColor.Items.Add("🌈 Rainbow");
            cmbBoardColor.Items.Add("🌊 Wave");
            cmbBoardColor.Items.Add("◻ Monochromatic");

            if (boardControl.RainbowMode)
                cmbBoardColor.SelectedIndex = SettingsForm.ColorPresets.Length;
            else if (boardControl.WaveMode)
                cmbBoardColor.SelectedIndex = SettingsForm.ColorPresets.Length + 1;
            else if (boardControl.MonochromeMode)
                cmbBoardColor.SelectedIndex = SettingsForm.ColorPresets.Length + 2;
            else
            {
                int match = Array.FindIndex(SettingsForm.ColorPresets, p =>
                    string.Equals(p.Light, config.LightSquareColor, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(p.Dark,  config.DarkSquareColor,  StringComparison.OrdinalIgnoreCase));
                cmbBoardColor.SelectedIndex = match;
            }
        }

        /// <summary>A board colour was picked: on the board, and saved.</summary>
        public void BoardColorPicked()
        {
            int idx = cmbBoardColor.SelectedIndex;
            if (idx < 0) return;

            ApplyBoardColorPreview(idx);

            // Always save on real selection — hover never fires SelectedIndexChanged
            if (config != null)
            {
                config.MonochromeBoard = idx == SettingsForm.ColorPresets.Length + 2;
                if (idx < SettingsForm.ColorPresets.Length)
                {
                    var (_, light, dark) = SettingsForm.ColorPresets[idx];
                    config.LightSquareColor = light;
                    config.DarkSquareColor  = dark;
                }
                config.Save();
            }
        }

        private void ApplyBoardColorPreview(int idx)
        {
            if (idx == SettingsForm.ColorPresets.Length)
            {
                boardControl.RainbowMode    = true;
                boardControl.MonochromeMode = false;
                return;
            }
            if (idx == SettingsForm.ColorPresets.Length + 1)
            {
                boardControl.WaveMode       = true;
                boardControl.MonochromeMode = false;
                return;
            }
            if (idx == SettingsForm.ColorPresets.Length + 2)
            {
                boardControl.RainbowMode    = false;
                boardControl.WaveMode       = false;
                boardControl.MonochromeMode = true;
                return;
            }
            boardControl.RainbowMode    = false;
            boardControl.WaveMode       = false;
            boardControl.MonochromeMode = false;
            var (_, light, dark) = SettingsForm.ColorPresets[idx];
            boardControl.SetSquareColors(ColorTranslator.FromHtml(light), ColorTranslator.FromHtml(dark));
        }

        private void CmbBoardColor_DropDown(object? sender, EventArgs e)
        {
            _boardColorSavedLight      = config.LightSquareColor;
            _boardColorSavedDark       = config.DarkSquareColor;
            _boardColorSavedRainbow    = boardControl.RainbowMode;
            _boardColorSavedWave       = boardControl.WaveMode;
            _boardColorSavedMonochrome = boardControl.MonochromeMode;
            _boardColorSavedIndex = cmbBoardColor.SelectedIndex;
            _boardColorHoverTimer?.Start();
        }

        private void BoardColorHoverTimer_Tick(object? sender, EventArgs e)
        {
            int? idx = ComboBoxHoverHelper.GetHoveredIndex(cmbBoardColor);
            if (idx == null) return;
            ApplyBoardColorPreview(idx.Value);
        }

        private void CmbBoardColor_DropDownClosed(object? sender, EventArgs e)
        {
            _boardColorHoverTimer?.Stop();

            // If the selected index changed, user committed — SelectedIndexChanged will save it
            if (cmbBoardColor.SelectedIndex != _boardColorSavedIndex) return;

            // User closed without committing — revert board visuals only (combo is already at saved index)
            boardControl.RainbowMode    = _boardColorSavedRainbow;
            boardControl.WaveMode       = _boardColorSavedWave;
            boardControl.MonochromeMode = _boardColorSavedMonochrome;
            if (!_boardColorSavedRainbow && !_boardColorSavedWave && !_boardColorSavedMonochrome)
                boardControl.SetSquareColors(
                    ColorTranslator.FromHtml(_boardColorSavedLight),
                    ColorTranslator.FromHtml(_boardColorSavedDark));
        }

        /// <summary>The window is gone: releases the timers.</summary>
        public void Dispose()
        {
            _hoverPreviewTimer?.Dispose();
            _boardColorHoverTimer?.Dispose();
        }
    }
}
