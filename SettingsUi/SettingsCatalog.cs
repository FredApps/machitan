using System;
using System.Collections.Generic;
using Machitan.Start;

namespace Machitan.SettingsUi;

/// <summary>One individual Machitan setting, as search finds it: its page and its row's label.</summary>
/// <param name="PageKey">The SettingsPages key of the page the row is on.</param>
/// <param name="Label">The row's label, read fresh so it follows the language; also the anchor GoToPage scrolls to.</param>
/// <param name="Words">Other words that find it (English), besides its label.</param>
internal sealed record SettingEntry(string PageKey, Func<string> Label, string[] Words)
{
    /// <summary>The label and its page: what the Settings window's search box lists.</summary>
    public override string ToString() => Label() + " - " + (SettingsPages.Named(PageKey)?.Name ?? PageKey);
}

/// <summary>One Windows Settings page, as search finds it.</summary>
/// <param name="Name">Its name, read fresh so it follows the language where Machitan has the words.</param>
/// <param name="Uri">Its ms-settings address.</param>
/// <param name="Words">Other words that find it (English), besides its name.</param>
internal sealed record WindowsSettingEntry(Func<string> Name, string Uri, string[] Words)
{
    /// <summary>The name and where it lives: what the Settings window's search box lists.</summary>
    public override string ToString() => Name() + " - " + Strings.SearchActWindowsSettings;
}

