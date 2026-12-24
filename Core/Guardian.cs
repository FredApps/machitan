using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Machitan.Shell;

namespace Machitan.Core;

/// <summary>
/// The guardian is a second, tiny Machitan process started as "--guardian &lt;pid&gt;".
/// It does nothing but wait for the shell process to end, then puts Explorer's taskbar back.
/// It covers the cases where the shell cannot clean up after itself: a crash, a kill from
/// Task Manager, or "Stop debugging" in Visual Studio.
/// </summary>
internal static class Guardian
{
    internal const string Argument = "--guardian";

    /// <summary>How long Spawn waits to see whether the guardian is still running (ms).</summary>
    private const int StartCheckMs = 250;

    /// <summary>
    /// True once <see cref="Spawn"/> has seen the guardian running. Explorer's taskbar is hidden
    /// only while this is true (see ExplorerTaskbar.Hide), so nothing is left hidden without a guardian to restore it.
    /// </summary>
    internal static bool Running { get; private set; }

    /// <summary>Starts the guardian for the current process. Failure is logged, never fatal.</summary>
    internal static void Spawn()
    {
        try
        {
            string? executable = Environment.ProcessPath;
            if (string.IsNullOrEmpty(executable))
            {
                Log.Warn("Guardian not started: the path of this executable is unknown.");
                return;
            }

            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            start.ArgumentList.Add(Argument);
            start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));

            using Process? guardian = Process.Start(start);
            if (guardian is null)
            {
                Log.Info("Guardian not started: Windows returned no process.");
                return;
            }

            // A guardian that cannot run exits at once; give it a moment before relying on it.
            Thread.Sleep(StartCheckMs);
            if (guardian.HasExited)
            {
                Log.Warn("Guardian not started: it exited at once.");
                return;
            }

            Running = true;
            Log.Info("Guardian started (pid " + guardian.Id.ToString(CultureInfo.InvariantCulture) + ").");
        }
        catch (Exception ex)
        {
            Log.Error("Guardian could not be started.", ex);
        }
    }

    /// <summary>Entry point of the guardian process. Returns the process exit code.</summary>
    internal static int Run(string[] args)
    {
        if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int shellPid))
        {
            Log.Warn("Guardian started without a valid process id; exiting.");
            return 2;
        }

        try
        {
            using Process shell = Process.GetProcessById(shellPid);
            shell.WaitForExit();
        }
        catch (ArgumentException)
        {
            // The shell process is already gone.
        }
        catch (Exception ex)
        {
            Log.Error("Guardian could not watch the shell process; restoring the taskbar now.", ex);
        }

        // Give a cleanly exiting shell a moment to finish its own restore.
        Thread.Sleep(300);

        if (SingleInstance.IsHeldBySomeone())
        {
            Log.Info("Guardian: another Machitan instance is running; leaving the taskbar alone.");
            return 0;
        }

        ExplorerTaskbar.Restore();
        // The marker says Machitan's own desktop had closed the shell explorer.exe.
        Machitan.Shell.ExplorerShell.RestoreFromMarker();
        Log.Info("Guardian: shell process " + shellPid.ToString(CultureInfo.InvariantCulture) + " ended; Explorer's taskbar restored.");
        return 0;
    }
}
