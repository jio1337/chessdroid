using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ChessDroid.Views
{
    /// <summary>
    /// The look shared by the controls of every window: thin borders a little lighter (darker
    /// on a light colour) than what they surround, a lighter shade under the mouse, and text
    /// that stays readable when disabled. Windows' own look draws a flat button's border in its
    /// text colour, and drop-downs and frames in near-white, whatever the theme. The shades
    /// come from each control's own colours and follow them when a theme or a mode changes them.
    /// </summary>
    internal static class ControlLook
    {
        private const float Border = 0.16f, Hover = 0.10f, Pressed = 0.20f, Active = 0.40f;

        private static readonly ConditionalWeakTable<Control, object> Styled = new();

        /// <summary>Styles everything inside <paramref name="root"/>.</summary>
        public static void Apply(Control root)
        {
            foreach (Control c in root.Controls)
            {
                Style(c);
                if (c is not (ComboBox or UpDownBase)) Apply(c);
            }
        }

        /// <summary>Styles one control, once; the kinds that need nothing are left alone.</summary>
        public static void Style(Control c)
        {
            if (c is not (ButtonBase or ComboBox or GroupBox or TextBox or ListBox or NumericUpDown) || Styled.TryGetValue(c, out _)) return;
            object state = c;
            switch (c)
            {
                case Button b: StyleButton(b); break;
                case CheckBox or RadioButton: c.Paint += PaintDisabledCheckText; break;
                case ComboBox { DropDownStyle: ComboBoxStyle.DropDownList } box: state = new DropDownPainter(box); break;
                case GroupBox g: g.Paint += PaintFrame; break;
                case NumericUpDown n: StyleArrows(n); state = new NumberBoxFrame(n); break;
                case TextBox { BorderStyle: BorderStyle.Fixed3D } t: t.BorderStyle = BorderStyle.FixedSingle; break;
                case ListBox { BorderStyle: BorderStyle.Fixed3D } l: l.BorderStyle = BorderStyle.FixedSingle; break;
            }
            Styled.Add(c, state);
        }

        // A border colour set by its owner (the lit dice, a colour swatch) is kept.
        private static void StyleButton(Button b)
        {
            if (b.FlatStyle != FlatStyle.Flat) return;
            bool ownBorder = !b.FlatAppearance.BorderColor.IsEmpty;
            void Shade()
            {
                if (!ownBorder) b.FlatAppearance.BorderColor = Shift(b.BackColor, Border);
                b.FlatAppearance.MouseOverBackColor = Shift(b.BackColor, Hover);
                b.FlatAppearance.MouseDownBackColor = Shift(b.BackColor, Pressed);
            }
            Shade();
            b.BackColorChanged += (_, _) => Shade();
            b.Paint += PaintDisabledText;
        }

        // Windows draws a disabled button's text almost black: unreadable on a dark button.
        private static void PaintDisabledText(object? sender, PaintEventArgs e)
        {
            if (sender is not Button { Enabled: false } b || b.Image != null) return;
            var inside = Rectangle.Inflate(b.ClientRectangle, -2, -2);
            using (var back = new SolidBrush(b.BackColor)) e.Graphics.FillRectangle(back, inside);
            TextRenderer.DrawText(e.Graphics, b.Text, b.Font, inside, Dim(b.ForeColor, b.BackColor),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }

        // The same for a check box or radio button: the text right of its mark.
        private static void PaintDisabledCheckText(object? sender, PaintEventArgs e)
        {
            if (sender is not ButtonBase { Enabled: false } b || b.Text.Length == 0 || b.BackColor.A < 255) return;
            int mark = b.LogicalToDeviceUnits(16);
            var text = new Rectangle(mark, 0, b.Width - mark, b.Height);
            using (var back = new SolidBrush(b.BackColor)) e.Graphics.FillRectangle(back, text);
            TextRenderer.DrawText(e.Graphics, b.Text, b.Font, text, Dim(b.ForeColor, b.BackColor),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        // Windows draws a number box's arrows near-white whatever its colours.
        private static void StyleArrows(NumericUpDown n)
        {
            var arrows = n.Controls[0];
            arrows.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.Clear(n.BackColor);
                int half = arrows.Height / 2;
                var mouse = arrows.PointToClient(Cursor.Position);
                if (n.Enabled && arrows.ClientRectangle.Contains(mouse))
                    using (var lit = new SolidBrush(Shift(n.BackColor, Pressed)))
                        g.FillRectangle(lit, 0, mouse.Y < half ? 0 : half, arrows.Width, half);
                var fore = n.Enabled ? n.ForeColor : Dim(n.ForeColor, n.BackColor);
                DrawChevron(g, fore, arrows.Width / 2, half / 2, up: true);
                DrawChevron(g, fore, arrows.Width / 2, half + half / 2, up: false);
            };
            // Only the text field inside reports the box's colour changes.
            var field = n.Controls[1];
            field.BackColorChanged += (_, _) => arrows.Invalidate();
            field.ForeColorChanged += (_, _) => arrows.Invalidate();
        }

        private static void DrawChevron(Graphics g, Color color, int x, int y, bool up, int size = 3)
        {
            int tip = up ? -1 : 1;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var pen = new Pen(color, 1.3f);
            g.DrawLines(pen, new[] { new PointF(x - size, y - tip * size / 2f), new PointF(x, y + tip * size / 2f), new PointF(x + size, y - tip * size / 2f) });
        }

        private static void PaintFrame(object? sender, PaintEventArgs e)
        {
            if (sender is not GroupBox g) return;
            e.Graphics.Clear(g.BackColor);
            var text = TextRenderer.MeasureText(e.Graphics, g.Text, g.Font);
            int top = g.Font.Height / 2;
            using (var pen = new Pen(Shift(g.BackColor, Border)))
                e.Graphics.DrawRectangle(pen, 0, top, g.Width - 1, g.Height - top - 1);
            if (g.Text.Length > 0)
                TextRenderer.DrawText(e.Graphics, g.Text, g.Font, new Point(7, 0), g.ForeColor, g.BackColor);
        }

        /// <summary>
        /// Draws a number box's frame in a shade of its own colour, over the near-white one it
        /// draws last (after its Paint event).
        /// </summary>
        private sealed class NumberBoxFrame : NativeWindow
        {
            private const int WM_PAINT = 0x000F, WM_PRINTCLIENT = 0x0318;
            private readonly NumericUpDown _box;

            public NumberBoxFrame(NumericUpDown box)
            {
                _box = box;
                if (box.IsHandleCreated) AssignHandle(box.Handle);
                box.HandleCreated += (_, _) => AssignHandle(box.Handle);
                box.HandleDestroyed += (_, _) => ReleaseHandle();
            }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg is not (WM_PAINT or WM_PRINTCLIENT)) return;
                using var g = m.Msg == WM_PAINT ? Graphics.FromHwnd(Handle) : Graphics.FromHdc(m.WParam);
                var area = new Rectangle(0, 0, _box.ClientSize.Width - 1, _box.ClientSize.Height - 1);
                using (var inner = new Pen(_box.BackColor)) g.DrawRectangle(inner, Rectangle.Inflate(area, -1, -1));
                using var frame = new Pen(Shift(_box.BackColor, Border));
                g.DrawRectangle(frame, area);
            }
        }

        /// <summary>
        /// Draws a closed drop-down list in its own colours. Windows ignores them there (light
        /// grey in a dark theme) and only uses them for the open list.
        /// </summary>
        private sealed class DropDownPainter : NativeWindow
        {
            private const int WM_PAINT = 0x000F, WM_PRINTCLIENT = 0x0318;
            private readonly ComboBox _box;

            public DropDownPainter(ComboBox box)
            {
                _box = box;
                if (box.IsHandleCreated) AssignHandle(box.Handle);
                box.HandleCreated += (_, _) => AssignHandle(box.Handle);
                box.HandleDestroyed += (_, _) => ReleaseHandle();
                // Windows paints these changes itself, without asking for a repaint.
                void Repaint(object? s, EventArgs e) => box.Invalidate();
                box.SelectedIndexChanged += Repaint;
                box.GotFocus += Repaint;
                box.LostFocus += Repaint;
                box.MouseEnter += Repaint;
                box.MouseLeave += Repaint;
                box.DropDown += Repaint;
                box.DropDownClosed += Repaint;
                box.EnabledChanged += Repaint;
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_PRINTCLIENT)
                {
                    using var g = Graphics.FromHdc(m.WParam);
                    Draw(g);
                }
                else if (m.Msg == WM_PAINT)
                {
                    IntPtr dc = BeginPaint(Handle, out var ps);
                    try
                    {
                        using var buffer = BufferedGraphicsManager.Current.Allocate(dc, _box.ClientRectangle);
                        Draw(buffer.Graphics);
                        buffer.Render();
                    }
                    finally { EndPaint(Handle, ref ps); }
                }
                else base.WndProc(ref m);
            }

            private void Draw(Graphics g)
            {
                var box = _box;
                var area = box.ClientRectangle;
                bool hover = box.Enabled && area.Contains(box.PointToClient(Cursor.Position));
                var back = hover ? Shift(box.BackColor, Hover / 2) : box.BackColor;
                var fore = box.Enabled ? box.ForeColor : Dim(box.ForeColor, back);

                using (var fill = new SolidBrush(back)) g.FillRectangle(fill, area);
                using (var pen = new Pen(Shift(box.BackColor, box.Focused ? Active : Border)))
                    g.DrawRectangle(pen, 0, 0, area.Width - 1, area.Height - 1);

                const int arrow = 18;
                DrawChevron(g, fore, area.Right - arrow / 2 - 1, area.Height / 2, up: false, size: 4);
                var text = new Rectangle(3, 0, area.Width - arrow - 3, area.Height);
                TextRenderer.DrawText(g, box.GetItemText(box.SelectedItem), box.Font, text, fore,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct PAINTSTRUCT
            {
                public IntPtr hdc;
                public int fErase, left, top, right, bottom, fRestore, fIncUpdate;
                public long reserved1, reserved2, reserved3, reserved4;
            }

            [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr window, out PAINTSTRUCT ps);
            [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr window, ref PAINTSTRUCT ps);
        }

        /// <summary><paramref name="c"/> moved towards white when dark, towards black when light.</summary>
        internal static Color Shift(Color c, float amount)
            => Mix(c, c.GetBrightness() < 0.5f ? Color.White : Color.Black, amount);

        /// <summary>The colour of disabled text: halfway into the background.</summary>
        internal static Color Dim(Color fore, Color back) => Mix(fore, back, 0.5f);

        private static Color Mix(Color a, Color b, float amount)
        {
            int Part(int x, int y) => (int)Math.Round(x + (y - x) * amount);
            return Color.FromArgb(Part(a.R, b.R), Part(a.G, b.G), Part(a.B, b.B));
        }
    }
}