/// <summary>
/// Every individual setting search can find: Machitan's own rows (one entry per row in
/// SettingsWindow's page builders; a new row needs an entry here or search will not find it)
/// and the Windows Settings pages both searches offer. The Settings window's search box and
/// Start's search (SearchActions) share these lists, so they cannot drift apart.
/// </summary>
internal static class SettingsCatalog
{
    /// <summary>Machitan's settings, page by page in the sidebar's order.</summary>
    internal static readonly SettingEntry[] Machitan =
    {
        // General
        new(SettingsPages.General, () => Strings.SetLanguage, new[] { "language" }),
        new(SettingsPages.General, () => Strings.SetTheme, new[] { "dark", "light" }),
        new(SettingsPages.General, () => Strings.SetAccentColour, new[] { "color", "accent" }),
        new(SettingsPages.General, () => Strings.SetAcrylic, new[] { "transparency", "blur", "glass" }),
        new(SettingsPages.General, () => Strings.SetOpacity, new[] { "transparency" }),
        new(SettingsPages.General, () => Strings.SetTurnOffAnimations, new[] { "animations", "motion" }),
        new(SettingsPages.General, () => Strings.SetRunAtStartup, new[] { "autostart", "boot", "login" }),
        new(SettingsPages.General, () => Strings.SetShowExperimental, new[] { "experimental" }),
        // Taskbar
        new(SettingsPages.Taskbar, () => Strings.SetCustomize, Array.Empty<string>()),
        new(SettingsPages.Taskbar, () => Strings.SetAppNames, new[] { "labels", "text" }),
        new(SettingsPages.Taskbar, () => Strings.SetAppNamesFocused, new[] { "labels", "text", "focused" }),
        new(SettingsPages.Taskbar, () => Strings.SetAppNamesTwoLines, new[] { "labels", "text", "two lines" }),
        new(SettingsPages.Taskbar, () => Strings.SetTrayOnBar, new[] { "tray", "system tray" }),
        new(SettingsPages.Taskbar, () => Strings.SetMode, Array.Empty<string>()),
        new(SettingsPages.Taskbar, () => Strings.SetSplit, Array.Empty<string>()),
        new(SettingsPages.Taskbar, () => Strings.SetPosition, Array.Empty<string>()),
        new(SettingsPages.Taskbar, () => Strings.SetDisplay, new[] { "monitor", "screen" }),
        new(SettingsPages.Taskbar, () => Strings.SetAlignment, Array.Empty<string>()),
        new(SettingsPages.Taskbar, () => Strings.SetAutoHide, new[] { "hide" }),
        new(SettingsPages.Taskbar, () => Strings.SetPeekDesktop, Array.Empty<string>()),
        new(SettingsPages.Taskbar, () => Strings.SetPreviewsAs, new[] { "thumbnails", "previews" }),
        new(SettingsPages.Taskbar, () => Strings.SetBarHeight, new[] { "height", "size" }),
        new(SettingsPages.Taskbar, () => Strings.SetIconSize, new[] { "icons" }),
        new(SettingsPages.Taskbar, () => Strings.SetSegmentGap, new[] { "gap", "spacing" }),
        new(SettingsPages.Taskbar, () => Strings.SetCorners, new[] { "radius", "rounded" }),
        new(SettingsPages.Taskbar, () => Strings.SetSearch, new[] { "search box" }),
        new(SettingsPages.Taskbar, () => Strings.SetPlace, new[] { "position" }),
        new(SettingsPages.Taskbar, () => Strings.SetSeconds, Array.Empty<string>()),
        new(SettingsPages.Taskbar, () => Strings.SetWheelReverse, new[] { "scroll", "mouse wheel" }),
        new(SettingsPages.Taskbar, () => Strings.SetWheelStep, new[] { "scroll", "mouse wheel" }),
        // Desktop
        new(SettingsPages.Desktop, () => Strings.DtReplaceExplorer, new[] { "explorer", "shell" }),
        new(SettingsPages.Desktop, () => Strings.DtWallpaperVideo, Array.Empty<string>()),
        new(SettingsPages.Desktop, () => Strings.DtWallpaperPerMonitor, Array.Empty<string>()),
        new(SettingsPages.Desktop, () => Strings.DtWallpaperFit, Array.Empty<string>()),
        new(SettingsPages.Desktop, () => Strings.DtWallpaper, new[] { "background" }),
        new(SettingsPages.Desktop, () => Strings.DtIconView, Array.Empty<string>()),
        new(SettingsPages.Desktop, () => Strings.DtIconsNote, Array.Empty<string>()),
        // Start
        new(SettingsPages.Start, () => Strings.SetMostUsed, new[] { "most used", "apps" }),
        new(SettingsPages.Start, () => Strings.SetProfileJoined, new[] { "avatar", "picture" }),
        new(SettingsPages.Start, () => Strings.SetProfileCircular, new[] { "circle", "round", "avatar", "picture" }),
        new(SettingsPages.Start, () => Strings.PowerLock, Array.Empty<string>()),
        new(SettingsPages.Start, () => Strings.PowerSleep, Array.Empty<string>()),
        new(SettingsPages.Start, () => Strings.PowerHibernate, Array.Empty<string>()),
        new(SettingsPages.Start, () => Strings.PowerShutDown, Array.Empty<string>()),
        new(SettingsPages.Start, () => Strings.PowerRestart, Array.Empty<string>()),
        new(SettingsPages.Start, () => Strings.PowerUpdateShutDown, Array.Empty<string>()),
        new(SettingsPages.Start, () => Strings.PowerUpdateRestart, Array.Empty<string>()),
        new(SettingsPages.Start, () => Strings.BarExit, Array.Empty<string>()),
        new(SettingsPages.Start, () => Strings.SetOwnPictures, new[] { "start button", "picture" }),
        new(SettingsPages.Start, () => Strings.SetPictureNormal, Array.Empty<string>()),
        new(SettingsPages.Start, () => Strings.SetPictureHovered, Array.Empty<string>()),
        new(SettingsPages.Start, () => Strings.SetPicturePressed, Array.Empty<string>()),
        // Widgets
        new(SettingsPages.Widgets, () => Strings.SetDisplay, new[] { "monitor", "screen" }),
        new(SettingsPages.Widgets, () => Strings.SetInfoLine, Array.Empty<string>()),
        new(SettingsPages.Widgets, () => Strings.SetCorner, new[] { "position" }),
        new(SettingsPages.Widgets, () => Strings.SetSize, Array.Empty<string>()),
        new(SettingsPages.Widgets, () => Strings.SetDate, Array.Empty<string>()),
        new(SettingsPages.Widgets, () => Strings.SetTime, Array.Empty<string>()),
        new(SettingsPages.Widgets, () => Strings.SetSeconds, Array.Empty<string>()),
        new(SettingsPages.Widgets, () => Strings.SetWeather, new[] { "weather" }),
        new(SettingsPages.Widgets, () => Strings.SetInfoLineOrder, new[] { "order", "arrange", "pill" }),
        new(SettingsPages.Widgets, () => Strings.SetInfoLineDividers, new[] { "divider", "separator", "pill" }),
        new(SettingsPages.Widgets, () => Strings.SetLocation, new[] { "weather" }),
        new(SettingsPages.Widgets, () => Strings.SetWeatherPlace, new[] { "weather", "city" }),
        new(SettingsPages.Widgets, () => Strings.SetStatusRing, new[] { "ring", "battery", "volume" }),
        new(SettingsPages.Widgets, () => Strings.SetLowBattery, new[] { "battery" }),
        new(SettingsPages.Widgets, () => Strings.SetTransparency, Array.Empty<string>()),
        new(SettingsPages.Widgets, () => Strings.SetManualTransparency, Array.Empty<string>()),
        // Board
        new(SettingsPages.Board, () => Strings.SetSidebar, new[] { "board", "sidebar" }),
        new(SettingsPages.Board, () => Strings.SetSidebarSide, Array.Empty<string>()),
        new(SettingsPages.Board, () => Strings.SetSidebarMode, Array.Empty<string>()),
        new(SettingsPages.Board, () => Strings.SetSidebarHeight, Array.Empty<string>()),
        new(SettingsPages.Board, () => Strings.SetSidebarEdge, Array.Empty<string>()),
        new(SettingsPages.Board, () => Strings.SetWidth, Array.Empty<string>()),
        new(SettingsPages.Board, () => Strings.SetSidebarShow, Array.Empty<string>()),
        // Dynaland
        new(SettingsPages.Dynaland, () => Strings.SetPageDynaland, Array.Empty<string>()),
        new(SettingsPages.Dynaland, () => Strings.SetPosition, Array.Empty<string>()),
        new(SettingsPages.Dynaland, () => Strings.SetDisplay, new[] { "monitor", "screen" }),
        new(SettingsPages.Dynaland, () => Strings.SetShape, Array.Empty<string>()),
        new(SettingsPages.Dynaland, () => Strings.SetNotchShape, Array.Empty<string>()),
        new(SettingsPages.Dynaland, () => Strings.SetTransparency, Array.Empty<string>()),
        new(SettingsPages.Dynaland, () => Strings.SetWidth, Array.Empty<string>()),
        new(SettingsPages.Dynaland, () => Strings.SetSize, Array.Empty<string>()),
        new(SettingsPages.Dynaland, () => Strings.SetPrivacyDots, new[] { "camera", "microphone", "privacy" }),
        new(SettingsPages.Dynaland, () => Strings.SetDynLevels, Array.Empty<string>()),
        new(SettingsPages.Dynaland, () => Strings.SetDynNotifications, new[] { "notifications" }),
        new(SettingsPages.Dynaland, () => Strings.SetDynCharging, Array.Empty<string>()),
        new(SettingsPages.Dynaland, () => Strings.SetDynClipboard, new[] { "clipboard" }),
        new(SettingsPages.Dynaland, () => Strings.SetDynLyrics, new[] { "lyrics" }),
        new(SettingsPages.Dynaland, () => Strings.SetLyricsExcluded, new[] { "lyrics" }),
        // Edge
        new(SettingsPages.Edge, () => Strings.SetKeepEdgeClear, new[] { "edge", "reserve" }),
        new(SettingsPages.Edge, () => Strings.SetCover, Array.Empty<string>()),
        new(SettingsPages.Edge, () => Strings.SetCoverColour, Array.Empty<string>()),
        new(SettingsPages.Edge, () => Strings.SetCoverOpacity, Array.Empty<string>()),
        // Shortcuts
        new(SettingsPages.Shortcuts, () => Strings.SetHotkeys, new[] { "shortcuts", "keyboard" }),
        new(SettingsPages.Shortcuts, () => Strings.SetAdminKeys, new[] { "administrator", "elevated", "shortcuts" }),
        // Privacy
        new(SettingsPages.Privacy, () => Strings.SetWeather, new[] { "weather" }),
        new(SettingsPages.Privacy, () => Strings.SetDynLyrics, new[] { "lyrics" }),
        new(SettingsPages.Privacy, () => Strings.SetRemoteNotificationPictures, Array.Empty<string>()),
        new(SettingsPages.Privacy, () => Strings.SetUpdates, new[] { "update", "version" }),
        new(SettingsPages.Privacy, () => Strings.WgRss, Array.Empty<string>()),
        new(SettingsPages.Privacy, () => Strings.SetStatusRing, new[] { "ring", "battery", "volume" }),
        new(SettingsPages.Privacy, () => Strings.SetShelf, Array.Empty<string>()),
        new(SettingsPages.Privacy, () => Strings.SetPageBoard, Array.Empty<string>()),
        new(SettingsPages.Privacy, () => Strings.SetDiagnosticsLog, new[] { "log" }),
        new(SettingsPages.Privacy, () => Strings.SetOpenFolder, new[] { "data folder" }),
        // About
        new(SettingsPages.About, () => Strings.SetShowSetup, new[] { "welcome", "first run" }),
        new(SettingsPages.About, () => Strings.SetFeedback, new[] { "feedback", "suggestion", "bug", "report" }),
        new(SettingsPages.About, () => Strings.SetUpdates, new[] { "update", "version" }),
        new(SettingsPages.About, () => Strings.SetCheckForUpdates, new[] { "update" }),
        new(SettingsPages.About, () => Strings.SetOfferPreReleases, new[] { "update", "beta" }),
        new(SettingsPages.About, () => Strings.SetUpdateVariant, new[] { "update" }),
        new(SettingsPages.About, () => Strings.SetSystemStats, Array.Empty<string>()),
        new(SettingsPages.About, () => Strings.SetFocusedAppName, Array.Empty<string>()),
        new(SettingsPages.About, () => Strings.SetRecentItems, Array.Empty<string>()),
    };

