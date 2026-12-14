using System;
using System.IO;

namespace Machitan.Core;

/// <summary>Where Machitan keeps its files: %AppData%\Machitan.</summary>
internal static class AppPaths
{
    internal static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Machitan");

    internal static string SettingsFile { get; } = Path.Combine(DataFolder, "settings.json");

    /// <summary>Apps pinned to the bar ("Pin to taskbar").</summary>
    internal static string PinsFile { get; } = Path.Combine(DataFolder, "pins.json");

    /// <summary>Apps pinned to Start's Pinned box ("Pin to Start").</summary>
    internal static string StartPinsFile { get; } = Path.Combine(DataFolder, "start-pins.json");

    /// <summary>Start's app folders (Windows 11's Start folders).</summary>
    internal static string StartFoldersFile { get; } = Path.Combine(DataFolder, "start-folders.json");

    /// <summary>All apps' folders, kept apart from the Pinned folders.</summary>
    internal static string AllAppsFoldersFile { get; } = Path.Combine(DataFolder, "all-apps-folders.json");

    /// <summary>Dynaland's file shelf: where the parked files and folders are (paths only).</summary>
    internal static string ShelfFile { get; } = Path.Combine(DataFolder, "shelf.json");

    /// <summary>The widgets added to the sidebar (and their own data, such as a note's text).</summary>
    internal static string WidgetsFile { get; } = Path.Combine(DataFolder, "widgets.json");

    /// <summary>The bar's bubbles (Start, the apps, app groups) and which apps sit where.</summary>
    internal static string BarLayoutFile { get; } = Path.Combine(DataFolder, "bar-layout.json");

    internal static string LogFile { get; } = Path.Combine(DataFolder, "diagnostics.log");

    internal static string OldLogFile { get; } = Path.Combine(DataFolder, "diagnostics.old.log");

    /// <summary>Holds Explorer's taskbar state from before Machitan changed it.</summary>
    internal static string TaskbarStateFile { get; } = Path.Combine(DataFolder, "explorer-taskbar.state");

    /// <summary>Icons the user put on Machitan's own desktop (desktop-icons.json).</summary>
    internal static string DesktopIconsFile { get; } = Path.Combine(DataFolder, "desktop-icons.json");

    /// <summary>Written while Machitan's own desktop replaced Explorer's shell: who must bring explorer.exe back.</summary>
    internal static string ExplorerReplacedFile { get; } = Path.Combine(DataFolder, "explorer-replaced.txt");

    internal static void EnsureDataFolder()
    {
        Directory.CreateDirectory(DataFolder);
    }
}
