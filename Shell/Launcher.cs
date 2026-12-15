using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Machitan.Core;
using Machitan.Interop;

namespace Machitan.Shell;

/// <summary>Starts apps, shortcuts and files the way Explorer would.</summary>
internal static class Launcher
{
    private const string AppsFolderPrefix = "shell:AppsFolder\\";

    /// <summary>An exe, a .lnk, a document, or "shell:AppsFolder\&lt;app ID&gt;" for store apps.</summary>
    internal static bool Start(string target)
    {
        // Bare explorer.exe with no shell running would become the shell again; while Machitan's
        // own desktop is up, "File Explorer" always means a folder window instead.
        if (ExplorerShell.Replaced && IsExplorer(target))
        {
            return ExplorerShell.OpenFileExplorer();
        }

        try
        {
            ProcessStartInfo start;
            if (target.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase))
            {
                // Store apps activate through the system activation manager: no explorer.exe
                // needed (with the shell gone, explorer's own activation is what fails).
                if (ActivateStoreApp(target[AppsFolderPrefix.Length..]))
                {
                    return true;
                }

                // Explorer starts store apps by app ID.
                start = new ProcessStartInfo("explorer.exe")
                {
                    UseShellExecute = true,
                };
                start.ArgumentList.Add(target);
            }
            else
            {
                start = new ProcessStartInfo(target)
                {
                    UseShellExecute = true,
                    WorkingDirectory = File.Exists(target) ? Path.GetDirectoryName(target) ?? string.Empty : string.Empty,
                };
            }

            using Process? started = Process.Start(start);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("Could not start the target (" + ex.GetType().Name + ").");
            return false;
        }
    }

    /// <summary>True for explorer.exe itself, a full path to it, or a shortcut that points at it.</summary>
    private static bool IsExplorer(string target)
    {
        if (target.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string path = target;
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            ShortcutInfo? info = ShortcutReader.Read(path);
            if (info?.TargetPath is not string resolved)
            {
                return false;
            }

            path = resolved;
        }

        return Path.GetFileName(path).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);
    }

    internal static string ForAppId(string appUserModelId)
    {
        return AppsFolderPrefix + appUserModelId;
    }

    /// <summary>
    /// Starts a packaged app by its app ID through IApplicationActivationManager - the same
    /// call Explorer's taskbar makes, and the only one that works with no shell running.
    /// False when Windows refuses (the caller falls back to explorer.exe).
    /// </summary>
    private static bool ActivateStoreApp(string appUserModelId)
    {
        try
        {
            var manager = new IApplicationActivationManager();
            int hr = manager.ActivateApplication(appUserModelId, string.Empty, 0, out _);
            if (hr < 0)
            {
                Log.Warn("Store app activation was refused (0x" + hr.ToString("X8") + "): " + appUserModelId);
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("Store app activation is not available; falling back to explorer.exe.", ex);
            return false;
        }
    }

    [ComImport]
    [Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
    private class ApplicationActivationManager
    {
    }

    [ComImport]
    [Guid("2e941141-7f97-4756-ba1d-9decde894a3d")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [CoClass(typeof(ApplicationActivationManager))]
    private interface IApplicationActivationManager
    {
        [PreserveSig]
        int ActivateApplication(
            [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string arguments,
            uint options,
            out uint processId);

        [PreserveSig]
        int ActivateForFile(
            [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            IntPtr itemArray,
            [MarshalAs(UnmanagedType.LPWStr)] string verb,
            out uint processId);
    }
}