    /// <summary>The Windows Settings pages search offers, opened with their ms-settings addresses.</summary>
    internal static readonly WindowsSettingEntry[] Windows =
    {
        new(() => Plain(Strings.WinXSettings), "ms-settings:", new[] { "Windows Settings" }),
        new(() => Strings.SearchActDisplay, "ms-settings:display", new[] { "screen", "brightness", "resolution" }),
        new(() => Strings.SearchActSound, "ms-settings:sound", new[] { "volume", "audio", "speakers" }),
        new(() => Strings.SearchActBluetooth, "ms-settings:bluetooth", new[] { "devices" }),
        new(() => Strings.SearchActWifi, "ms-settings:network-wifi", new[] { "wifi", "wireless" }),
        new(() => Plain(Strings.WinXNetworkConnections), "ms-settings:network", new[] { "network", "internet" }),
        new(() => Strings.SearchActPersonalization, "ms-settings:personalization", new[] { "wallpaper", "background", "theme", "colors" }),
        new(() => Plain(Strings.WinXInstalledApps), "ms-settings:appsfeatures", new[] { "uninstall", "apps" }),
        new(() => Strings.SearchActDefaultApps, "ms-settings:defaultapps", Array.Empty<string>()),
        new(() => Strings.SearchActNotifications, "ms-settings:notifications", Array.Empty<string>()),
        new(() => Plain(Strings.WinXPowerOptions), "ms-settings:powersleep", new[] { "battery", "power", "sleep" }),
        new(() => Strings.SearchActStorage, "ms-settings:storagesense", new[] { "disk space" }),
        new(() => Strings.SearchActDateTime, "ms-settings:dateandtime", new[] { "time", "clock" }),
        new(() => Strings.SearchActWindowsUpdate, "ms-settings:windowsupdate", new[] { "update" }),
        new(() => Plain(Strings.WinXSystem), "ms-settings:about", new[] { "about" }),
        new(() => "Colors", "ms-settings:personalization-colors", new[] { "accent", "color", "theme" }),
        new(() => "Themes", "ms-settings:themes", new[] { "theme", "wallpaper" }),
        new(() => "Lock screen", "ms-settings:lockscreen", new[] { "lockscreen", "lock screen" }),
        new(() => "Taskbar", "ms-settings:taskbar", new[] { "taskbar" }),
        new(() => "Multitasking", "ms-settings:multitasking", new[] { "snap", "windows", "alt tab" }),
        new(() => "Clipboard", "ms-settings:clipboard", new[] { "clipboard", "history" }),
        new(() => "Game Bar", "ms-settings:gaming-gamebar", new[] { "game bar", "gaming", "xbox" }),
        new(() => "Privacy", "ms-settings:privacy", new[] { "privacy", "permissions" }),
        new(() => "Microphone privacy", "ms-settings:privacy-microphone", new[] { "microphone", "privacy", "permissions" }),
        new(() => "Camera privacy", "ms-settings:privacy-webcam", new[] { "camera", "webcam", "privacy", "permissions" }),
        new(() => "Location privacy", "ms-settings:privacy-location", new[] { "location", "privacy", "permissions" }),
        new(() => "Accounts", "ms-settings:accounts", new[] { "account", "user" }),
        new(() => "Sign-in options", "ms-settings:signinoptions", new[] { "pin", "password", "windows hello", "fingerprint", "face" }),
        new(() => "Recovery", "ms-settings:recovery", new[] { "reset", "recovery", "restore" }),
        new(() => "Troubleshoot", "ms-settings:troubleshoot", new[] { "troubleshooter", "fix" }),
        new(() => "Printers", "ms-settings:printers", new[] { "printer", "print" }),
        new(() => "Touchpad", "ms-settings:devices-touchpad", new[] { "touchpad", "trackpad", "gestures" }),
        new(() => "Mouse", "ms-settings:mousetouchpad", new[] { "mouse", "pointer", "cursor" }),
        new(() => "Typing", "ms-settings:typing", new[] { "keyboard", "typing", "autocorrect" }),
        new(() => "Accessibility", "ms-settings:easeofaccess", new[] { "accessibility", "ease of access", "magnifier", "narrator" }),
        new(() => "Fonts", "ms-settings:fonts", new[] { "font", "typeface" }),
        new(() => "Language and region", "ms-settings:regionlanguage", new[] { "language", "region", "locale" }),
        new(() => "Speech", "ms-settings:speech", new[] { "speech", "voice", "dictation" }),
        new(() => "Backup", "ms-settings:backup", new[] { "backup", "file history" }),
        new(() => "Activation", "ms-settings:activation", new[] { "activation", "license", "product key" }),
        new(() => "Ethernet", "ms-settings:network-ethernet", new[] { "ethernet", "wired", "network" }),
        new(() => "VPN", "ms-settings:network-vpn", new[] { "vpn", "network" }),
        new(() => "Mobile hotspot", "ms-settings:network-mobilehotspot", new[] { "hotspot", "tethering", "network" }),
        new(() => "Night light", "ms-settings:nightlight", new[] { "night light", "blue light", "eye" }),
        new(() => "Startup apps", "ms-settings:startupapps", new[] { "startup", "autostart", "boot" }),
    };

