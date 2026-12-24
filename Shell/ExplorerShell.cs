using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Text;
using System.Threading;
using Machitan.Config;
using Machitan.Core;
using Machitan.Interop;
using Microsoft.UI.Dispatching;
using Microsoft.Win32;

namespace Machitan.Shell;

/// <summary>
/// Settings > Desktop > "Replace Explorer": once Machitan's own desktop is on screen and
/// Explorer has finished its sign-in work, the explorer.exe that runs as the shell (the one
/// owning Progman, the desktop) is closed; folder windows and the COM host are other
/// explorer.exe processes and keep running. Machitan's desktop then is the wallpaper and
/// icons; File Explorer still opens folder windows on demand.
///
/// Safety, the same ideas WinRust's rs-shell uses: never end Explorer in the middle of its
/// autostart pass (it starts Run keys and Startup folder programs one at a time), give Store
/// apps their ShellAppRuntime back, and always have a way back - a clean exit, the guardian
/// after a crash, or turning the setting off starts explorer.exe again. A marker file says
/// "Machitan closed the shell", so any later Machitan process (or the guardian) can tell.
/// Nothing here throws.
/// </summary>
internal static class ExplorerShell
{
    /// <summary>How often the wait loop looks at Explorer (ms).</summary>
    private const int PollMs = 3000;

    /// <summary>Explorer must have started nothing new for this long before it may go (ms).</summary>
    private const int QuietMs = 8000;

    /// <summary>Give up waiting for the autostart markers after this long (ms).</summary>
    private const int GraceMs = 90_000;

    /// <summary>Overall cap on the wait, whatever the state says (ms).</summary>
    private const int DeadlineMs = 240_000;

    /// <summary>Give up on the elevation wait after this long (the UAC prompt may still be open) (ms).</summary>
    private const int ElevationMs = 60_000;

    /// <summary>The hidden mode Machitan starts elevated (runas, one-shot) to write AutoRestartShell; Program.cs routes it before any UI.</summary>
    internal const string ElevatedArgument = "--desktop-shell";

    /// <summary>Legacy standing task from earlier builds; deleted on start (see RemoveLegacyStandingTasks). Never recreated: Replace Explorer asks at toggle time instead.</summary>
    private const string DesktopTaskName = @"Machitan\DesktopShell";

    private const string WinlogonKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
    private const string AutoRestartValue = "AutoRestartShell";
    private const string StateFile = "desktop-shell.state";

    /// <summary>Set once this run actually closed the shell explorer.exe.</summary>
    internal static bool Replaced { get; private set; }

    /// <summary>True after Explorer came back on its own this run: the own desktop stays out of its way.</summary>
    internal static bool StoodDown { get; private set; }

    /// <summary>True while a restore, a recovery marker or an unfinished elevation still needs attention.</summary>
    internal static bool RestorePending => Replaced || s_shellWasOurs || RestoreOwed() || File.Exists(StatePath());

    /// <summary>
    /// The user said no (or Windows never answered) to a restore prompt this run, with
    /// AutoRestartShell still off. Suppressed so the watch does not prompt every 10 s; the
    /// state file stays, so the next Machitan start offers it again.
    /// </summary>
    private static bool s_restorePromptDeclined;

    /// <summary>Fires on the UI thread after a declined disable prompt, so ShellHost can turn Replace Explorer back off.</summary>
    internal static event Action? ElevationDeclined;

