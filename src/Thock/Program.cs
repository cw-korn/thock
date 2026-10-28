using System.Diagnostics;

namespace Thock;

static class Program
{
    const string MutexName = @"Local\Thock.Instance";
    const string QuitEventName = @"Local\Thock.Quit";

    const string TrayHint = "Click the keyboard icon in the tray (^ next to the clock) to change the sound or volume.";

    [STAThread]
    static void Main(string[] args)
    {
        bool autostart = args.Contains("--autostart");
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log.Write("ui", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("fatal", e.ExceptionObject as Exception);

        var mutex = new Mutex(true, MutexName, out bool owned);
        if (!owned)
        {
            if (autostart) return;
            if (Installer.IsInstalledCopy)
            {
                MessageBox.Show("Thock is already running.\n\n" + TrayHint, "Thock", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            // A newly downloaded Thock.exe was opened while the installed one runs: ask that one
            // to quit so this one can replace it. This is how updating works.
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName)) quit.Set();
            owned = WaitFor(mutex, 5);
            if (!owned)
            {
                // It didn't respond (older versions could hang while quitting), so end it.
                Installer.StopOtherCopies();
                owned = WaitFor(mutex, 5);
            }
            if (!owned)
            {
                MessageBox.Show("Couldn't close the copy of Thock that's already running. Restart the PC and try again.",
                    "Thock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        if (!Installer.IsInstalledCopy && !args.Contains("--portable"))
        {
            bool update = Installer.IsInstalled;
            if (update || AskToInstall())
            {
                bool installed = false;
                try
                {
                    Installer.Install();
                    installed = true;
                }
                catch (Exception e)
                {
                    Log.Write("install", e);
                    // Don't dead-end: the app works fine from wherever this exe is.
                    var answer = MessageBox.Show(
                        "Thock couldn't be installed:\n" + e.Message + "\n\n" +
                        "Run it from here instead? It works the same; turn on \"Start with Windows\" in its tray menu " +
                        "if you want it every time.",
                        "Thock", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (answer != DialogResult.Yes) return;
                }
                if (installed)
                {
                    mutex.ReleaseMutex();
                    mutex.Dispose();
                    Process.Start(Installer.InstalledExe, update ? "--updated" : "--installed");
                    return;
                }
            }
        }

        string? welcome = autostart ? null
            : args.Contains("--updated") ? "Updated to the newest version. " + TrayHint
            : "Start typing! " + TrayHint;
        var app = new TrayApp(welcome);

        using var quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
        ThreadPool.RegisterWaitForSingleObject(quitEvent, (_, _) => app.Quit(), null, Timeout.Infinite, true);

        Application.Run(app);
        GC.KeepAlive(mutex);
        // Exit outright: an audio driver thread that won't stop must not keep Thock alive invisibly.
        Environment.Exit(0);
    }

    static bool WaitFor(Mutex mutex, int seconds)
    {
        try { return mutex.WaitOne(TimeSpan.FromSeconds(seconds)); }
        catch (AbandonedMutexException) { return true; } // the other copy was ended without releasing it
    }

    static bool AskToInstall() => MessageBox.Show(
        "Install Thock?\n\n" +
        "It will be added to your Start menu and start automatically with Windows, " +
        "so your keyboard always sounds like a mechanical one. No admin rights needed.\n\n" +
        "Yes = install    No = just run it this once",
        "Thock", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
}
