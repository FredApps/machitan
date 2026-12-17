using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Machitan.Core;
using Machitan.Interop;

namespace Machitan.Shell;

/// <summary>
/// Machitan's shortcuts while an app running as administrator is in front (regedit, Event
/// Viewer, Task Manager). Windows keeps the keys of such an app from every program that runs
/// with fewer rights, Machitan's keyboard hook included. So, when the user turns this on
/// (Settings > Shortcuts, off by default), a small part of Machitan runs as administrator:
/// Machitan.exe --adminkeys, with no window, only a keyboard hook. It acts only while an app
/// with more rights than Machitan is in front, catches the same keys Machitan's own hook
/// catches (a lone Win, Win+1..9 and the like), and hands them to Machitan, which does the rest.
///
/// For the installed copy in Program Files, it starts through a Windows scheduled task
/// ("Machitan\AdminKeys", run with the highest rights), made once by the installer while
/// Setup already has administrator rights: Windows asks in the installer and not again at
/// each start. Program Files is the safety condition: a same-user process cannot replace
/// the exe the task names. A dev or portable copy outside Program Files never gets that
/// standing task; its helper is started with runas for the session, so Windows asks each
/// time that copy starts. Turning the option off ends the helper and leaves an installed
/// copy's task dormant; uninstall removes it. Machitan exiting ends the helper too, and a
/// helper whose shell is gone ends itself, so it never outlives the session as an orphan.
///
/// This side lives in the shell (UI thread): a message-only window the helper finds, tells
/// itself to, and posts the caught keys to. The helper's side is <see cref="AdminKeysHelper"/>.
/// </summary>
internal sealed class AdminKeys : IDisposable
{
    internal const string Argument = "--adminkeys";

    /// <summary>The installer's step: make the task and turn the option on (see <see cref="SetUpForInstaller"/>).</summary>
    internal const string SetupArgument = "--setup-adminkeys";
    internal const string HostClass = "MachitanAdminKeysHost";
    internal const string HelperClass = "MachitanAdminKeysHelper";

    /// <summary>
    /// The standing task for the installed copy in Program Files. A task with this name is
    /// kept only when it still names a protected Machitan.exe with exactly the helper
    /// argument; anything else is legacy or unsafe and is removed or replaced.
    /// </summary>
    internal const string TaskName = @"Machitan\AdminKeys";

    // Helper to shell (posted; a higher-rights process may post to a lower one).
    internal const uint MsgHello = User32.WM_APP + 0x31;
    internal const uint MsgLoneWin = User32.WM_APP + 0x32;
    internal const uint MsgShortcut = User32.WM_APP + 0x33;
    internal const uint MsgGoodbye = User32.WM_APP + 0x34;

    /// <summary>A volume key the helper kept from Windows (wParam: the key), for VolumeKeys.</summary>
    internal const uint MsgVolumeKey = User32.WM_APP + 0x35;

    // Shell to helper (WM_COPYDATA, the one message the helper lets through from lower rights).
    internal const nuint DataShortcuts = 1;
    internal const nuint DataForeground = 2;
    internal const nuint DataQuit = 3;

    /// <summary>Whether the helper takes the volume keys: one byte, 1 or 0.</summary>
    internal const nuint DataVolumeKeys = 4;

    private static bool s_classRegistered;

    /// <summary>Where the volume keys the helper took go (VolumeKeys); null: the helper leaves them to Windows.</summary>
    private static Action<uint>? s_volumeKeySink;

    /// <summary>The last sink, for keys a helper still sends after it was told to stop (they still change the volume).</summary>
    private static Action<uint>? s_volumeKeyFallback;

    private readonly KeyboardService _keyboard;
    private readonly Action? _onLoneWin;
    private nint _hwnd;
    private nint _helper;

    private AdminKeys(KeyboardService keyboard, Action? onLoneWin)
    {
        _keyboard = keyboard;
        _onLoneWin = onLoneWin;
    }

    /// <summary>The running one, while the option is on.</summary>
    internal static AdminKeys? Current { get; private set; }

    /// <summary>True once the helper has said hello (and has not left).</summary>
    internal bool Connected => _helper != 0 && User32.IsWindow(_helper);