    /// <summary>
    /// Machitan's settings whose labels (or other words) fit <paramref name="query"/>, best fit
    /// first (SearchRank); equal fits keep the catalog's order. The experimental Desktop page's
    /// settings only show while experimental options are on.
    /// </summary>
    internal static List<(int Rank, SettingEntry Entry)> FindMachitan(string query, bool showExperimental = true)
    {
        var found = new List<(int Rank, SettingEntry Entry)>();
        string text = query.Trim();
        if (text.Length == 0)
        {
            return found;
        }

        var ranked = new List<(int Rank, int Index, SettingEntry Entry)>();
        SearchRank.Query rankQuery = SearchRank.Prepare(text);
        for (int i = 0; i < Machitan.Length; i++)
        {
            if (!showExperimental && Machitan[i].PageKey == SettingsPages.Desktop)
            {
                continue;
            }

            int rank = RankOf(Machitan[i].Label(), Machitan[i].Words, in rankQuery);
            if (rank != SearchRank.NoMatch)
            {
                ranked.Add((rank, i, Machitan[i]));
            }
        }

        ranked.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Index.CompareTo(b.Index));
        foreach ((int Rank, int Index, SettingEntry Entry) entry in ranked)
        {
            found.Add((entry.Rank, entry.Entry));
        }

