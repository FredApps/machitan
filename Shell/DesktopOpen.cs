using System;
using System.Diagnostics;
using Machitan.Core;
using Machitan.Shell;

namespace Machitan.Shell;

/// <summary>Opening a desktop icon's target, shared by the desktop and its folder windows.</summary>
internal static class DesktopOpen
{
    /// <summary>Opens what the icon points at: a "shell:" address through Explorer, anything else through the Launcher.</summary>
    internal static void Open(DesktopIcon icon)
    {
        try
        {
            if (icon.Target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
                start.ArgumentList.Add(icon.Target);
                using Process? opened = Process.Start(start);
                return;
            }

            Launcher.Start(icon.Target);
        }
        catch (Exception ex)
        {
            Log.Error("Desktop: an icon could not be opened (" + icon.Target + ").", ex);
        }
    }
}
