using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>Form tests open real windows on their own UI thread, one at a time.</summary>
[CollectionDefinition("Form", DisableParallelization = true)]
public sealed class FormTestGroup { }

/// <summary>
/// Opens the real <see cref="AnalysisBoardForm"/> (no engine configured, so it also runs on CI),
/// runs a test body on its UI thread through a <see cref="FormDriver"/>, then closes it.
/// Assertion failures inside the body fail the test.
/// </summary>
internal static class FormTestHost
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The real window, shown without taking the focus: otherwise whatever the person at the
    /// computer types while the tests run goes into the window under test.
    /// </summary>
    private sealed class BackgroundForm(AppConfig config) : AnalysisBoardForm(config)
    {
        protected override bool ShowWithoutActivation => true;
    }

    public static void Run(Func<FormDriver, Task> body) => Run(_ => { }, body);

    /// <summary>As <see cref="Run(Func{FormDriver, Task})"/>, with <paramref name="setup"/> applied to the config the window starts with.</summary>
    public static void Run(Action<AppConfig> setup, Func<FormDriver, Task> body)
    {
        Exception? error = null;
        uint threadId = 0;
        var thread = new Thread(() =>
        {
            threadId = GetCurrentThreadId();
            Application.EnableVisualStyles();
            var config = new AppConfig { SelectedEngine = "" };   // no engine: same locally and on CI
            setup(config);
            using var form = new BackgroundForm(config)
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-4000, -4000),
                ShowInTaskbar = false,
            };
            form.Shown += async (_, _) =>
            {
                try
                {
                    await Task.Delay(300);   // let the Load handlers settle
                    await body(new FormDriver(form));
                }
                catch (Exception ex) { error = ex; }
                finally { form.Close(); }
            };
            Application.Run(form);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;   // a hung window must not keep the test run alive
        thread.Start();
        if (!thread.Join(Timeout))
            throw new TimeoutException("The form test did not finish within " + Timeout.TotalSeconds + " s. Open windows: " + OpenWindows(threadId));
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    public static void Run(Action<FormDriver> body) => Run(d => { body(d); return Task.CompletedTask; });
    public static void Run(Action<AppConfig> setup, Action<FormDriver> body) => Run(setup, d => { body(d); return Task.CompletedTask; });

    /// <summary>The thread's visible windows with the text of any message box: what a hung test waits for.</summary>
    private static string OpenWindows(uint threadId)
    {
        var found = new List<string>();
        EnumThreadWindows(threadId, (window, _) =>
        {
            if (!IsWindowVisible(window)) return true;
            string text = TextOf(window);
            for (IntPtr label = FindWindowEx(window, IntPtr.Zero, "Static", null); label != IntPtr.Zero;
                 label = FindWindowEx(window, label, "Static", null))
                if (TextOf(label) is { Length: > 0 } message) text += $" ({message})";
            if (text != "") found.Add(text);
            return true;
        }, IntPtr.Zero);
        return string.Join("; ", found);
    }

    // Not SendMessage/GetWindowText on a control: the thread may be hung.
    private static string TextOf(IntPtr window)
    {
        var text = new char[256];
        return new string(text, 0, InternalGetWindowText(window, text, text.Length));
    }

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr lParam);

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint threadId, EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int InternalGetWindowText(IntPtr window, [Out] char[] text, int max);
}
