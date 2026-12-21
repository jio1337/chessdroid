using ChessDroid.Services;
using ChessDroid.Views;

namespace ChessDroid.Tests.App;

/// <summary>The shared look of buttons, drop-downs and frames (Views/ControlLook.cs).</summary>
public class ControlLookTests
{
    private static void OnUiThread(Action body)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { body(); } catch (Exception ex) { error = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    private static Bitmap Render(Control c)
    {
        using var form = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false };
        form.Controls.Add(c);
        form.Show();
        var picture = new Bitmap(c.Width, c.Height);
        c.DrawToBitmap(picture, new Rectangle(Point.Empty, c.Size));
        form.Controls.Remove(c);
        return picture;
    }

    private static int Distance(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);

    public static TheoryData<string> Themes => new(ThemeService.ThemeNames);

    // A flat button's border was drawn in its text colour: a bright outline round every button.
    [Theory]
    [MemberData(nameof(Themes))]
    public void AButtonsBorderIsCloserToTheButtonThanToItsText(string theme)
    {
        using var form = new Form();
        var button = new Button { FlatStyle = FlatStyle.Flat };
        form.Controls.Add(button);
        Theming.Apply(form, ThemeService.GetColorScheme(theme));
        var border = button.FlatAppearance.BorderColor;
        Assert.NotEqual(button.BackColor.ToArgb(), border.ToArgb());
        Assert.True(Distance(border, button.BackColor) < Distance(border, button.ForeColor));
    }

    [Fact]
    public void TheBorderFollowsTheButtonWhenItsColourChanges()
    {
        using var button = new Button { FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(50, 50, 58) };
        ControlLook.Style(button);
        button.BackColor = Color.FromArgb(230, 230, 230);
        Assert.Equal(ControlLook.Shift(button.BackColor, 0.16f), button.FlatAppearance.BorderColor);
    }

    [Fact]
    public void ABorderColourSetByTheOwnerIsKept()
    {
        using var button = new Button { FlatStyle = FlatStyle.Flat };
        button.FlatAppearance.BorderColor = Color.Green;   // the lit Chess960 dice
        ControlLook.Style(button);
        button.BackColor = Color.Black;
        Assert.Equal(Color.Green, button.FlatAppearance.BorderColor);
    }

    // Windows paints a closed drop-down light grey whatever its colours.
    [Theory]
    [MemberData(nameof(Themes))]
    public void AClosedDropDownIsPaintedInItsOwnColour(string theme) => OnUiThread(() =>
    {
        Application.EnableVisualStyles();
        using var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        box.Items.Add("i");
        box.SelectedIndex = 0;
        Theming.Apply(box, ThemeService.GetColorScheme(theme));
        using var picture = Render(box);
        Assert.Equal(box.BackColor.ToArgb(), picture.GetPixel(60, box.Height / 2).ToArgb());
    });

    // Windows draws a number box's frame and arrows near-white whatever its colours.
    [Theory]
    [MemberData(nameof(Themes))]
    public void ANumberBoxIsPaintedInItsOwnColours(string theme) => OnUiThread(() =>
    {
        Application.EnableVisualStyles();
        using var box = new NumericUpDown { Width = 80 };
        Theming.Apply(box, ThemeService.GetColorScheme("Light"));
        Theming.Apply(box, ThemeService.GetColorScheme(theme));   // the arrows follow a change too
        using var picture = Render(box);
        Assert.Equal(ControlLook.Shift(box.BackColor, 0.16f).ToArgb(), picture.GetPixel(40, 0).ToArgb());
        Assert.Equal(box.BackColor.ToArgb(), picture.GetPixel(box.Width - 4, 3).ToArgb());
    });

    // A number box doesn't report its own colour changes, so its arrows kept the old theme's.
    [Fact]
    public void ANumberBoxsArrowsAreRepaintedWhenTheThemeChanges() => OnUiThread(() =>
    {
        using var form = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false };
        var box = new NumericUpDown();
        form.Controls.Add(box);
        Theming.Apply(form, ThemeService.GetColorScheme("Miami"));
        form.Show();
        bool repainted = false;
        box.Controls[0].Invalidated += (_, _) => repainted = true;
        Theming.Apply(form, ThemeService.GetColorScheme("Dark"));
        Assert.True(repainted);
    });

    // Disabled text was almost black: unreadable on a dark button.
    [Fact]
    public void ADisabledButtonsTextIsReadableInTheDarkTheme() => OnUiThread(() =>
    {
        using var button = new Button { FlatStyle = FlatStyle.Flat, Text = "MMMM", Enabled = false, Size = new Size(90, 30) };
        Theming.Apply(button, ThemeService.GetColorScheme("Dark"));
        using var picture = Render(button);
        int brightest = 0;
        for (int x = 4; x < 86; x++)
            for (int y = 4; y < 26; y++)
                brightest = Math.Max(brightest, (int)picture.GetPixel(x, y).G);
        Assert.True(brightest > button.BackColor.G + 50, $"brightest text pixel {brightest} on {button.BackColor.G}");
    });
}