    /// <summary>
    /// Makes the window the helper looks for, then starts the helper: through its task for
    /// the installed copy, with runas for a dev or portable copy. UI thread.
    /// </summary>
    internal static AdminKeys? Start(KeyboardService keyboard, Action? onLoneWin, bool launchHelper = true)
    {
        Current?.Dispose();
        var keys = new AdminKeys(keyboard, onLoneWin);
        if (!keys.MakeWindow())
        {
            return null;
        }

        Current = keys;
        if (launchHelper)
        {
            _ = LaunchHelperAsync();
        }

        return keys;
    }

    public void Dispose()
    {
        if (_helper != 0 && User32.IsWindow(_helper))
        {
            SendToHelper(DataQuit, ReadOnlySpan<byte>.Empty, 500);
        }

        _helper = 0;
        if (_hwnd != 0)
        {
            User32.DestroyWindow(_hwnd);
            _hwnd = 0;
        }

        if (ReferenceEquals(Current, this))
        {
            Current = null;
        }
    }

    /// <summary>
    /// The volume keys while an app running as administrator is in front: the helper keeps them
    /// from Windows and passes them on to <paramref name="sink"/> (UI thread). Null leaves them to
    /// Windows. Kept for a helper that starts later. UI thread.
    /// </summary>
    internal static void SetVolumeKeySink(Action<uint>? sink)
    {
        bool changed = (sink is null) != (s_volumeKeySink is null);
        s_volumeKeySink = sink;
        s_volumeKeyFallback = sink ?? s_volumeKeyFallback;
        if (changed && Current is { Connected: true } keys)
        {
            keys.SendVolumeKeys();
        }
    }

    /// <summary>
    /// Asks the helper (which runs as administrator, so Windows lets it) to let Machitan bring a
    /// window to the front over an app running as administrator. True when the helper said yes.
    /// </summary>
    internal bool AllowForeground()
    {
        return Connected && SendToHelper(DataForeground, ReadOnlySpan<byte>.Empty, 300) == 1;
    }

    // ---------------------------------------------------------------- launching the helper

    /// <summary>True when this copy is in Program Files, where a standing task may name it.</summary>
    internal static bool IsProtectedCurrentCopy => IsProtectedPath(Environment.ProcessPath);

    /// <summary>
    /// Starts the helper. The installed copy uses its scheduled task and does not ask
    /// again; if that task is missing or no longer names this protected copy exactly,
    /// Windows asks once to make it again. A dev or portable copy is started with runas
    /// for this session and never gets a standing task. True when the helper was started;
    /// false when Windows was answered no or the helper could not start.
    /// </summary>
    internal static async Task<bool> LaunchHelperAsync()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
        {
            Log.Warn("Admin keys: Machitan's own path is not known; the helper was not started.");
            return false;
        }

        if (IsProtectedPath(exe))
        {
            if (await HasValidTaskAsync(exe))
            {
                return await RunTaskAsync();
            }

            Log.Warn("Admin keys: the installed copy's task is missing or does not name this copy safely; asking Windows once to make it.");
            return await RegisterTaskAsync(askWindows: true) && await RunTaskAsync();
        }

        int code = await Task.Run(() =>
        {
            try
            {
                var start = new ProcessStartInfo(exe)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                };
                start.ArgumentList.Add(Argument);
                using Process? process = Process.Start(start);
                return process is null ? -1 : 0;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
            {
                return ErrorCancelled;
            }
            catch (Exception ex)
            {
                Log.Error("Admin keys: the helper could not be started.", ex);
                return -1;
            }
        });
        if (code == 0)
        {
            Log.Info("Admin keys: the helper was started elevated for this session (" + ShownPath(exe) + " " + Argument + ").");
            return true;
        }