    /// <summary>True while desktop-shell.state says an AutoRestartShell restore is owed.</summary>
    internal static bool AutoRestartRestoreOwed
    {
        get
        {
            try
            {
                return File.Exists(StatePath());
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Next-start half of a declined restore: ask Windows to put AutoRestartShell back. Uses
    /// the same silent-on-decline rule as <see cref="RequestRestore"/> (state kept for the
    /// following start). Off the UI thread.
    /// </summary>
    internal static void TryRestoreOwedFromStart()
    {
        RequestRestore();
        if (!AutoRestartRestoreOwed)
        {
            Log.Info("Explorer: the owed auto-restart restore is done on start.");
        }
    }

    /// <summary>Serializes the elevation prompts: one UAC question at a time.</summary>
    private static readonly object s_elevationLock = new();

    /// <summary>Fires on any thread whenever <see cref="Replaced"/> flips (hotkey ownership changes with it).</summary>
    internal static event Action<bool>? ReplacedChanged;

    /// <summary>
    /// Set when this run closed the shell or saw it come back: the session touched Explorer's
    /// job, so a later loss (it came back, then died again) is still ours to restore.
    /// </summary>
    private static bool s_shellWasOurs;

    /// <summary>The shell's desktop window (Progman), or 0 when there is none.</summary>
    internal static nint ShellDesktopWindow()
    {
        try
        {
            return User32.FindWindow("Progman", null);
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>The pid of the explorer.exe that owns Progman, or 0. Folder windows own none.</summary>
    internal static int ShellExplorerPid()
    {
        nint progman = ShellDesktopWindow();
        if (progman == 0)
        {
            return 0;
        }

        User32.GetWindowThreadProcessId(progman, out uint pid);
        if (pid == 0)
        {
            return 0;
        }

        try
        {
            using Process owner = Process.GetProcessById((int)pid);
            return owner.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase) ? (int)pid : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>
    /// Progman is not always explorer's: ShellAppRuntime.exe (started for Store apps) can end up
    /// owning the desktop window. Whatever owns it but is not explorer gets closed so the real
    /// shell - or Machitan's desktop - is not stuck underneath it. COM servers respawn on demand.
    /// </summary>
    private static void KillForeignDesktopOwner()
    {
        nint progman = ShellDesktopWindow();
        if (progman == 0)
        {
            return;
        }

        User32.GetWindowThreadProcessId(progman, out uint pid);
        if (pid == 0)
        {
            return;
        }

        try
        {
            using Process owner = Process.GetProcessById((int)pid);
            if (owner.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Log.Info("Explorer: Progman belongs to " + owner.ProcessName + " (pid " + pid.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "), not explorer.exe; closing it so the desktop is not hidden under it.");
            owner.Kill();
        }
        catch (Exception ex)
        {
            Log.Warn("Explorer: the foreign desktop owner could not be closed.", ex);
        }
    }

    /// <summary>True while the marker says a shell explorer is owed back (written when Machitan closes it).</summary>
    internal static bool RestoreOwed()
    {
        try
        {
            return File.Exists(AppPaths.ExplorerReplacedFile);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Bumped by every BeginReplace and Restore: a wait from an older ask stops.</summary>
    private static int s_generation;

    /// <summary>
    /// Starts the wait-then-close on a background thread; <paramref name="desktopReady"/> runs
    /// on the UI thread once the wait ends, before Explorer is closed, so Machitan's desktop
    /// is already there when Progman goes. Does nothing while a replace is in progress.
    /// </summary>
    internal static void BeginReplace(DispatcherQueue queue, Func<bool> desktopReady)
    {
        StoodDown = false;
        s_restorePromptDeclined = false; // A fresh ask gets a fresh restore prompt.
        int generation = Interlocked.Increment(ref s_generation);
        Thread thread = new(() => WaitAndReplace(queue, desktopReady, generation))
        {
            IsBackground = true,
            Name = "Machitan explorer",
        };
        thread.Start();
    }

    private static void WaitAndReplace(DispatcherQueue queue, Func<bool> desktopReady, int generation)
    {
        try
        {
            // A marker left by a run that never got to restore (killed hard, power loss):
            // the shell it names is already gone or explorer is back; either way it is stale.
            ClearMarkerIfShellBack();

            var began = DateTime.UtcNow;
            var quietSince = DateTime.MinValue;
            var lastChildren = ChildrenOf(0);
            int pid = 0;

            while (true)
            {
                if (generation != Volatile.Read(ref s_generation))
                {
                    return; // The setting went off (or a newer ask started) while waiting.
                }

                Thread.Sleep(PollMs);
                pid = ShellExplorerPid();
                if (pid == 0)
                {
                    // Progman can belong to ShellAppRuntime instead of explorer; it would hide
                    // Machitan's desktop, so it goes too. Then there is nothing to wait for.
                    KillForeignDesktopOwner();
                    pid = ShellExplorerPid();
                    if (pid == 0)
                    {
                        break;
                    }
                }

                var children = ChildrenOf(pid);
                bool changed = !SameSet(children, lastChildren);
                lastChildren = children;
                var now = DateTime.UtcNow;
                if (changed)
                {
                    quietSince = now;
                }
                else if (quietSince == DateTime.MinValue)
                {
                    quietSince = now;
                }

                bool markers = AutostartMarkersWritten();
                bool quiet = (now - quietSince).TotalMilliseconds >= QuietMs;
                bool grace = (now - began).TotalMilliseconds >= GraceMs;
                bool deadline = (now - began).TotalMilliseconds >= DeadlineMs;
                bool restartStopped = AutoRestartIsZero();

                // userinit.exe restarts the shell explorer about 2 s after it dies unless
                // AutoRestartShell is 0; without the elevated write the kill is pointless.
                if (!restartStopped && (now - began).TotalMilliseconds >= ElevationMs)
                {
                    // The prompt was declined (or never answered): leave Explorer alone and
                    // turn the setting back off, so it never looks on while nothing happens.
                    s_restorePromptDeclined = true;
                    Log.Warn("Explorer: auto-restart could not be turned off (Windows' question was answered no, or the elevated step did not finish); leaving Explorer alone this run and turning Replace Explorer off.");
                    ElevationDeclined?.Invoke();
                    return;
                }

                if (quiet && (markers || grace) && restartStopped)
                {
                    Log.Info("Explorer: autostart settled (markers: " + markers + ", after "
                        + ((int)(now - began).TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " s); closing the shell explorer (pid " + pid.ToString(System.Globalization.CultureInfo.InvariantCulture) + ").");
                    break;
                }

                if (deadline)
                {
                    Log.Warn("Explorer: still busy after " + ((int)(now - began).TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " s; leaving it alone this run.");
                    return;
                }
            }

            // Machitan's desktop first: it is already placed at the bottom of the stacking
            // order, hidden under Progman until Explorer goes. It is made on the UI thread.
            using var ready = new ManualResetEventSlim(false);
            bool readyOk = false;
            bool queued = queue.TryEnqueue(() =>
            {
                try
                {
                    readyOk = desktopReady();
                }
                catch (Exception ex)
                {
                    Log.Error("Explorer: the desktop could not be shown before Explorer closed.", ex);
                }
                finally
                {
                    ready.Set();
                }
            });

            if (!queued || !ready.Wait(TimeSpan.FromSeconds(10)) || !readyOk)
            {
                Log.Warn("Explorer: Machitan's own desktop was not ready; Explorer is left alone this run.");
                RequestRestore();
                return;
            }

            Thread.Sleep(800);

            if (generation != Volatile.Read(ref s_generation))
            {
                Log.Info("Explorer: replacing was cancelled before the handover; Explorer stays.");
                RequestRestore();
                return;
            }

            if (pid != 0 && !AutoRestartIsZero())
            {
                // The value went back (restore raced the kill): do not kill into a respawn.
                Log.Warn("Explorer: auto-restart is on again; leaving Explorer alone this run.");
                return;
            }

            // The recovery record must exist before Explorer goes. Otherwise a crash or kill
            // in the handover (or a failed write) would leave no shell to bring Explorer back.
            if (!WriteMarker())
            {
                Log.Warn("Explorer: the recovery record could not be written; Explorer is left alone this run.");
                RequestRestore();
                return;
            }

            if (pid != 0)
            {
                try
                {
                    using Process shell = Process.GetProcessById(pid);
                    shell.Kill();
                    Log.Info("Explorer: the shell explorer.exe was closed.");
                }
                catch (Exception ex)
                {
                    if (ShellExplorerPid() != 0)
                    {
                        ClearMarker();
                        Log.Error("Explorer: the shell explorer.exe could not be closed; Machitan's desktop stays hidden under it.", ex);
                        RequestRestore();
                        return;
                    }

                    Log.Info("Explorer: the shell explorer.exe had already closed; using Machitan's desktop.");
                }
            }
            else
            {
                Log.Info("Explorer: there was no shell explorer to close.");
            }

            StartAppRuntime();
            Replaced = true;
            s_shellWasOurs = true;
            ReplacedChanged?.Invoke(true);
        }
        catch (Exception ex)
        {
            Log.Error("Explorer: replacing it failed; it stays as it is.", ex);
        }
    }

    /// <summary>
    /// Explorer is owed back: prompt to put AutoRestartShell back, start it again and drop the
    /// marker. If the prompt is declined, Explorer still restarts and the restore stays owed
    /// (state file kept) for the next Machitan start. Safe to call more than once.
    /// </summary>
    internal static void Restore()
    {
        Interlocked.Increment(ref s_generation); // Any wait still running stops here.
        bool owed = RestorePending;
        bool restartRestored = File.Exists(StatePath())
            ? RequestRestore()
            : true; // Nothing to put back: the elevated step never turned it off.
        bool shellRestored = true;
        try
        {
            // Owed when this run closed it, the marker says a past run did, or the shell was
            // ours and went missing since (it came back, then died again). Only start one when
            // none owns Progman: a bare explorer.exe with a shell already up just opens a window.
            if (owed && ShellExplorerPid() == 0)
            {
                KillForeignDesktopOwner();
                shellRestored = StartShellExplorer();
                if (shellRestored)
                {
                    // Give Explorer time to create Progman before dropping the recovery record.
                    for (int i = 0; i < 30 && ShellExplorerPid() == 0; i++)
                    {
                        Thread.Sleep(100);
                    }

                    shellRestored = ShellExplorerPid() != 0;
                }

                if (shellRestored)
                {
                    // The new taskbar exists now: apply the state it had before Machitan hid it.
                    ExplorerTaskbar.Restore();
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Explorer: it could not be started again.", ex);
            shellRestored = false;
        }

        bool restored = !owed || (restartRestored && shellRestored);
        if (restored)
        {
            ClearMarker();
            s_shellWasOurs = false;
        }
        else
        {
            Log.Warn("Explorer: its restore is not confirmed yet; the recovery record is kept for a retry.");
            s_shellWasOurs = true;
        }

        Replaced = false;
        ReplacedChanged?.Invoke(false);
    }

    /// <summary>
    /// The guardian's half of Restore: only the marker matters there (it cannot know this
    /// run's flag). Called after the taskbar restore. Starting explorer.exe needs no admin,
    /// so Explorer comes back at once; the AutoRestartShell restore stays a prompt on the
    /// next normal Machitan start. The guardian never prompts on its own.
    /// </summary>
    internal static void RestoreFromMarker()
    {
        if (!RestoreOwed())
        {
            return;
        }

        if (ShellExplorerPid() == 0)
        {
            try
            {
                KillForeignDesktopOwner();
            }
            catch (Exception)
            {
            }

            StartShellExplorer();
        }

        bool shellBack = false;
        for (int i = 0; i < 30 && !shellBack; i++)
        {
            shellBack = ShellExplorerPid() != 0;
            if (!shellBack)
            {
                Thread.Sleep(100);
            }
        }

        if (shellBack)
        {
            try
            {
                ExplorerTaskbar.Restore();
            }
            catch (Exception)
            {
            }

            if (!File.Exists(StatePath()))
            {
                ClearMarker();
            }

            Log.Info("Guardian: explorer.exe is back (Machitan had replaced it)."
                + (File.Exists(StatePath())
                    ? " AutoRestartShell is still off; Machitan will ask to restore it on its next start."
                    : string.Empty));
        }
        else
        {
            Log.Warn("Guardian: Explorer is not confirmed back yet; the recovery record is kept.");
        }
    }

    /// <summary>
    /// File Explorer on demand while the shell is Machitan's: never a bare explorer.exe (with
    /// no shell running that would become the shell again), always a folder window.
    /// </summary>
    internal static bool OpenFileExplorer()
    {
        try
        {
            // /separate: with "launch folder windows in a separate process" off, explorer.exe
            // would ask the (absent) shell to open the window and nothing would happen.
            var start = new ProcessStartInfo("explorer.exe", "/separate,shell:MyComputerFolder")
            {
                UseShellExecute = true,
            };
            using Process? explorer = Process.Start(start);
            Log.Info("Explorer: File Explorer asked for (pid "
                + (explorer?.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?") + ").");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Explorer: File Explorer could not be opened.", ex);
            return false;
        }
    }

    /// <summary>
    /// Called on a slow timer while the setting is on: if a shell explorer is back on its own
    /// (the user started it, or it restarted itself), Machitan's desktop steps aside for the
    /// rest of this run instead of fighting it.
    /// </summary>
    /// <returns>True when Explorer came back and the desktop should hide.</returns>
    internal static bool ExplorerCameBack()
    {
        if (!Replaced)
        {
            return false;
        }

        if (ShellExplorerPid() == 0)
        {
            // A Progman owned by something else (ShellAppRuntime) is not Explorer coming back;
            // it would hide Machitan's desktop, so it goes.
            KillForeignDesktopOwner();
            return false;
        }

        Log.Info("Explorer: a shell explorer is back; Machitan's desktop steps aside this run.");
        // The marker stays: if that explorer dies before Machitan does, Restore() still knows
        // the shell was ours to give back.
        s_shellWasOurs = true;
        Replaced = false;
        StoodDown = true;
        ReplacedChanged?.Invoke(false);
        return true;
    }

    /// <summary>A marker only counts while no shell explorer owns Progman; a live one makes it stale.</summary>
    private static void ClearMarkerIfShellBack()
    {
        try
        {
            if (RestoreOwed() && ShellExplorerPid() != 0)
            {
                File.Delete(AppPaths.ExplorerReplacedFile);
                Log.Info("Explorer: the marker was stale (a shell explorer is running); removed.");
            }
        }
        catch (Exception)
        {
        }
    }

    private static bool WriteMarker()
    {
        try
        {
            AppPaths.EnsureDataFolder();
            File.WriteAllText(AppPaths.ExplorerReplacedFile, DateTime.Now.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("Explorer: the recovery record could not be written.", ex);
            return false;
        }
    }

    private static void ClearMarker()
    {
        try
        {
            if (File.Exists(AppPaths.ExplorerReplacedFile))
            {
                File.Delete(AppPaths.ExplorerReplacedFile);
            }
        }
        catch (Exception)
        {
            // A marker that cannot be deleted only costs one extra explorer.exe next time.
        }
    }

    /// <summary>
    /// Explorer's sign-in markers for this session (written just before its Run keys and
    /// Startup folder passes). Newer builds may not write them; the grace time covers that.
    /// </summary>
    private static bool AutostartMarkersWritten()
    {
        try
        {
            int session = Process.GetCurrentProcess().SessionId;
            const string root = @"Software\Microsoft\Windows\CurrentVersion\Explorer\SessionInfo\";
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(root + session.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return key?.GetValue("RunStuffHasBeenRun") is not null && key.GetValue("StartupHasBeenRun") is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The pids of the processes <paramref name="parent"/> started (WMI; -1 for none yet).</summary>
    private static int[] ChildrenOf(int parent)
    {
        if (parent <= 0)
        {
            return Array.Empty<int>();
        }

        try
        {
            var children = new System.Collections.Generic.List<int>();
            using var searcher = new ManagementObjectSearcher(
                "SELECT ProcessId FROM Win32_Process WHERE ParentProcessId = " + parent.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (ManagementObject row in searcher.Get())
            {
                if (row["ProcessId"] is uint child)
                {
                    children.Add((int)child);
                }
            }

            return children.ToArray();
        }
        catch (Exception ex)
        {
            Log.Warn("Explorer: its running programs could not be listed; the wait goes on with what is known.", ex);
            return Array.Empty<int>();
        }
    }

    private static bool SameSet(int[] a, int[] b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        foreach (int value in a)
        {
            if (Array.IndexOf(b, value) < 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Store apps need the immersive shell services Explorer hosted; without them activation
    /// fails. ShellAppRuntime provides them without an Explorer shell. Once, after Explorer is gone.
    /// </summary>
    private static void StartAppRuntime()
    {
        try
        {
            if (User32.GetShellWindow() != 0)
            {
                return;
            }

            string runtime = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "System32", "ShellAppRuntime.exe");
            if (!File.Exists(runtime))
            {
                return;
            }

            bool running = false;
            foreach (Process process in Process.GetProcessesByName("ShellAppRuntime"))
            {
                running = true;
                process.Dispose();
            }

            if (!running)
            {
                Process.Start(new ProcessStartInfo(runtime) { UseShellExecute = false, CreateNoWindow = true });
                Log.Info("Explorer: ShellAppRuntime started for Store apps.");
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Explorer: ShellAppRuntime could not be started; Store apps may fail to open.", ex);
        }
    }

    /// <summary>Starts explorer.exe again as the shell, with the user's normal token.</summary>
    private static bool StartShellExplorer()
    {
        try
        {
            var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
            using Process? explorer = Process.Start(start);
            Log.Info("Explorer: explorer.exe started again" + (explorer is null ? "." : " (pid " + explorer.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")."));
            return explorer is not null;
        }
        catch (Exception ex)
        {
            Log.Error("Explorer: explorer.exe could not be started.", ex);
            return false;
        }
    }

    // ---------------------------------------------------------------- AutoRestartShell (elevation)

    // userinit.exe restarts the shell explorer.exe within seconds of it dying while
    // HKLM\...\Winlogon\AutoRestartShell is not 0 (the default). Writing that value needs
    // administrator, which Machitan does not have. Every write asks Windows at that moment
    // (the runas verb on a short-lived Machitan.exe --desktop-shell <disable|restore>); there
    // is no standing task a same-user process could trigger silently. The original value's
    // backup is desktop-shell.state, kept until a restore actually succeeds.

    /// <summary>The two operations the elevated step accepts. Nothing else is ever passed.</summary>
    private enum ElevatedOp
    {
        Disable,
        Restore,
    }

    /// <summary>Kicks off the elevation on a thread: prompt, then "disable". The wait loop polls the value itself.</summary>
    internal static void BeginElevation()
    {
        Thread thread = new(ElevateDisable)
        {
            IsBackground = true,
            Name = "Machitan desktop admin",
        };
        thread.Start();
    }

    private static void ElevateDisable()
    {
        int generation = Volatile.Read(ref s_generation);
        try
        {
            if (generation != Volatile.Read(ref s_generation))
            {
                return; // Replace Explorer was turned off before the prompt even started.
            }

            int code = RunElevatedOp(ElevatedOp.Disable);
            if (code != 0)
            {
                Log.Warn("Explorer: auto-restart was not turned off (the elevated step ended with "
                    + code + ", 1223 means Windows' question was answered no); auto-restart stays on.");
                return; // The wait loop reports the timeout and turns the setting back off.
            }

            if (generation != Volatile.Read(ref s_generation))
            {
                // The setting went off while the prompt was open. Put the original value back
                // now rather than leaving auto-restart off until the next watch tick.
                for (int i = 0; i < 30 && !File.Exists(StatePath()); i++)
                {
                    Thread.Sleep(50);
                }

                RequestRestore();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Explorer: the admin step could not start.", ex);
        }
    }

    /// <summary>
    /// Asks Windows to restore AutoRestartShell (one prompt, now). False when declined (1223)
    /// or otherwise not done: the state file stays, so the restore is offered again on the
    /// next Machitan start. A declined prompt this run is remembered and not repeated by
    /// the watch; a fresh <see cref="BeginReplace"/> clears it.
    /// </summary>
    private static bool RequestRestore()
    {
        try
        {
            if (!File.Exists(StatePath()))
            {
                return true; // Never disabled (or already restored): nothing owed.
            }

            if (s_restorePromptDeclined)
            {
                return false;
            }

            int code = RunElevatedOp(ElevatedOp.Restore);
            if (code != 0)
            {
                s_restorePromptDeclined = true;
                Log.Warn(code == AdminKeys.ErrorCancelled
                    ? "Explorer: auto-restart was not restored (Windows' question was answered no); it stays off and Machitan will ask again on its next start. Explorer is being restarted anyway."
                    : "Explorer: auto-restart was not restored (the elevated step ended with " + code + "); it stays off and Machitan will ask again on its next start. Explorer is being restarted anyway.");
                return false;
            }

            for (int i = 0; i < 30 && File.Exists(StatePath()); i++)
            {
                Thread.Sleep(50);
            }

            if (File.Exists(StatePath()))
            {
                s_restorePromptDeclined = true;
                Log.Warn("Explorer: auto-restart did not come back confirmed; it stays off and Machitan will ask again on its next start.");
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            s_restorePromptDeclined = true;
            Log.Warn("Explorer: auto-restart could not be handed back.", ex);
            return false;
        }
    }

    // ---------------------------------------------------------------- elevation plumbing

    /// <summary>
    /// Runs Machitan.exe --desktop-shell &lt;disable|restore&gt; elevated (runas: Windows asks,
    /// each time). Waits briefly so a "no" comes back at once. 1223 = answered no.
    /// </summary>
    private static int RunElevatedOp(ElevatedOp op)
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
        {
            Log.Warn("Explorer: Machitan's own path is not known; the elevated step was not started.");
            return -1;
        }

        lock (s_elevationLock)
        {
            try
            {
                var start = new ProcessStartInfo(exe)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                };
                start.ArgumentList.Add(ElevatedArgument);
                start.ArgumentList.Add(op == ElevatedOp.Disable ? "disable" : "restore");
                using Process? process = Process.Start(start);
                if (process is null)
                {
                    return -1;
                }

                if (process.WaitForExit(120000))
                {
                    return process.ExitCode;
                }

                Log.Warn("Explorer: the elevated step did not finish within two minutes; Windows may still be waiting for an answer.");
                return -2;
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == AdminKeys.ErrorCancelled)
            {
                return AdminKeys.ErrorCancelled;
            }
            catch (Exception ex)
            {
                Log.Warn("Explorer: the elevated step could not be started.", ex);
                return -1;
            }
        }
    }

    /// <summary>
    /// Migration: delete the DesktopShell standing task earlier builds made, and delete an
    /// AdminKeys task unless it is exactly the safe installed-copy task (Program Files,
    /// this user, highest rights, no trigger, only --adminkeys). That valid task is the
    /// installer's ask-once mechanism and is preserved. When the installed copy has the
    /// option on, AdminKeys itself replaces an unsafe task, so migration leaves that one
    /// to it and does not ask twice. Deleting needs administrator, so this asks once per
    /// unsafe task; a "no" is logged and retried next start.
    /// </summary>
    internal static void RemoveLegacyStandingTasks(bool adminKeysWillRepair)
    {
        if (TaskExists(DesktopTaskName) == 0)
        {
            DeleteStandingTask(DesktopTaskName);
        }

        if (TaskExists(AdminKeys.TaskName) != 0 || adminKeysWillRepair)
        {
            return;
        }

        bool valid = false;
        try
        {
            valid = AdminKeys.HasValidProtectedTaskAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.Warn("Migration: the AdminKeys task could not be checked; it was not trusted.", ex);
        }

        if (!valid)
        {
            DeleteStandingTask(AdminKeys.TaskName);
        }
    }

    private static void DeleteStandingTask(string name)
    {
        try
        {
            var start = new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
                "/delete /tn \"" + name + "\" /f")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            using Process? process = Process.Start(start);
            if (process is not null && process.WaitForExit(120000) && process.ExitCode == 0)
            {
                Log.Info("Migration: the unsafe standing task " + name + " was deleted.");
            }
            else
            {
                Log.Warn("Migration: the unsafe standing task " + name + " could not be deleted (Windows' question was answered no, or schtasks failed); it is left in place and deletion is retried on the next start.");
            }
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == AdminKeys.ErrorCancelled)
        {
            Log.Info("Migration: deleting the unsafe standing task " + name + " was answered no; it stays for now and deletion is retried on the next start.");
        }
        catch (Exception ex)
        {
            Log.Warn("Migration: the unsafe standing task " + name + " could not be deleted.", ex);
        }
    }

    /// <summary>
    /// Machitan.exe --desktop-shell &lt;disable|restore&gt;: the one-shot elevated step, started
    /// with runas. The operation is a strict enum (disable/restore); anything else is rejected
    /// before touching the registry. No UI; returns 0 (1 on failure). Safe to run any time.
    /// </summary>
    internal static int RunElevated(string[] args)
    {
        try
        {
            if (args.Length != 2 || !TryParseOp(args[1], out ElevatedOp op))
            {
                Log.Warn("Explorer: the elevated step was given an unknown operation; nothing was changed.");
                return 1;
            }

            if (op == ElevatedOp.Disable)
            {
                // Back up the current value first (an absent value counts), then stop the restart.
                // A second disable before a restore keeps the first backup: it is the real original.
                object? current = ReadAutoRestart();
                // An empty state file (cut short by a power loss) holds no original, so it is written again.
                if (!File.Exists(StatePath()) || string.IsNullOrEmpty(ReadState()))
                {
                    WriteState(current is int value
                        ? value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : "absent");
                }

                WriteAutoRestart(0);
                if (!AutoRestartIsZero())
                {
                    Log.Error("Explorer: AutoRestartShell did not become 0; the elevated step failed.");
                    return 1;
                }

                Log.Info("Explorer: AutoRestartShell set to 0 (was " + (current?.ToString() ?? "absent") + ").");
            }
            else
            {
                string? state = ReadState();
                if (state is not null && state.Length == 0)
                {
                    // Cut short by a power loss: the file holds no original, so nothing is restored.
                    Log.Warn("Explorer: the saved AutoRestartShell state is empty; it was not changed.");
                    DeleteState();
                }
                else if (state is not null)
                {
                    if (state == "absent")
                    {
                        DeleteAutoRestart();
                    }
                    else if (IsValidOriginal(state, out int original))
                    {
                        WriteAutoRestart(original);
                    }
                    else
                    {
                        Log.Warn("Explorer: the saved original AutoRestartShell is not understood; it was not changed.");
                        return 1;
                    }

                    DeleteState();
                    Log.Info("Explorer: AutoRestartShell restored" + (state == "absent" ? " to absent." : " to " + state + "."));
                }
            }

            return 0;
        }
        catch (Exception ex)
        {
            Log.Error("Explorer: the elevated step failed.", ex);
            return 1;
        }
    }

    /// <summary>Only "disable" and "restore" are accepted; everything else is ignored.</summary>
    private static bool TryParseOp(string? text, out ElevatedOp op)
    {
        if (string.Equals(text, "disable", StringComparison.Ordinal))
        {
            op = ElevatedOp.Disable;
            return true;
        }

        if (string.Equals(text, "restore", StringComparison.Ordinal))
        {
            op = ElevatedOp.Restore;
            return true;
        }

        op = default;
        return false;
    }

    /// <summary>A saved original is the text of a DWORD from the registry, or "absent".</summary>
    private static bool IsValidOriginal(string state, out int original)
    {
        if (int.TryParse(state, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out original)
            && original >= 0 && original <= 1)
        {
            return true;
        }

        original = 0;
        return false;
    }

    /// <summary>True when AutoRestartShell reads 0 (the value users can read without admin).</summary>
    private static bool AutoRestartIsZero()
    {
        try
        {
            return ReadAutoRestart() is int value && value == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static object? ReadAutoRestart()
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(WinlogonKey, writable: false);
        return key?.GetValue(AutoRestartValue);
    }

    private static void WriteAutoRestart(int value)
    {
        using RegistryKey? key = Registry.LocalMachine.CreateSubKey(WinlogonKey, writable: true);
        key?.SetValue(AutoRestartValue, value, RegistryValueKind.DWord);
    }

    private static void DeleteAutoRestart()
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(WinlogonKey, writable: true);
        key?.DeleteValue(AutoRestartValue, throwOnMissingValue: false);
    }

    // ---------------------------------------------------------------- legacy task query and its files

    /// <summary>schtasks exit code for a query: 0 when the task exists, non-zero otherwise.</summary>
    private static int TaskExists(string name)
    {
        return AdminKeys.RunSchtasksAsync("/query /tn \"" + name + "\"", elevated: false, tag: "Explorer")
            .GetAwaiter().GetResult();
    }

    private static string StatePath() => Path.Combine(AppPaths.DataFolder, StateFile);

    private static void WriteState(string state)
    {
        AppPaths.EnsureDataFolder();
        AtomicFile.WriteAllText(StatePath(), state);
    }

    private static string? ReadState()
    {
        try
        {
            return File.Exists(StatePath()) ? File.ReadAllText(StatePath()).Trim() : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void DeleteState()
    {
        try
        {
            if (File.Exists(StatePath()))
            {
                File.Delete(StatePath());
            }
        }
        catch (Exception)
        {
        }
    }
}
