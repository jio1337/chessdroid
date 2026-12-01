using ChessDroid.Services;
using ChessDroid.Views;

namespace ChessDroid.Tests.App;

/// <summary>
/// The single theme pass (Views/Theming.cs) that replaced the main window's hand-written
/// colour list and the Training panel's own pass. The rules below are those two old passes,
/// which produced identical colours for every control in every theme (checked before/after).
/// </summary>
public class ThemingTests
{
    private static readonly ColorScheme S = ThemeService.GetColorScheme("Dark");

    private static void AssertColors(Control c, Color back, Color fore)
    {
        Assert.Equal(back, c.BackColor);
        Assert.Equal(fore, c.ForeColor);
    }

    [Fact]
    public void ControlsAreColouredByTheirType()
    {
        using var form = new Form();
        var group = new GroupBox();
        var panel = new Panel();
        var label = new Label();
        var check = new CheckBox();
        var button = new Button();
        var combo = new ComboBox();
        var number = new NumericUpDown();
        var text = new TextBox();
        var list = new ListBox();
        var rich = new RichTextBox();
        panel.Controls.AddRange(new Control[] { label, check, button });
        group.Controls.AddRange(new Control[] { combo, number, text });
        form.Controls.AddRange(new Control[] { panel, group, list, rich });

        Theming.Apply(form, S);

        Assert.Equal(S.FormBackColor, form.BackColor);
        Assert.Equal(S.FormBackColor, panel.BackColor);   // a plain panel shows the form behind it
        Assert.Equal(S.TextColor, label.ForeColor);
        Assert.Equal(S.FormBackColor, label.BackColor);
        Assert.Equal(S.TextColor, check.ForeColor);
        AssertColors(button, S.ButtonBackColor, S.ButtonForeColor);
        AssertColors(group, S.GroupBoxBackColor, S.TextColor);
        foreach (Control input in new Control[] { combo, number, text, list, rich })
            AssertColors(input, S.PanelColor, S.TextColor);
    }

    [Fact]
    public void RolesOverrideTheType()
    {
        using var form = new Form();
        var status = new Label();
        var toolbarCombo = new ComboBox();
        var white = new Label();
        var black = new Label();
        var start = new Button();
        var stop = new Button();
        var badge = new Label { BackColor = Color.Teal, ForeColor = Color.White };
        form.Controls.AddRange(new Control[] { status, toolbarCombo, white, black, start, stop, badge });
        Theming.SetRole(status, ThemeRole.StatusText);
        Theming.SetRole(toolbarCombo, ThemeRole.ButtonSurface);
        Theming.SetRole(white, ThemeRole.WhiteClock);
        Theming.SetRole(black, ThemeRole.BlackClock);
        Theming.SetRole(start, ThemeRole.StartButton);
        Theming.SetRole(stop, ThemeRole.StopButton);
        Theming.SetRole(badge, ThemeRole.Untouched);

        Theming.Apply(form, S);

        Assert.Equal(S.StatusColor, status.ForeColor);
        AssertColors(toolbarCombo, S.ButtonBackColor, S.TextColor);
        AssertColors(white, S.ClockBackColor, S.WhiteClockForeColor);
        AssertColors(black, S.ClockBackColor, S.BlackClockForeColor);
        AssertColors(start, S.StartMatchButtonBackColor, Color.White);
        AssertColors(stop, S.StopMatchButtonBackColor, Color.White);
        AssertColors(badge, Color.Teal, Color.White);
    }

    [Fact]
    public void AnOverlayPanelShowsTheFormThroughItsContent()
    {
        using var form = new Form();
        var overlay = new UserControl();
        var inner = new Panel();
        var label = new Label();         // directly on the overlay: transparent itself, not by inheritance
        var radio = new RadioButton();
        var button = new Button();
        var combo = new ComboBox();
        var number = new NumericUpDown();
        var text = new RichTextBox();
        inner.Controls.AddRange(new Control[] { radio, combo, text });
        overlay.Controls.AddRange(new Control[] { inner, label, button, number });
        form.Controls.Add(overlay);
        Theming.SetRole(overlay, ThemeRole.OverlayPanel);

        Theming.Apply(form, S);

        Assert.Equal(S.FormBackColor, overlay.BackColor);
        foreach (Control c in new Control[] { inner, label, radio })
            Assert.Equal(Color.Transparent, c.BackColor);
        Assert.Equal(S.TextColor, label.ForeColor);
        Assert.Equal(S.TextColor, radio.ForeColor);
        AssertColors(button, S.ButtonBackColor, S.ButtonForeColor);
        AssertColors(combo, S.ButtonBackColor, S.TextColor);
        AssertColors(number, S.ButtonBackColor, S.TextColor);
        AssertColors(text, S.FormBackColor, S.TextColor);   // reads as part of the panel
    }

    [Fact]
    public void ApplyingToOnePartLeavesTheRestAlone()
    {
        using var form = new Form();
        var outside = new Button();
        var group = new GroupBox();
        var inside = new Button();
        group.Controls.Add(inside);
        form.Controls.AddRange(new Control[] { outside, group });
        var before = outside.BackColor;

        Theming.Apply(group, S);

        Assert.Equal(S.ButtonBackColor, inside.BackColor);
        Assert.Equal(before, outside.BackColor);
    }
}