        Log.Warn(code == ErrorCancelled
            ? "Admin keys: not turned on (Windows' question was answered no)."
            : "Admin keys: the helper did not start (Windows ended the start with " + code + ").");
        return false;
    }

    /// <summary>
    /// Makes (or remakes) the task for this copy of Machitan.exe. Only a copy in Program
    /// Files may have one. Windows asks first, unless <paramref name="askWindows"/> is
    /// false (the installer: already administrator). True when it was made.
    /// </summary>
    private static async Task<bool> RegisterTaskAsync(bool askWindows)
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
        {
            Log.Warn("Admin keys: Machitan's own path is not known; the task was not made.");
            return false;
        }

        if (!IsProtectedPath(exe))
        {
            Log.Warn("Admin keys: this copy is not in Program Files, so no standing task was made for it.");
            return false;
        }

        // An unpredictable name under Machitan's own data folder, not %TEMP%: a same-user
        // process could swap a predictable file before the elevated schtasks reads it.
        string folder = AppPaths.DataFolder;
        string xmlPath = Path.Combine(folder, "adminkeys-task-" + Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(xmlPath, TaskXml(exe), Encoding.Unicode);
            int code = await RunSchtasksAsync("/create /tn \"" + TaskName + "\" /xml \"" + xmlPath + "\" /f", elevated: askWindows);
            if (code == 0)
            {
                Log.Info("Admin keys: the task was made (it starts " + ShownPath(exe) + " " + Argument + ").");
                return true;
            }

            Log.Warn(code == ErrorCancelled
                ? "Admin keys: not turned on (Windows' question was answered no)."
                : "Admin keys: Windows did not make the task (schtasks ended with " + code + ").");
            return false;
        }
        catch (Exception ex)
        {
            Log.Error("Admin keys: the task could not be made.", ex);
            return false;
        }
        finally
        {
            try
            {
                File.Delete(xmlPath);
            }
            catch (Exception ex)
            {
                Log.Warn("Admin keys: the task's temporary file stayed behind.", ex);
            }
        }
    }

    /// <summary>
    /// Machitan.exe --setup-adminkeys: run by the installer (as administrator, with the user's
    /// settings) when its "shortcuts in apps running as administrator" box is ticked. Makes
    /// the task for the installed copy, with no further prompt, and turns the option on for
    /// it. Leaves everything as it is when the option was turned off in Settings (so an
    /// update does not turn it on again), or when settings.json exists but cannot be read
    /// (it is never written over then). No UI. Returns 0, or 1 when the task could not be made.
    /// </summary>
    internal static int SetUpForInstaller()
    {
        var settings = new Config.SettingsStore();
        settings.Load();
        if (settings.ReadFailed)
        {
            Log.Warn("Admin keys (installer): settings.json could not be read; nothing was changed.");
            return 0;
        }

        Config.ShellSettings current = settings.Current;
        if (current.AdminAppShortcutsChosen && !current.AdminAppShortcuts)
        {
            Log.Info("Admin keys (installer): left off, as it was turned off in Settings.");
            return 0;
        }

        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe) || !IsProtectedPath(exe)
            || !RegisterTaskAsync(askWindows: false).GetAwaiter().GetResult())
        {
            Log.Warn("Admin keys (installer): the task was not made; the option stays as it was.");
            return 1;
        }

        settings.Update(
            s =>
            {
                s.AdminAppShortcuts = true;
                s.AdminAppShortcutsFor = exe;
                s.AdminAppShortcutsChosen = true;
            },
            "the installer");
        Log.Info("Admin keys (installer): on for " + exe + ".");
        return 0;
    }

    /// <summary>Starts the helper through its task (no prompt: the task already has the rights).</summary>
    private static async Task<bool> RunTaskAsync()
    {
        int code = await RunSchtasksAsync("/run /tn \"" + TaskName + "\"", elevated: false);
        if (code == 0)
        {
            Log.Info("Admin keys: the helper was started through its task.");
            return true;
        }

        Log.Warn("Admin keys: the helper's task did not start (schtasks ended with " + code + "); turn the option off and on again in Settings > Shortcuts.");
        return false;
    }

    /// <summary>
    /// True when the existing task is exactly the safe installed-copy task: this user,
    /// interactive, highest rights, no trigger, enabled on demand, and one action naming
    /// a Machitan.exe in Program Files with only the helper argument. Used by migration,
    /// which must preserve that task and remove every other task with this name.
    /// </summary>
    internal static async Task<bool> HasValidProtectedTaskAsync()
    {
        string? xml = await QueryTaskXmlAsync();
        return xml is not null && IsValidTaskXml(xml, expectedExe: null);
    }

    /// <summary>True when the existing task is the safe task for this exact copy.</summary>
    private static async Task<bool> HasValidTaskAsync(string exe)
    {
        string? xml = await QueryTaskXmlAsync();
        return xml is not null && IsValidTaskXml(xml, exe);
    }

    /// <summary>The task's XML from schtasks, or null when there is no readable task.</summary>
    private static Task<string?> QueryTaskXmlAsync()
    {
        return Task.Run<string?>(() =>
        {
            try
            {
                var start = new ProcessStartInfo(
                    Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
                    "/query /tn \"" + TaskName + "\" /xml")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    RedirectStandardOutput = true,
                };
                using Process? process = Process.Start(start);
                if (process is null)
                {
                    return null;
                }

                using var output = new MemoryStream();
                Task read = process.StandardOutput.BaseStream.CopyToAsync(output);
                if (!process.WaitForExit(60000))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch (Exception)
                    {
                        // The query is already being abandoned; the log below is enough.
                    }

                    Log.Warn("Admin keys: reading the task took too long; it was not trusted.");
                    return null;
                }

                read.GetAwaiter().GetResult();
                if (process.ExitCode != 0)
                {
                    return null;
                }

                string xml = DecodeTaskXml(output.ToArray());
                int first = xml.IndexOf('<');
                return first >= 0 ? xml[first..] : null;
            }
            catch (Exception ex)
            {
                Log.Warn("Admin keys: the task could not be read; it was not trusted.", ex);
                return null;
            }
        });
    }

    /// <summary>schtasks may write the XML as UTF-16 or as plain console text; accept both.</summary>
    private static string DecodeTaskXml(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes);
        }

        if (bytes.Length >= 4 && bytes[1] == 0 && bytes[3] == 0)
        {
            return Encoding.Unicode.GetString(bytes);
        }

        return Encoding.UTF8.GetString(bytes);
    }

    private static bool IsValidTaskXml(string xml, string? expectedExe)
    {
        try
        {
            XDocument document = XDocument.Parse(xml);
            XElement? root = document.Root;
            if (root is null)
            {
                return false;
            }

            XNamespace ns = root.Name.Namespace;
            XElement? principal = root.Element(ns + "Principals")?.Element(ns + "Principal");
            if (principal is null)
            {
                return false;
            }

            string userId = principal.Element(ns + "UserId")?.Value.Trim() ?? string.Empty;
            string? sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;
            bool sameUser = string.Equals(userId, sid, StringComparison.OrdinalIgnoreCase)
                || string.Equals(userId, Environment.UserName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(userId, Environment.UserDomainName + "\\" + Environment.UserName, StringComparison.OrdinalIgnoreCase);
            if (!sameUser
                || !string.Equals(principal.Element(ns + "LogonType")?.Value.Trim(), "InteractiveToken", StringComparison.Ordinal)
                || !string.Equals(principal.Element(ns + "RunLevel")?.Value.Trim(), "HighestAvailable", StringComparison.Ordinal))
            {
                return false;
            }

            XElement? settings = root.Element(ns + "Settings");
            if (settings is not null
                && (!IsTrueOrAbsent(settings.Element(ns + "Enabled")?.Value)
                    || !IsTrueOrAbsent(settings.Element(ns + "AllowStartOnDemand")?.Value)))
            {
                return false;
            }

            XElement? triggers = root.Element(ns + "Triggers");
            if (triggers is not null)
            {
                foreach (XElement _ in triggers.Elements())
                {
                    return false;
                }
            }

            XElement? actions = root.Element(ns + "Actions");
            if (actions is null)
            {
                return false;
            }

            XElement? exec = null;
            foreach (XElement candidate in actions.Elements(ns + "Exec"))
            {
                if (exec is not null)
                {
                    return false;
                }

                exec = candidate;
            }

            if (exec is null
                || !string.Equals(exec.Element(ns + "Arguments")?.Value.Trim(), Argument, StringComparison.Ordinal))
            {
                return false;
            }

            string command = NormalizePath(exec.Element(ns + "Command")?.Value);
            string workingDirectory = NormalizePath(exec.Element(ns + "WorkingDirectory")?.Value);
            if (workingDirectory.Length > 0
                && !string.Equals(workingDirectory, Path.GetDirectoryName(command), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return expectedExe is not null
                ? string.Equals(command, NormalizePath(expectedExe), StringComparison.OrdinalIgnoreCase)
                : IsProtectedPath(command)
                    && string.Equals(Path.GetFileName(command), "Machitan.exe", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool IsTrueOrAbsent(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            || string.Equals(value.Trim(), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        string trimmed = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        try
        {
            return Path.GetFullPath(trimmed);
        }
        catch (Exception)
        {
            return trimmed;
        }
    }

    private static bool IsProtectedPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        string full = NormalizePath(path);
        foreach (Environment.SpecialFolder folder in new[]
        {
            Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86,
        })
        {
            string root = Environment.GetFolderPath(folder);
            if (root.Length > 0
                && full.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string ShownPath(string exe)
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return profile.Length > 0 && exe.StartsWith(profile, StringComparison.OrdinalIgnoreCase)
            ? "~" + exe[profile.Length..]
            : exe;
    }

    /// <summary>The task: no trigger (Machitan starts it), this user, the highest rights, no time limit.</summary>
    private static string TaskXml(string exe)
    {
        string user = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? string.Empty;
        return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n"
            + "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n"
            + "  <RegistrationInfo>\r\n"
            + "    <Description>Machitan: its keyboard shortcuts while an app running as administrator is in front. Started by Machitan; removed on uninstall.</Description>\r\n"
            + "  </RegistrationInfo>\r\n"
            + "  <Principals>\r\n"
            + "    <Principal id=\"Author\">\r\n"
            + "      <UserId>" + SecurityElement.Escape(user) + "</UserId>\r\n"
            + "      <LogonType>InteractiveToken</LogonType>\r\n"
            + "      <RunLevel>HighestAvailable</RunLevel>\r\n"
            + "    </Principal>\r\n"
            + "  </Principals>\r\n"
            + "  <Settings>\r\n"
            + "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n"
            + "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n"
            + "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n"
            + "    <AllowHardTerminate>true</AllowHardTerminate>\r\n"
            + "    <StartWhenAvailable>false</StartWhenAvailable>\r\n"
            + "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n"
            + "    <Enabled>true</Enabled>\r\n"
            + "    <Hidden>false</Hidden>\r\n"
            + "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n"
            + "    <Priority>4</Priority>\r\n"
            + "  </Settings>\r\n"
            + "  <Actions Context=\"Author\">\r\n"
            + "    <Exec>\r\n"
            + "      <Command>" + SecurityElement.Escape(exe) + "</Command>\r\n"
            + "      <Arguments>" + Argument + "</Arguments>\r\n"
            + "    </Exec>\r\n"
            + "  </Actions>\r\n"
            + "</Task>\r\n";
    }

    /// <summary>1223 = the user answered no to Windows' question (ERROR_CANCELLED).</summary>
    internal const int ErrorCancelled = 1223;

    internal static Task<int> RunSchtasksAsync(string arguments, bool elevated, string tag = "Admin keys")
    {
        return Task.Run(() =>
        {
            try
            {
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), arguments)
                {
                    UseShellExecute = elevated,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                };
                if (elevated)
                {
                    start.Verb = "runas";
                }

                using Process? process = Process.Start(start);
                if (process is null)
                {
                    return -1;
                }

                if (!process.WaitForExit(60000))
                {
                    return -2;
                }

                return process.ExitCode;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
            {
                return ErrorCancelled;
            }
            catch (Exception ex)
            {
                Log.Warn(tag + ": schtasks could not be run.", ex);
                return -1;
            }
        });
    }

    // ---------------------------------------------------------------- the window the helper talks to

    private unsafe bool MakeWindow()
    {
        nint instance = Kernel32.GetModuleHandleW(null);
        if (!s_classRegistered)
        {
            fixed (char* className = HostClass)
            {
                var windowClass = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW),
                    lpfnWndProc = &WndProc,
                    hInstance = instance,
                    lpszClassName = className,
                };
                if (User32.RegisterClassExW(&windowClass) == 0 && Marshal.GetLastPInvokeError() != User32.ERROR_CLASS_ALREADY_EXISTS)
                {
                    Log.Warn("Admin keys: Machitan's window for the helper could not be set up.");
                    return false;
                }
            }

            s_classRegistered = true;
        }

        _hwnd = User32.CreateWindowEx(0, HostClass, string.Empty, 0, 0, 0, 0, 0, MessageOnlyParent, 0, instance, 0);
        if (_hwnd == 0)
        {
            Log.Warn("Admin keys: Machitan's window for the helper could not be made (error " + Marshal.GetLastPInvokeError() + ").");
            return false;
        }

        return true;
    }

    /// <summary>HWND_MESSAGE: a window that only receives messages.</summary>
    internal const nint MessageOnlyParent = -3;

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        try
        {
            if (Current is AdminKeys keys && keys._hwnd == hwnd)
            {
                switch (message)
                {
                    case MsgHello:
                        keys.OnHello(wParam);
                        return 0;
                    case MsgLoneWin:
                        keys._onLoneWin?.Invoke();
                        return 0;
                    case MsgShortcut:
                        keys._keyboard.RunByIndex((int)wParam);
                        return 0;
                    case MsgVolumeKey:
                        if (s_volumeKeySink is { } volumeSink)
                        {
                            volumeSink((uint)wParam);
                        }
                        else
                        {
                            // The helper missed "stop": the key still does its job, and it is told again.
                            s_volumeKeyFallback?.Invoke((uint)wParam);
                            keys.SendVolumeKeys();
                        }

                        return 0;
                    case MsgGoodbye:
                        keys._helper = 0;
                        Log.Info("Admin keys: the helper ended.");
                        return 0;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Admin keys: a message from the helper could not be handled.", ex);
        }

        return User32.DefWindowProcW(hwnd, message, wParam, lParam);
    }

    /// <summary>The helper is up: give it the shortcuts to catch.</summary>
    private void OnHello(nint helper)
    {
        if (!User32.IsWindow(helper) || User32.GetWindowThreadProcessId(helper, out uint process) == 0)
        {
            return;
        }

        _helper = helper;
        IReadOnlyList<(int Index, HotkeyDefinition Definition)> caught = _keyboard.CaughtByHook;
        byte[] table = new byte[4 + (caught.Count * 12)];
        BitConverter.TryWriteBytes(table.AsSpan(0, 4), caught.Count);
        for (int i = 0; i < caught.Count; i++)
        {
            int at = 4 + (i * 12);
            BitConverter.TryWriteBytes(table.AsSpan(at, 4), caught[i].Index);
            BitConverter.TryWriteBytes(table.AsSpan(at + 4, 4), caught[i].Definition.Modifiers);
            BitConverter.TryWriteBytes(table.AsSpan(at + 8, 4), caught[i].Definition.Key);
        }

        bool sent = SendToHelper(DataShortcuts, table, 2000) == 1;
        Log.Info("Admin keys: the helper is running (process " + process + "); "
            + (sent ? caught.Count + " shortcut(s) handed over." : "it did not take the shortcuts."));
        if (s_volumeKeySink is not null)
        {
            SendVolumeKeys();
        }
    }

    /// <summary>Tells the helper whether to take the volume keys.</summary>
    private void SendVolumeKeys()
    {
        bool on = s_volumeKeySink is not null;
        ReadOnlySpan<byte> data = stackalloc byte[] { on ? (byte)1 : (byte)0 };
        if (SendToHelper(DataVolumeKeys, data, 1000) != 1)
        {
            Log.Warn(on
                ? "Admin keys: the helper did not take the volume keys; while an app running as administrator is in front they stay Windows'."
                : "Admin keys: the helper did not give the volume keys back; while an app running as administrator is in front Machitan still changes the volume.");
        }
    }

    private unsafe nint SendToHelper(nuint kind, ReadOnlySpan<byte> data, uint timeoutMs)
    {
        nint helper = _helper;
        if (helper == 0)
        {
            return 0;
        }

        fixed (byte* bytes = data)
        {
            var copy = new COPYDATASTRUCT { dwData = kind, cbData = (uint)data.Length, lpData = (nint)bytes };
            nint sent = User32.SendMessageTimeoutW(helper, User32.WM_COPYDATA, _hwnd, (nint)(&copy), User32.SMTO_ABORTIFHUNG, timeoutMs, out nint result);
            return sent == 0 ? 0 : result;
        }
    }
}
