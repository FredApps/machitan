using System;
using System.Globalization;
using System.Threading;
using Machitan.Core;
using Machitan.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Machitan;

/// <summary>
/// Process entry point. The XAML-generated Main is switched off in the project file
/// (DISABLE_XAML_GENERATED_MAIN) so start-up order is ours to control.
///
/// Order:
///   1. "--guardian &lt;pid&gt;": this process is the guardian. It never starts any UI.
///      "--adminkeys": the admin-keys helper (see AdminKeys), started elevated with runas.
///      It never starts any UI either.
///      "--desktop-shell &lt;disable|restore&gt;": the one-shot elevated registry step
///      (see ExplorerShell.RunElevated). No UI; it leaves at once.
///      "--setup-adminkeys": the installer's step that turns the admin keys on (see
///      AdminKeys.SetUpForInstaller). No UI; it leaves at once.
///      "--energy-saver-spike [toggle]": run the opt-in native probe without starting the shell.
///      "--night-light-spike [toggle]": run the opt-in Night light probe without starting the shell.
///      "--nearby-sharing-spike [toggle]": run the opt-in Nearby sharing probe without starting the shell.
///      "--acrylic-spike [window]": run just the WinUI acrylic probe, with no shell or guardian.
///   2. "--exit": ask the running shell to close, then leave.
///   3. Otherwise run the shell: single-instance check, start the guardian, run (the shell hides
///      Explorer's taskbar once its own bar is up), and restore the taskbar in a finally block
///      whatever happens.
/// </summary>
internal static class EntryPoint
{
    internal static bool AcrylicProbe { get; private set; }
    internal static bool ProbeWindowBackdrop { get; private set; }

    /// <summary>How long a start waits for a shell that is still closing to release the single-instance mutex (ms).</summary>
    private const int AcquireWaitMs = 10_000;

    /// <summary>How often a waiting start checks the mutex (ms).</summary>
    private const int AcquireStepMs = 100;

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length > 0 && string.Equals(args[0], Guardian.Argument, StringComparison.OrdinalIgnoreCase))
            {
                return Guardian.Run(args);
            }

            if (args.Length > 0 && string.Equals(args[0], AdminKeys.Argument, StringComparison.OrdinalIgnoreCase))
            {
                // Started as administrator with runas; no UI at all.
                return AdminKeysHelper.Run();
            }

            if (args.Length > 0 && string.Equals(args[0], AdminKeys.SetupArgument, StringComparison.OrdinalIgnoreCase))
            {
                // Run by the installer, as administrator; no UI at all.
                return AdminKeys.SetUpForInstaller();
            }

            if (args.Length > 0 && string.Equals(args[0], EnergySaverSpike.Argument, StringComparison.OrdinalIgnoreCase))
            {
                EnergySaverSpike.Run(args);
                return 0;
            }

            if (args.Length > 0 && string.Equals(args[0], NightLightSpike.Argument, StringComparison.OrdinalIgnoreCase))
            {
                NightLightSpike.Run(args);
                return 0;
            }

            if (args.Length > 0 && string.Equals(args[0], NearbySharingSpike.Argument, StringComparison.OrdinalIgnoreCase))
            {
                NearbySharingSpike.Run(args);
                return 0;
            }

            if (args.Length > 0 && string.Equals(args[0], "--acrylic-spike", StringComparison.OrdinalIgnoreCase))
            {
                ProbeWindowBackdrop = args.Length == 2 && string.Equals(args[1], "window", StringComparison.OrdinalIgnoreCase);
                if (args.Length != 1 && !ProbeWindowBackdrop)
                {
                    Log.Warn("Acrylic spike: expected --acrylic-spike or --acrylic-spike window.");
                    return 1;
                }

                AcrylicProbe = true;
                RunXaml();
                return 0;
            }

            if (args.Length > 0 && string.Equals(args[0], Machitan.Shell.ExplorerShell.ElevatedArgument, StringComparison.OrdinalIgnoreCase))
            {
                // Started as administrator with runas, one-shot; no UI at all.
                return Machitan.Shell.ExplorerShell.RunElevated(args);
            }

            if (HasArgument(args, ExitSignal.Argument))
            {
                bool delivered = ExitSignal.Send();
                Log.Info(delivered
                    ? "Exit request sent to the running shell."
                    : "Exit requested, but no running shell was found.");
                return 0;
            }

            return RunShell();
        }
        catch (Exception ex)
        {
            Log.Error("Machitan stopped because of an unexpected error in Main.", ex);
            return 1;
        }
    }

    private static int RunShell()
    {
        // A relaunch right after "Exit Machitan" can come while the outgoing shell still holds the
        // mutex (its shutdown runs over several UI turns), so wait a little for it to let go.
        bool acquired = SingleInstance.TryAcquire();
        for (int waited = 0; !acquired && waited < AcquireWaitMs; waited += AcquireStepMs)
        {
            Thread.Sleep(AcquireStepMs);
            acquired = SingleInstance.TryAcquire();
        }

        if (!acquired)
        {
            Log.Info("Machitan is already running; this second start does nothing.");
            return 0;
        }

        try
        {
            Log.Info(
                "==== Machitan starting. Version " + typeof(EntryPoint).Assembly.GetName().Version +
                ", .NET " + Environment.Version +
                ", Windows build " + Environment.OSVersion.Version.Build.ToString(CultureInfo.InvariantCulture) + ".");

            // A signal sent from now on is kept for the listener, which starts with the shell (see ExitSignal).
            ExitSignal.Reserve();

            // The guardian first: from here on something always puts the taskbar back.
            Guardian.Spawn();

            try
            {
                // Explorer's taskbar is hidden by the shell once Machitan's bar is on screen.
                RunXaml();
            }
            finally
            {
                ExplorerTaskbar.Restore();
                // If Machitan's own desktop had replaced Explorer's shell, it is owed back too.
                Machitan.Shell.ExplorerShell.Restore();
                Log.Info("==== Machitan stopped; Explorer's taskbar restored.");
            }

            return 0;
        }
        finally
        {
            SingleInstance.Release();
        }
    }

    private static void RunXaml()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        Application.Start(static callbackParams =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
    }

    private static bool HasArgument(string[] args, string name)
    {
        foreach (string argument in args)
        {
            if (string.Equals(argument, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
