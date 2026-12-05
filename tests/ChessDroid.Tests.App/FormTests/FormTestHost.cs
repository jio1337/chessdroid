using System.Runtime.ExceptionServices;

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

    public static void Run(Func<FormDriver, Task> body) => Run(_ => { }, body);

    /// <summary>As <see cref="Run(Func{FormDriver, Task})"/>, with <paramref name="setup"/> applied to the config the window starts with.</summary>
    public static void Run(Action<AppConfig> setup, Func<FormDriver, Task> body)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            Application.EnableVisualStyles();
            var config = new AppConfig { SelectedEngine = "" };   // no engine: same locally and on CI
            setup(config);
            using var form = new AnalysisBoardForm(config)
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
        thread.Start();
        if (!thread.Join(Timeout))
            throw new TimeoutException("The form test did not finish within " + Timeout.TotalSeconds + " s");
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    public static void Run(Action<FormDriver> body) => Run(d => { body(d); return Task.CompletedTask; });
    public static void Run(Action<AppConfig> setup, Action<FormDriver> body) => Run(setup, d => { body(d); return Task.CompletedTask; });
}
