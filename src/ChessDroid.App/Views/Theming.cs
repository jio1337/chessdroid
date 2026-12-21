using System.Runtime.CompilerServices;
using ChessDroid.Services;

namespace ChessDroid.Views
{
    /// <summary>
    /// How a control is coloured by <see cref="Theming.Apply"/>. Most controls need no role:
    /// their type decides (see <see cref="Theming"/>). A role marks the few that look different.
    /// </summary>
    internal enum ThemeRole
    {
        /// <summary>Coloured by its type (the default).</summary>
        ByType,
        /// <summary>Left alone: it has fixed colours or its owner colours it (badges, hint text).</summary>
        Untouched,
        /// <summary>The status line.</summary>
        StatusText,
        /// <summary>An input drawn on the button colour, like the buttons around it (toolbar drop-downs).</summary>
        ButtonSurface,
        WhiteClock,
        BlackClock,
        StartButton,
        StopButton,
        /// <summary>
        /// A panel laid over the form background whose content shows that background through:
        /// labels and inner panels transparent, text boxes on the form colour, inputs on the
        /// button colour (the Training panel).
        /// </summary>
        OverlayPanel,
    }

    /// <summary>
    /// Colours a window from a <see cref="ColorScheme"/> in one pass over its controls, so a new
    /// control is themed without being added to a list. Replaces the form's hand-written list
    /// and the Training panel's own recursive pass. By type: buttons on the button colours,
    /// labels/check boxes/radio buttons in the text colour, text boxes, lists, drop-downs and
    /// number boxes on the panel colour, group boxes on the group colour; containers are
    /// walked, other controls (board, eval bar, graph...) colour themselves.
    /// </summary>
    internal static class Theming
    {
        private static readonly ConditionalWeakTable<Control, object> Roles = new();

        public static void SetRole(Control control, ThemeRole role)
        {
            Roles.Remove(control);
            if (role != ThemeRole.ByType) Roles.Add(control, role);
        }

        public static ThemeRole RoleOf(Control control)
            => Roles.TryGetValue(control, out var role) ? (ThemeRole)role : ThemeRole.ByType;

        /// <summary>Colours <paramref name="control"/> and everything inside it.</summary>
        public static void Apply(Control control, ColorScheme scheme) => Apply(control, scheme, overlay: false);

        private static void Apply(Control c, ColorScheme s, bool overlay)
        {
            ControlLook.Style(c);

            switch (RoleOf(c))
            {
                case ThemeRole.Untouched: return;
                case ThemeRole.StatusText: c.ForeColor = s.StatusColor; return;
                case ThemeRole.ButtonSurface: Paint(c, s.ButtonBackColor, s.TextColor); return;
                case ThemeRole.WhiteClock: Paint(c, s.ClockBackColor, s.WhiteClockForeColor); return;
                case ThemeRole.BlackClock: Paint(c, s.ClockBackColor, s.BlackClockForeColor); return;
                case ThemeRole.StartButton: Paint(c, s.StartMatchButtonBackColor, Color.White); return;
                case ThemeRole.StopButton: Paint(c, s.StopMatchButtonBackColor, Color.White); return;
                case ThemeRole.OverlayPanel:
                    c.BackColor = s.FormBackColor;
                    ApplyToChildren(c, s, overlay: true);
                    return;
            }

            switch (c)
            {
                case Form:
                    c.BackColor = s.FormBackColor;
                    ApplyToChildren(c, s, overlay);
                    break;
                case Label or CheckBox or RadioButton:
                    if (overlay) c.BackColor = Color.Transparent;
                    c.ForeColor = s.TextColor;
                    break;
                case Button:
                    Paint(c, s.ButtonBackColor, s.ButtonForeColor);
                    break;
                case ComboBox or NumericUpDown:
                    Paint(c, overlay ? s.ButtonBackColor : s.PanelColor, s.TextColor);
                    break;
                case TextBoxBase or ListBox:
                    // On an overlay, text reads as part of the panel (text boxes can't be transparent).
                    Paint(c, overlay ? s.FormBackColor : s.PanelColor, s.TextColor);
                    break;
                case GroupBox:
                    Paint(c, s.GroupBoxBackColor, s.TextColor);
                    ApplyToChildren(c, s, overlay);
                    break;
                case Controls.EvalGraphControl:
                    c.BackColor = s.FormBackColor;
                    break;
                case Panel or SplitContainer or UserControl:
                    if (overlay && c is Panel) c.BackColor = Color.Transparent;
                    ApplyToChildren(c, s, overlay);
                    break;
            }
        }

        private static void ApplyToChildren(Control parent, ColorScheme s, bool overlay)
        {
            foreach (Control child in parent.Controls) Apply(child, s, overlay);
        }

        private static void Paint(Control c, Color back, Color fore)
        {
            c.BackColor = back;
            c.ForeColor = fore;
        }
    }
}