        return found;
    }

    /// <summary>The Windows Settings pages whose names (or other words) fit <paramref name="query"/>, best fit first.</summary>
    internal static List<(int Rank, WindowsSettingEntry Entry)> FindWindows(string query)
    {
        var found = new List<(int Rank, WindowsSettingEntry Entry)>();
        string text = query.Trim();
        if (text.Length == 0)
        {
            return found;
        }

        var ranked = new List<(int Rank, int Index, WindowsSettingEntry Entry)>();
        SearchRank.Query rankQuery = SearchRank.Prepare(text);
        for (int i = 0; i < Windows.Length; i++)
        {
            int rank = RankOf(Windows[i].Name(), Windows[i].Words, in rankQuery);
            if (rank != SearchRank.NoMatch)
            {
                ranked.Add((rank, i, Windows[i]));
            }
        }

        ranked.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Index.CompareTo(b.Index));
        foreach ((int Rank, int Index, WindowsSettingEntry Entry) entry in ranked)
        {
            found.Add((entry.Rank, entry.Entry));
        }

        return found;
    }

    private static int RankOf(string name, string[] words, in SearchRank.Query query)
    {
        int best = SearchRank.Of(name, in query);
        foreach (string word in words)
        {
            best = Math.Min(best, SearchRank.Of(word, in query));
        }

        return best;
    }

    /// <summary>A Win+X label without its key mark ("Task &amp;Manager" reads "Task Manager").</summary>
    private static string Plain(string label)
    {
        return label.Replace("&&", "\u0001", StringComparison.Ordinal)
            .Replace("&", string.Empty, StringComparison.Ordinal)
            .Replace("\u0001", "&", StringComparison.Ordinal);
    }
}
