using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Machitan.Bar;
using Machitan.Config;
using Machitan.Core;
using Machitan.Custom;
using Machitan.Flyouts;
using Machitan.Interop;
using Machitan.SettingsUi;
using Machitan.Start;
using Machitan.Visuals;
using Machitan.Widgets;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Machitan.Shell;

/// <summary>Owns the shell's long-lived parts and starts and stops them in order.</summary>
internal sealed partial class ShellHost
{
    private BarWindow? _bar;
    private SettingsWindow? _settingsWindow;
    private KeyboardService? _keyboard;
    private SystemUiWatcher? _systemUi;
    private AppWatcher? _appWatcher;
    private CalendarFlyout? _calendar;
    private QuickSettingsFlyout? _quickSettings;
    private SwitcherWindow? _switcher;
    private PreviewWindow? _preview;
    private SearchResultsFlyout? _searchResults;
    private TrayBoxWindow? _trayBox;
    private WinXMenuWindow? _winX;
    private OobeWindow? _oobe;
    private InfoLineWindow? _infoLine;
    private DuoRingWindow? _duoRing;
    private SidebarWindow? _sidebar;
    private DesktopWidgets? _desktopWidgets;
    private DynalandWindow? _dynaland;
    private DispatcherQueueTimer? _fitTimer;
    private int _fitPasses;
    private WindowChangeWatch? _windowWatch;
    private bool _layingOut;
    private DispatcherQueue? _queue;
    private bool _shuttingDown;

    /// <summary>Energy saver as Windows last reported it (null until the first report).</summary>
    private bool? _energySaverOn;

    /// <summary>Acrylic was on when Energy saver turned it off, so it comes back with it off.</summary>
    private bool _acrylicBeforeEnergySaver;
    private bool _turningEnergySaverOff;
    private bool _acrylicUserOverride;

    /// <summary>Acrylic as the last settings change left it; only an off-to-on change asks Windows for Energy saver off.</summary>
    private bool _acrylicOnAtLastChange;

    /// <summary>Energy saver from the first startup report; null when that report never arrived.</summary>
    private bool? _startupEnergySaverOn;

    /// <summary>True when the Start menu was created while the startup Energy saver was on.</summary>
    private bool _startMenuCreatedWhileSaverOn;
    private bool _startMenuRecoveryDone;

    /// <summary>True when the bar was created while the startup Energy saver was on.</summary>
    private bool _barCreatedWhileSaverOn;
    private bool _barRecoveryDone;

    /// <summary>The language code the text is in now.</summary>
    private string _appliedLanguage = string.Empty;

    /// <summary>Create on the UI thread.</summary>
    internal ShellHost()
    {
        // After each volume key, Dynaland shows the level at once (not at its next reading).
        VolumeKeys = new VolumeKeys(() => _queue?.TryEnqueue(ShowVolumeOnDisplays));
        Tasks = new TaskService(DispatcherQueue.GetForCurrentThread());
        Tasks.ShortcutAppIds = program => Catalog.ShortcutAppIdsFor(program);
        Desktop.Tasks = Tasks;
        Accent = new AccentService(DispatcherQueue.GetForCurrentThread());
        Custom = new CustomMode(this);
        Tray = new TrayIconService(DispatcherQueue.GetForCurrentThread());
        Weather = new WeatherService(DispatcherQueue.GetForCurrentThread());
    }

    internal ScreenPlacementSpike? MonitorSpike { get; } = ScreenPlacementSpike.FromCommandLine();
    private readonly ScreenPlacementSpike.Target _barDisplay = new("bar", "primary");
    private readonly ScreenPlacementSpike.Target _dynalandDisplay = new("Dynaland", "primary");
    private readonly ScreenPlacementSpike.Target _indicatorDisplay = new("corner indicators", "primary");

    internal bool HasMonitorPlacement => MonitorSpike is not null
        || Settings.Current.BarDisplay.Length > 0 || Settings.Current.DynalandDisplay.Length > 0
        || Settings.Current.IndicatorDisplay.Length > 0;

    internal bool TryPlaceOnDisplay(nint hwnd, out User32.SpikeDisplay display, out double scale,
        bool bar = false, bool dynaland = false, string? fixedDisplay = null)
    {
        if (MonitorSpike is { } spike)
        {
            return (bar ? spike.Bar : dynaland ? spike.Dynaland : spike.Corners).TryPrepare(hwnd, out display, out scale);
        }

        ShellSettings settings = Settings.Current;
        ScreenPlacementSpike.Target target = bar ? _barDisplay : dynaland ? _dynalandDisplay : _indicatorDisplay;
        if (fixedDisplay is not null)
        {
            return target.TryPrepare(hwnd, out display, out scale, fixedDisplay, secondaryOnly: true);
        }

        string choice = bar ? settings.BarDisplay : dynaland ? settings.DynalandDisplay : settings.IndicatorDisplay;
        if (choice == ShellSettings.AllDisplays)
        {
            choice = "primary";
        }

        if (choice.Length == 0)
        {
            choice = (bar ? null : _bar?.PlacedDisplayName) ?? "primary";
        }

        return target.TryPrepare(hwnd, out display, out scale, choice);
    }

    /// <summary>The weather, for the info line and the Weather widgets together: runs while any of them wants it.</summary>
    internal WeatherService Weather { get; }

    /// <summary>Synced lyrics, for Dynaland and the Now playing widgets together (one search per song).</summary>
    internal LyricsService Lyrics { get; } = new();

    /// <summary>
    /// The tray icons, received straight from the apps (Batch 6): shown in Dynaland's general
    /// page, or in the bar's tray bubble. Runs while either is on (once started, until Machitan stops).
    /// </summary>
    internal TrayIconService Tray { get; }

    private void OnEnergySaverChanged(bool on)
    {
        _energySaverOn = on;
        if (_shuttingDown)
        {
            return;
        }

        if (!on && _acrylicUserOverride)
        {
            // Status broadcasts flap off/on within seconds; only a settled
            // off ends the user's override.
            var clear = _queue?.CreateTimer();
            if (clear is not null)
            {
                clear.Interval = TimeSpan.FromSeconds(15);
                clear.IsRepeating = false;
                clear.Tick += (_, _) =>
                {
                    clear.Stop();
                    if (_energySaverOn != true)
                    {
                        _acrylicUserOverride = false;
                    }
                };
                clear.Start();
            }
        }

        if (on && Settings.Current.EnableAcrylic && !_acrylicUserOverride)
        {
            _acrylicBeforeEnergySaver = true;
            Settings.Update(s =>
            {
                s.EnableAcrylic = false;
                s.AcrylicRestorePending = true;
            }, "Energy saver");
            Log.Info("Energy saver is on: acrylic turned off.");
        }
        else if (!on && (_acrylicBeforeEnergySaver || Settings.Current.AcrylicRestorePending || Settings.Current.EnableAcrylic))
        {
            // Acrylic controllers made in the moment transparency returns render
            // black fallback and never refresh, so wait for Windows to settle,
            // then restore (or cycle, if acrylic was already on) so every fill
            // is remade against working transparency.
            bool restore = _acrylicBeforeEnergySaver || Settings.Current.AcrylicRestorePending;
            _acrylicBeforeEnergySaver = false;
            var timer = _queue?.CreateTimer();
            if (timer is null)
            {
                return;
            }

            timer.Interval = TimeSpan.FromMilliseconds(1500);
            timer.IsRepeating = false;
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (_shuttingDown || _energySaverOn == true)
                {
                    if (_startupEnergySaverOn == true && _startMenuCreatedWhileSaverOn && !_startMenuRecoveryDone)
                    {
                        Log.Info(_shuttingDown
                            ? "Acrylic recovery: Start window skipped: Machitan is shutting down."
                            : "Acrylic recovery: Start window skipped: Energy saver turned back on.");
                    }

                    if (_startupEnergySaverOn == true && _barCreatedWhileSaverOn && !_barRecoveryDone)
                    {
                        Log.Info(_shuttingDown
                            ? "Acrylic recovery: Bar window skipped: Machitan is shutting down."
                            : "Acrylic recovery: Bar window skipped: Energy saver turned back on.");
                    }

                    return;
                }

                // Turned off by the user while this waited: leave it off.
                if (!Settings.Current.EnableAcrylic && !Settings.Current.AcrylicRestorePending)
                {
                    return;
                }

                if (!restore && Settings.Current.EnableAcrylic)
                {
                    Settings.Update(s => s.EnableAcrylic = false, "Energy saver");
                }

                Settings.Update(s =>
                {
                    s.EnableAcrylic = true;
                    s.AcrylicRestorePending = false;
                }, "Energy saver");
                Log.Info("Energy saver is off: acrylic turned back on.");

                // Controllers alive from before (made while transparency was off) are
                // stuck in Fallback (black); have them recheck against the returning policy.
                PersistentAcrylicBackdrop.NotifyPolicyReturned();

                RecoverStartMenuAfterEnergySaver();
                RecoverBarWindowsAfterEnergySaver();

                // The bar's fills were made at startup, before transparency
                // returned; remake them once things have settled.
                var rebuild = _queue?.CreateTimer();
                if (rebuild is not null)
                {
                    rebuild.Interval = TimeSpan.FromMilliseconds(2500);
                    rebuild.IsRepeating = false;
                    rebuild.Tick += (_, _) =>
                    {
                        rebuild.Stop();
                        if (!_shuttingDown && Settings.Current.EnableAcrylic)
                        {
                            // Recreate the controllers alive from before the rebuild,
                            // then remake the fills (fresh controllers of their own).
                            PersistentAcrylicBackdrop.NotifyPolicyReturned();
                            _bar?.RebuildFills();
                            foreach (DisplayCopy copy in _displayCopies.Values)
                            {
                                copy.Bar?.RebuildFills();
                            }
                        }
                    };
                    rebuild.Start();
                }

                // Windows' transparency return can lag the saver-off broadcast by
                // seconds (measured branch: controllers report Active at once while
                // still rendering black). One late recreation pass, once the policy
                // has surely returned, heals brushes made in the lag window.
                var late = _queue?.CreateTimer();
                if (late is not null)
                {
                    late.Interval = TimeSpan.FromSeconds(12);
                    late.IsRepeating = false;
                    late.Tick += (_, _) =>
                    {
                        late.Stop();
                        if (!_shuttingDown && Settings.Current.EnableAcrylic)
                        {
                            PersistentAcrylicBackdrop.NotifyPolicyReturned();
                        }
                    };
                    late.Start();
                }
            };
            timer.Start();
        }
    }

    private void OnAcrylicSettingChanged()
    {
        // Only a change that turns acrylic on asks Windows to turn Energy saver off. A save that
        // leaves acrylic on (the opacity slider, say) does not, so it cannot send the request again.
        bool turnedOn = Settings.Current.EnableAcrylic && !_acrylicOnAtLastChange;
        _acrylicOnAtLastChange = Settings.Current.EnableAcrylic;

        if (Settings.Current.EnableAcrylic && Settings.Current.AcrylicRestorePending && _energySaverOn != true)
        {
            Settings.Update(s => s.AcrylicRestorePending = false, "Energy saver");
        }

        if (!turnedOn || _energySaverOn != true || _turningEnergySaverOff || _shuttingDown)
        {
            return;
        }

        // The user turned acrylic on while Energy saver is on: the other way round.
        // Their choice wins until Energy saver next turns off, whatever the
        // status broadcasts say in between.
        _acrylicUserOverride = true;
        _acrylicBeforeEnergySaver = false;
        _turningEnergySaverOff = true;
        _ = Task.Run(() => EnergySaverSpike.Set(false)).ContinueWith(task =>
        {
            _queue?.TryEnqueue(() =>
            {
                _turningEnergySaverOff = false;
                if ((!task.IsCompletedSuccessfully || !task.Result) && _energySaverOn == true && Settings.Current.EnableAcrylic)
                {
                    // Windows kept Energy saver on. The user's acrylic choice stands
                    // anyway: flipping it back off read as acrylic staying black.
                    Log.Warn("Energy saver stayed on; acrylic left on as chosen.");
                }
            });
        }, TaskScheduler.Default);
    }

    /// <summary>
    /// Replaces the Start menu window once when acrylic returns after a startup with
    /// Energy saver on: a window made under Energy saver keeps drawing black fills
    /// after transparency returns, so only a fresh window is usable.
    /// </summary>
    private void RecoverStartMenuAfterEnergySaver()
    {
        if (_startupEnergySaverOn is null)
        {
            Log.Info("Acrylic recovery: Start window skipped: startup Energy saver state is unknown.");
            return;
        }

        if (_startupEnergySaverOn != true)
        {
            Log.Info("Acrylic recovery: Start window skipped: Machitan did not start with Energy saver on.");
            return;
        }

        if (_shuttingDown)
        {
            Log.Info("Acrylic recovery: Start window skipped: Machitan is shutting down.");
            return;
        }

        if (_energySaverOn != false)
        {
            Log.Info("Acrylic recovery: Start window skipped: Energy saver is not off.");
            return;
        }

        if (!Settings.Current.EnableAcrylic)
        {
            Log.Info("Acrylic recovery: Start window skipped: acrylic is off.");
            return;
        }

        if (_startMenuRecoveryDone)
        {
            Log.Info("Acrylic recovery: Start window skipped: already replaced this session.");
            return;
        }

        if (StartMenu is not StartMenuWindow old)
        {
            Log.Info("Acrylic recovery: Start window skipped: Start menu is not available.");
            return;
        }

        if (!_startMenuCreatedWhileSaverOn)
        {
            Log.Info("Acrylic recovery: Start window skipped: Start menu was created after Energy saver turned off.");
            return;
        }

        nint oldHwnd = WinRT.Interop.WindowNative.GetWindowHandle(old);
        StartMenuWindow replacement;
        try
        {
            replacement = new StartMenuWindow(this);
        }
        catch (Exception ex)
        {
            Log.Warn($"Acrylic recovery: Start window replacement failed (role=Start, old HWND {oldHwnd}, new HWND 0); keeping the old window.", ex);
            return;
        }

        nint newHwnd = WinRT.Interop.WindowNative.GetWindowHandle(replacement);
        StartMenu = replacement;
        _startMenuRecoveryDone = true;
        Log.Info($"Acrylic recovery: Start window replaced, HWND {oldHwnd} -> {newHwnd}.");
        try
        {
            old.Retire();
        }
        catch (Exception ex)
        {
            Log.Warn($"Acrylic recovery: old Start window (role=Start, HWND {oldHwnd}) did not close cleanly after replacement.", ex);
        }
    }

    /// <summary>
    /// Replaces the bar window(s) created while startup Energy saver was on once acrylic
    /// returns: remaking fills inside the old window still leaves it drawing black, so a
    /// fresh window is made. Fixed-display bar copies are replaced too.
    /// </summary>
    private void RecoverBarWindowsAfterEnergySaver()
    {
        if (_startupEnergySaverOn is null)
        {
            Log.Info("Acrylic recovery: Bar window skipped: startup Energy saver state is unknown.");
            return;
        }

        if (_startupEnergySaverOn != true)
        {
            Log.Info("Acrylic recovery: Bar window skipped: Machitan did not start with Energy saver on.");
            return;
        }

        if (_shuttingDown)
        {
            Log.Info("Acrylic recovery: Bar window skipped: Machitan is shutting down.");
            return;
        }

        if (_energySaverOn != false)
        {
            Log.Info("Acrylic recovery: Bar window skipped: Energy saver is not off.");
            return;
        }

        if (!Settings.Current.EnableAcrylic)
        {
            Log.Info("Acrylic recovery: Bar window skipped: acrylic is off.");
            return;
        }

        if (_barRecoveryDone)
        {
            Log.Info("Acrylic recovery: Bar window skipped: already replaced this session.");
            return;
        }

        if (_bar is not BarWindow old || old.IsClosing)
        {
            Log.Info("Acrylic recovery: Bar window skipped: bar window is not available.");
            return;
        }

        if (!_barCreatedWhileSaverOn)
        {
            Log.Info("Acrylic recovery: Bar window skipped: Bar window was created after Energy saver turned off.");
            return;
        }

        if (ReplaceBarWindow(old, null, null, bar =>
            {
                _bar = bar;
                _barCreatedWhileSaverOn = false;
            }) is null)
        {
            // The old bar is already gone when the new one fails to start. With no bar, shut
            // down so Explorer's taskbar comes back (as for a bar closed from outside).
            if (_bar is null)
            {
                Log.Error("Acrylic recovery: no bar is left; shutting Machitan down.");
                Shutdown();
            }

            return;
        }

        _barRecoveryDone = true;

        foreach (KeyValuePair<string, DisplayCopy> pair in _displayCopies)
        {
            DisplayCopy copy = pair.Value;
            if (copy.Bar is not BarWindow oldCopy || oldCopy.IsClosing || !copy.BarCreatedWhileSaverOn)
            {
                continue;
            }

            if (ReplaceBarWindow(oldCopy, pair.Key, pair.Key, bar =>
                {
                    copy.Bar = bar;
                    copy.BarCreatedWhileSaverOn = false;
                }) is null && copy.Bar is null)
            {
                QueueDisplayCopies();
            }
        }
    }

    /// <summary>Builds a fresh bar window, retires the old one, and starts the replacement.</summary>
    private BarWindow? ReplaceBarWindow(BarWindow old, string? fixedDisplay, string? display, Action<BarWindow?> publish)
    {
        nint oldHwnd = old.Handle;
        BarWindow replacement;
        try
        {
            replacement = fixedDisplay is null ? new BarWindow(this) : new BarWindow(this, fixedDisplay);
        }
        catch (Exception ex)
        {
            Log.Warn($"Acrylic recovery: Bar window replacement failed ({BarRole(display)}, old HWND {oldHwnd}, new HWND 0); keeping the old window.", ex);
            return null;
        }

        nint newHwnd = replacement.Handle;
        ForgetPopupBar(old);
        try
        {
            old.Retire();
        }
        catch (Exception ex)
        {
            Log.Warn($"Acrylic recovery: old Bar window ({BarRole(display)}, HWND {oldHwnd}) did not close cleanly before replacement.", ex);
        }

        publish(replacement);
        try
        {
            replacement.Start();
        }
        catch (Exception ex)
        {
            Log.Warn($"Acrylic recovery: Bar window replacement failed ({BarRole(display)}, old HWND {oldHwnd}, new HWND {newHwnd}); the new window could not be started.", ex);
            publish(null);
            try
            {
                replacement.PrepareForExit();
            }
            catch (Exception cleanupEx)
            {
                Log.Warn($"Acrylic recovery: failed Bar window ({BarRole(display)}, HWND {newHwnd}) did not close cleanly.", cleanupEx);
            }

            return null;
        }

        Log.Info($"Acrylic recovery: Bar window replaced{(display is null ? string.Empty : " (display=" + display + ")")}, HWND {oldHwnd} -> {newHwnd}.");
        return replacement;
    }

    private static string BarRole(string? display) => display is null ? "role=Bar" : $"role=Bar, display={display}";

    /// <summary>Win/Start toggle through the current Start menu, null when Machitan's Start is off.</summary>
    private Action? StartToggleAction()
    {
        if (StartMenu is null)
        {
            return null;
        }

        return () => StartMenu?.ToggleFromKeyboard();
    }

    /// <summary>Starts the tray receiver when Dynaland or the bar's tray bubble needs it.</summary>
    private void StartTrayWhenWanted()
    {
        ShellSettings s = Settings.Current;
        if (!_shuttingDown && (s.EnableDynaland || s.TrayOnBar || (s.ReplaceExplorer && s.ShowExperimental)))
        {
            Tray.Start();
        }
    }

    /// <summary>Replace Explorer is active only when both the experimental switch and the desktop switch are on.</summary>
    internal bool ReplaceExplorerActive => Settings.Current.ReplaceExplorer && Settings.Current.ShowExperimental;

    /// <summary>Custom mode (Batch 7): picking, removing and choosing variants of the bar's elements.</summary>
    internal CustomMode Custom { get; }

    /// <summary>
    /// The apps in the order the bar shows them, from the left: the shown bubbles in their order,
    /// each bubble's apps in its order (what dragging changes). Win+1..9 count these; built
    /// fresh from the pins and running apps each time.
    /// </summary>
    internal List<DockItem> BarOrderedApps()
    {
        List<DockItem> items = DockModel.Build(Pins.Pins, Tasks.Groups);
        Dictionary<string, List<DockItem>> arranged = BarLayout.Arrange(items);
        IReadOnlyList<string> order = _bar is BarWindow bar && bar.ShownBubbleIds.Count > 0 ? bar.ShownBubbleIds : BarLayout.Order;
        bool split = Settings.Current.TaskbarSplit != TaskbarSplit.Off;
        var ordered = new List<DockItem>(items.Count);
        foreach (string id in order)
        {
            if (!arranged.TryGetValue(id, out List<DockItem>? list))
            {
                continue;
            }

            if (split)
            {
                // A split bar: each bubble's pinned row first, then the open apps not pinned.
                ordered.AddRange(list.FindAll(item => item.IsPinned));
                ordered.AddRange(list.FindAll(item => !item.IsPinned));
            }
            else
            {
                ordered.AddRange(list);
            }
        }

        return ordered;
    }

    /// <summary>
    /// Follows apps being installed, removed or updated: the app list (Start's All apps, search)
    /// is built again at once.
    /// </summary>
    private void StartAppWatcher(DispatcherQueue queue)
    {
        try
        {
            _appWatcher = new AppWatcher(queue);
            _appWatcher.Changed += () =>
            {
                if (_shuttingDown)
                {
                    return;
                }

                Log.Info("App watcher: apps were installed, removed or updated; the app list is built again.");
                if (StartMenu is StartMenuWindow menu)
                {
                    Catalog.RefreshNow(menu.ListIconPixels, menu.IsDark);
                }
                else
                {
                    // Machitan's Start is off: the bar's search builds the list when it next opens.
                    Catalog.MarkStale();
                }
            };
            _appWatcher.Start();
        }
        catch (Exception ex)
        {
            _appWatcher = null;
            Log.Error("New apps cannot be followed this run; the app list is built again when Start opens.", ex);
        }
    }

    /// <summary>How many bubbles the bar shows now (custom mode keeps at least one).</summary>
    internal int ShownBubbleCount => _bar?.ShownBubbleCount ?? 0;

    /// <summary>The title of what plays now, as Dynaland shows it, or null.</summary>
    internal string? NowPlayingTitle => _dynaland?.NowPlayingTitle;

    /// <summary>Where a custom-mode piece is on screen (physical pixels), or null when it is not shown.</summary>
    internal RECT? ElementRect(CustomTarget target)
    {
        return target.Piece switch
        {
            CustomPiece.Start => _bar?.BubbleScreenRect(BarLayoutStore.StartId),
            CustomPiece.Apps => _bar?.BubbleScreenRect(BarLayoutStore.AppsId),
            CustomPiece.Group => target.GroupId is string id ? _bar?.BubbleScreenRect(id) : null,
            CustomPiece.Tray => _bar?.BubbleScreenRect(BarLayoutStore.TrayId),
            CustomPiece.Dynaland => _dynaland?.BadgeRect,
            CustomPiece.InfoLine => _infoLine?.ShapeScreenRect(),
            CustomPiece.DuoRing => _duoRing?.ShapeScreenRect(),
            _ => null,
        };
    }

    internal SettingsStore Settings { get; } = new();

    /// <summary>Apps pinned to the bar ("Pin to taskbar").</summary>
    internal PinStore Pins { get; } = new(AppPaths.PinsFile, "Pins");

    /// <summary>Apps pinned to Start's Pinned box ("Pin to Start"), in categories; first a copy of the bar's list.</summary>
    internal PinStore StartPins { get; } = new(AppPaths.StartPinsFile, "Start pins", AppPaths.PinsFile, grouped: true);

    /// <summary>Start's app folders (Windows 11's Start folders).</summary>
    internal StartFolderStore StartFolders { get; } = new(AppPaths.StartFoldersFile);

    /// <summary>All apps' folders, kept apart from the Pinned folders.</summary>
    internal AllAppsFolderStore AllAppsFolders { get; } = new(AppPaths.AllAppsFoldersFile);

    /// <summary>How often each app was opened from Start, for its Most used list (only while that is on).</summary>
    internal AppUsage Usage { get; } = new();

    /// <summary>In-app update from Machitan's GitHub releases (Settings > About, and Start's update button).</summary>
    internal UpdateService Updates { get; } = new();

    /// <summary>Dynaland's file shelf: files and folders parked by dropping them on Dynaland (paths only).</summary>
    internal ShelfStore Shelf { get; } = new(AppPaths.ShelfFile);

    /// <summary>The widgets added to the sidebar (widgets.json).</summary>
    internal WidgetStore WidgetItems { get; } = new(AppPaths.WidgetsFile);

    /// <summary>The icons on Machitan's own desktop (Settings > Desktop > Replace Explorer).</summary>
    internal DesktopIconStore DesktopIcons { get; } = new(AppPaths.DesktopIconsFile);

    /// <summary>Machitan's own desktop windows; made in Start once the queue exists.</summary>
    internal OwnDesktop? OwnDesktop { get; private set; }

    /// <summary>Volume up, down and mute handled by Machitan while Dynaland is on screen (Settings > Dynaland).</summary>
    internal VolumeKeys VolumeKeys { get; }


    /// <summary>The bar's bubbles and which apps sit where.</summary>
    internal BarLayoutStore BarLayout { get; } = new();

    internal TaskService Tasks { get; }

    internal IconService Icons { get; } = new();

    internal DesktopToggle Desktop { get; } = new();

    /// <summary>Machitan's accent colour: Windows' accent colour (Automatic), or a colour the user picks (Custom).</summary>
    internal AccentService Accent { get; }

    internal AppCatalog Catalog { get; } = new();

    /// <summary>Machitan's Start menu, or null when it could not be created (Start then hands over to Windows').</summary>
    internal StartMenuWindow? StartMenu { get; private set; }

    /// <summary>True while a real full-screen app (a game, a video) is in front; the bar and the corner widgets step aside.</summary>
    internal bool FullScreenAppInFront { get; private set; }

    /// <summary>Raised on the UI thread when <see cref="FullScreenAppInFront"/> changes.</summary>
    internal event Action? FullScreenChanged;

    /// <summary>The "System status" text in Settings: the Windows key hook and each shortcut, as they really are.</summary>
    internal string SystemStatus =>
        _keyboard?.Describe() ?? Strings.KbNotStarted;

    /// <summary>Opens the Settings window, or brings it forward when it is already open.</summary>
    internal void OpenSettings()
    {
        OpenSettingsAt(null);
    }

    /// <summary>Opens the Settings window at one of its pages (a SettingsPages key), from the top.</summary>
    internal void OpenSettings(string page)
    {
        OpenSettingsAt(page);
    }

    /// <summary>Opens the Settings window at one page, scrolled to the row with this label.</summary>
    internal void OpenSettings(string page, string anchorLabel)
    {
        OpenSettingsAt(page, anchorLabel);
    }

    private void OpenSettingsAt(string? page, string? anchorLabel = null)
    {
        if (_shuttingDown)
        {
            return;
        }

        try
        {
            if (_settingsWindow is null)
            {
                _settingsWindow = new SettingsWindow(this);
                _settingsWindow.Closed += (_, _) =>
                {
                    _settingsWindow = null;
                    Log.Info("Settings window closed.");
                };
                Log.Info("Settings window opened.");
            }
            else
            {
                _settingsWindow.RefreshStatus();
                Log.Info("Settings window was already open; brought to the front.");
            }

            if (page is not null)
            {
                _settingsWindow.GoToPage(page, anchorLabel);
                Log.Info("Settings window: page " + page + ".");
            }

            _settingsWindow.Activate();
        }
        catch (Exception ex)
        {
            Log.Error("The Settings window could not be opened.", ex);
        }
    }

    /// <summary>Win+N: the calendar flyout. Made on first use.</summary>
    internal void ToggleCalendar()
    {
        ToggleCalendarFrom(null);
    }

    /// <summary>
    /// The calendar flyout, opened or closed by a click on the info line, or by Win+N when null.
    /// </summary>
    /// <summary>The calendar from the bar's clock segment (info line moved into the bar).</summary>
    internal void ToggleCalendarFromBar(BarWindow bar)
    {
        ToggleCalendarCore(null, bar);
    }

    internal void ToggleCalendarFrom(InfoLineWindow? source)
    {
        ToggleCalendarCore(source, null);
    }

    private void ToggleCalendarCore(InfoLineWindow? source, BarWindow? bar)
    {
        if (_shuttingDown)
        {
            return;
        }

        try
        {
            _calendar ??= new CalendarFlyout(this);
            if (!_calendar.IsOpen)
            {
                if (source?.ShapeScreenRect() is RECT clicked && _calendar.TakeClosingClick(clicked))
                {
                    // The press took the focus first, which closed the calendar: this click means "close".
                    return;
                }

                CloseOtherPopups(_calendar);
                UsePopupBar(bar);
                _calendar.Anchor = bar is null ? source ?? _infoLine : null;
            }

            _calendar.Toggle();
        }
        catch (Exception ex)
        {
            Log.Error("The calendar could not be opened.", ex);
        }
    }

    /// <summary>Win+A: the quick settings flyout. Made on first use.</summary>
    internal void ToggleQuickSettings()
    {
        if (_shuttingDown)
        {
            return;
        }

        try
        {
            _quickSettings ??= new QuickSettingsFlyout(this);
            if (!_quickSettings.IsOpen)
            {
                CloseOtherPopups(_quickSettings);
                UsePopupBar(null);
            }

            _quickSettings.Toggle();
        }
        catch (Exception ex)
        {
            Log.Error("Quick settings could not be opened.", ex);
        }
    }

    /// <summary>Win+Tab and Win+`: the window switcher. Made on first use.</summary>
    internal void ShowSwitcher()
    {
        if (_shuttingDown)
        {
            return;
        }

        try
        {
            _switcher ??= new SwitcherWindow(this);
            if (!_switcher.IsOpen)
            {
                CloseOtherPopups(_switcher);
            }

            _switcher.ShowOrAdvance();
        }
        catch (Exception ex)
        {
            Log.Error("The switcher could not be opened.", ex);
        }
    }

    /// <summary>Win+X: Machitan's Win+X menu above the Start button. Made on first use.</summary>
    internal void ToggleWinXMenu()
    {
        if (_shuttingDown)
        {
            return;
        }

        try
        {
            _winX ??= new WinXMenuWindow(this);
            if (!_winX.IsOpen)
            {
                CloseOtherPopups(_winX);
            }

            _winX.Toggle();
        }
        catch (Exception ex)
        {
            Log.Error("The Win+X menu could not be opened.", ex);
        }
    }

    /// <summary>The bar's window (0 before it exists).</summary>
    internal nint BarHandle => _bar?.Handle ?? 0;

    /// <summary>True while a window preview shows above the bar (the bar then stays up).</summary>
    internal bool PreviewShownOn(BarWindow bar) => _preview is { IsOpen: true } preview && ReferenceEquals(preview.AnchorBar, bar);

    /// <summary>The results of the bar's search box; made when first needed.</summary>
    internal SearchResultsFlyout SearchResults => _searchResults ??= new SearchResultsFlyout(this);

    /// <summary>Closes the bar search's results, if they are open.</summary>
    internal void HideSearchResults()
    {
        _searchResults?.HideFlyout();
    }

    /// <summary>The pointer rests on a dock button; <paramref name="button"/> is its place on screen (physical pixels).</summary>
    internal void HoverDockItem(BarWindow bar, DockItem item, RECT button)
    {
        if (_shuttingDown)
        {
            return;
        }

        try
        {
            if (item.Group is null || item.Group.Windows.Count == 0)
            {
                // Not running: no preview to make; an open one goes.
                _preview?.HoverStart(bar, item, button);
                return;
            }

            _preview ??= new PreviewWindow(this);
            _preview.HoverStart(bar, item, button);
        }
        catch (Exception ex)
        {
            Log.Error("The window preview could not be shown.", ex);
        }
    }

    /// <summary>The pointer left a dock button.</summary>
    internal void EndDockHover()
    {
        _preview?.HoverEnd();
    }

    /// <summary>Closes the window preview at once (a click on the dock, the bar sliding away).</summary>
    internal void HidePreview()
    {
        _preview?.HideFlyout();
    }

    /// <summary>One pop-up at a time: Start and the other flyouts close.</summary>
    /// <summary>Closes Start and every flyout except <paramref name="keep"/>.</summary>
    internal void CloseOtherPopups(FlyoutWindow keep)
    {
        StartMenu?.HideMenu();
        foreach (FlyoutWindow? flyout in new FlyoutWindow?[] { _calendar, _quickSettings, _switcher, _preview, _searchResults, _trayBox, _winX })
        {
            if (flyout is not null && !ReferenceEquals(flyout, keep))
            {
                flyout.HideFlyout();
            }
        }
    }

    /// <summary>True when the shortcuts-in-admin-apps option is on for this copy of Machitan.exe.</summary>
    internal bool AdminAppShortcutsOn
    {
        get
        {
            ShellSettings s = Settings.Current;
            return s.AdminAppShortcuts && string.Equals(s.AdminAppShortcutsFor, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>At start: the admin-keys helper, when its option is on for this copy.</summary>
    private void StartAdminKeysIfOn()
    {
        ShellSettings s = Settings.Current;
        if (!s.AdminAppShortcuts || _keyboard is null)
        {
            return;
        }

        if (!AdminAppShortcutsOn)
        {
            Log.Warn("Admin keys: the option was turned on for another copy of Machitan (" + s.AdminAppShortcutsFor + "); turn it on again in Settings > Shortcuts for this one.");
            return;
        }

        try
        {
            AdminKeys.Start(_keyboard, StartToggleAction());
        }
        catch (Exception ex)
        {
            Log.Error("Admin keys: the helper could not be started.", ex);
        }
    }

    /// <summary>
    /// Settings > Shortcuts: turns the shortcuts-in-admin-apps option on or off. The
    /// installed copy starts its helper through the task the installer made, asking once
    /// only if that task is missing or unsafe; a dev or portable copy asks for this
    /// session. Turning it off ends the helper and leaves an installed task dormant.
    /// True when it took: a declined prompt leaves the option off.
    /// </summary>
    internal async System.Threading.Tasks.Task<bool> SetAdminAppShortcutsAsync(bool on)
    {
        if (on)
        {
            if (_keyboard is null)
            {
                return false;
            }

            // The host window first, so the helper finds the shell as soon as it starts.
            AdminKeys? keys;
            try
            {
                keys = AdminKeys.Start(_keyboard, StartToggleAction(), launchHelper: false);
            }
            catch (Exception ex)
            {
                Log.Error("Admin keys: the helper could not be started.", ex);
                return false;
            }

            if (keys is null || !await AdminKeys.LaunchHelperAsync())
            {
                keys?.Dispose();
                return false; // Answered no: the option stays off.
            }

            string exe = Environment.ProcessPath ?? string.Empty;
            Settings.Update(s =>
            {
                s.AdminAppShortcuts = true;
                s.AdminAppShortcutsFor = exe;
                s.AdminAppShortcutsChosen = true;
            });
            return true;
        }

        Settings.Update(s =>
        {
            s.AdminAppShortcuts = false;
            s.AdminAppShortcutsFor = string.Empty;
            s.AdminAppShortcutsChosen = true;
        });
        AdminKeys.Current?.Dispose();
        return true;
    }

    /// <summary>The status ring's shape on screen (physical pixels), or null while it is not shown.</summary>
    internal RECT? StatusRingRect() => _duoRing?.ShapeScreenRect();
    internal nint StatusRingHandle => _duoRing?.Handle ?? 0;

    /// <summary>The bar's ^ button: opens or closes the tray box by it (its place on screen, physical pixels).</summary>
    internal void ToggleTrayBox(RECT anchor)
    {
        if (_shuttingDown)
        {
            return;
        }

        try
        {
            _trayBox ??= new TrayBoxWindow(this);
            if (!_trayBox.IsOpen)
            {
                if (_trayBox.TakeClosingClick(anchor))
                {
                    // Pressing ^ took the focus first, which closed the box: this click means "close".
                    return;
                }

                CloseOtherPopups(_trayBox);
            }

            _trayBox.Toggle(anchor);
        }
        catch (Exception ex)
        {
            Log.Error("The tray box could not be opened.", ex);
        }
    }

    /// <summary>An icon dragged out of the tray box: the bar's drag takes it over.</summary>
    internal void StartTrayDragFromBox(TrayIcon icon)
    {
        if (!_shuttingDown)
        {
            (_popupBar ?? _bar)?.BeginTrayDragFromBox(icon);
        }
    }

    /// <summary>The bar tells the shell when a full-screen app comes to the front or leaves.</summary>
    internal void NoteFullScreen(bool fullScreen)
    {
        if (fullScreen == FullScreenAppInFront)
        {
            return;
        }

        FullScreenAppInFront = fullScreen;
        FullScreenChanged?.Invoke();
        UpdateCovers();
    }

    /// <summary>
    /// The widgets in one corner stand side by side, the info line nearest the corner (or the
    /// bar), then the ring. This is the room (DIP) the ones before <paramref name="widget"/>
    /// take, each with the gap after it.
    /// </summary>
    internal double WidthBefore(CornerWidgetWindow widget)
    {
        double before = 0;
        foreach (CornerWidgetWindow? other in IndicatorPair(widget.FixedDisplay))
        {
            if (ReferenceEquals(other, widget))
            {
                break;
            }

            if (other is not null && other.IsShown && other.Corner == widget.Corner)
            {
                before += other.VisibleWidthDip + CornerWidgetWindow.StackGapDip;
            }
        }

        return before;
    }

    /// <summary>
    /// Where the indicators shown in a corner are on screen (physical pixels, their row as one
    /// rectangle); null when none shows there. A docked sidebar that leaves room for them stops
    /// short of it.
    /// </summary>
    internal RECT? CornerRowRect(ScreenCorner corner)
    {
        RECT? row = null;
        foreach (CornerWidgetWindow? widget in IndicatorsOnBarDisplay())
        {
            if (widget is not null && widget.IsShown && widget.Corner == corner && widget.ShapeScreenRect() is RECT shape)
            {
                if (HasMonitorPlacement && !BarMonitorBounds.Contains(new POINT
                    { X = shape.Left + (shape.Width / 2), Y = shape.Top + (shape.Height / 2) }, 0))
                {
                    continue;
                }

                row = row is RECT kept
                    ? new RECT
                    {
                        Left = Math.Min(kept.Left, shape.Left),
                        Top = Math.Min(kept.Top, shape.Top),
                        Right = Math.Max(kept.Right, shape.Right),
                        Bottom = Math.Max(kept.Bottom, shape.Bottom),
                    }
                    : shape;
            }
        }

        return row;
    }

    /// <summary>
    /// The side edge the indicators of a left (or right) corner line up from: the free area's
    /// (<paramref name="workEdge"/>), so they stand beside a docked sidebar; or, while the docked
    /// sidebar on that side leaves room for them, the screen's edge past it.
    /// </summary>
    internal int CornerSideEdge(bool left, int workEdge)
    {
        return _sidebar?.RoomEdge(left) ?? workEdge;
    }

    /// <summary>The whole row of shown widgets in a corner (DIP): their widths and the gaps between.</summary>
    internal double CornerRowWidth(ScreenCorner corner, string? fixedDisplay)
    {
        double row = 0;
        int count = 0;
        foreach (CornerWidgetWindow? widget in IndicatorPair(fixedDisplay))
        {
            if (widget is not null && widget.IsShown && widget.Corner == corner)
            {
                row += widget.VisibleWidthDip;
                count++;
            }
        }

        return row + (Math.Max(count - 1, 0) * CornerWidgetWindow.StackGapDip);
    }

    /// <summary>
    /// Dynaland's edge: the chosen one, or with Auto the edge without the bar (the top while
    /// the bar is at the bottom, the bottom while it is at the top).
    /// </summary>
    internal bool DynalandOnTop()
    {
        ShellSettings settings = Settings.Current;
        return settings.DynalandPosition switch
        {
            DynalandPosition.Top => true,
            DynalandPosition.Bottom => false,
            _ => settings.DockEdge != DockEdge.Top,
        };
    }

    /// <summary>
    /// The span (physical pixels) Dynaland's small pill can take when it sits in the bar's own
    /// band (same edge as the bar, the bar aligned to a side); null otherwise. Widgets that
    /// continue the bar's row stop before it.
    /// </summary>
    internal (int Left, int Right)? DynalandZoneInBarBand(RECT monitor) => DynalandOnDisplay(monitor)?.ZoneInBarBand;

    /// <summary>The bar moved or changed size: the widgets and Dynaland follow it.</summary>
    internal void NoteBarMoved()
    {
        QueueCornerLayout();
    }

    /// <summary>Places the corner widgets and Dynaland again, soon (a widget's width changed, say).</summary>
    internal void QueueCornerLayout()
    {
        _queue?.TryEnqueue(LayoutCorners);
    }

    /// <summary>
    /// Keeps each edge strip as tall as its widgets need, then places every corner widget
    /// again (one appeared, went, or moved corner). Safe to call often.
    /// </summary>
    internal void LayoutCorners()
    {
        if (_layingOut)
        {
            return;
        }

        _layingOut = true;
        try
        {
            UpdateTopStrips();
            UpdateCovers();

            // Dynaland first: widgets continuing the bar's row stop before it.
            _dynaland?.Place();
            foreach (DisplayCopy copy in _displayCopies.Values)
            {
                copy.Island?.Place();
            }
            _infoLine?.Place();
            _duoRing?.Place();
            PlaceDisplayCopies();

            // A docked sidebar that leaves room for the indicators follows them.
            _sidebar?.FollowCorners();
        }
        catch (Exception ex)
        {
            Log.Error("The corner widgets could not be laid out.", ex);
        }
        finally
        {
            _layingOut = false;
        }
    }

    private bool IsOnBarDisplay(string choice)
    {
        return choice.Length == 0
            || (ScreenPlacementSpike.SelectDisplay(User32.EnumerateSpikeDisplays(), choice, out _) is { } display
                && display.Bounds.SameAs(BarMonitorBounds));
    }

    /// <summary>
    /// Explorer's taskbar window went away or came back (Replace Explorer, a crash, a restart):
    /// the bars and edge strips register again with whoever answers AppBar messages
    /// now - AppBarLocal while Explorer is gone, Explorer itself when it is back.
    /// </summary>
    private void OnExplorerTrayChanged(bool explorerBack)
    {
        if (_shuttingDown)
        {
            return;
        }

        if (explorerBack)
        {
            AppBarLocal.Reset();
            // A restarted Explorer's taskbar reserves its strip again (fresh auto-hide state):
            // hide it once more so the work area stays Machitan's.
            ExplorerTaskbar.Hide();
        }

        _bar?.RequestReRegistration();
        foreach (DisplayCopy copy in _displayCopies.Values)
        {
            copy.Bar?.RequestReRegistration();
        }
        foreach (EdgeStrip strip in _edgeStrips.Values)
        {
            strip.Reservation.Reregister();
        }
    }

    /// <summary>AppBarLocal rewrote the work area (no Explorer taskbar): re-fit the screen-filling windows.</summary>
    private void OnAppBarWorkAreaChanged()
    {
        if (!_shuttingDown)
        {
            _queue?.TryEnqueue(FitMaximizedSoon);
        }
    }

    /// <summary>
    /// A moment after the strip is taken (Windows' own re-fit comes first), moves windows that
    /// fill the screen and still reach into it (see MaximizedFit); from then on, windows that
    /// appear, move or change size are checked one by one (WindowChangeWatch).
    /// </summary>
    private void FitMaximizedSoon()
    {
        if (_queue is null)
        {
            return;
        }

        if (_windowWatch is null)
        {
            try
            {
                _windowWatch = new WindowChangeWatch(_queue, CheckStripFor);
            }
            catch (Exception ex)
            {
                _windowWatch = null;
                Log.Warn("Strip: windows that move or change size later cannot be watched this run.", ex);
            }
        }

        if (_fitTimer is null)
        {
            // Twice: Windows may still re-fit windows itself after the first look (Explorer's
            // taskbar going to auto-hide at start changes the work area again).
            _fitTimer = _queue.CreateTimer();
            _fitTimer.Interval = TimeSpan.FromMilliseconds(800);
            _fitTimer.IsRepeating = true;
            _fitTimer.Tick += (_, _) =>
            {
                _fitPasses++;
                if (_fitPasses >= 2)
                {
                    _fitTimer?.Stop();
                }
                else if (_fitTimer is not null)
                {
                    _fitTimer.Interval = TimeSpan.FromMilliseconds(2000);
                }

                if (_shuttingDown)
                {
                    return;
                }

                foreach (EdgeStrip edge in _edgeStrips.Values)
                {
                    if (edge.Reservation.Granted is RECT strip)
                    {
                        MaximizedFit.Run(edge.Reservation.Handle, strip, edge.Reservation.OnTop,
                            _fitPasses >= 2 ? "2.8 s after the strip was taken" : "0.8 s after the strip was taken");
                    }
                }
            };
        }

        _fitTimer.Stop();
        _fitPasses = 0;
        _fitTimer.Interval = TimeSpan.FromMilliseconds(800);
        _fitTimer.Start();
    }

    /// <summary>A window appeared, moved or changed size: keeps it out of the strip if it fills the screen.</summary>
    private void CheckStripFor(nint hwnd)
    {
        if (_shuttingDown)
        {
            return;
        }

        foreach (EdgeStrip edge in _edgeStrips.Values)
        {
            if (edge.Reservation.Granted is RECT strip)
            {
                MaximizedFit.Check(hwnd, edge.Reservation.Handle, strip, edge.Reservation.OnTop);
            }
        }
    }

    private void StopWindowWatch()
    {
        _windowWatch?.Dispose();
        _windowWatch = null;
    }

    /// <summary>Where the bar is on screen, in physical pixels (empty before it is placed).</summary>
    internal RECT BarRect => _bar?.BarScreenRect ?? default;

    internal RECT BarMonitorBounds => _bar?.MonitorBounds ?? default;

    internal async Task StartAsync()
    {
        DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();

        _queue = queue;
        Settings.Load();

        // Apply the first report before building any fills, not on the next turn after
        // the bar and Start have already connected their first acrylic targets.
        await StartEnergySaverWatchAsync(queue);

        // Before any window is made: its text comes in this language.
        Languages.Apply(Settings.Current.Language);
        _appliedLanguage = Settings.Current.Language;
        Settings.Changed += ApplyLanguageIfChanged;
        Settings.StartWatching(queue);
        Pins.Load();
        StartPins.Load();
        StartFolders.Load();
        AllAppsFolders.Load();
        Shelf.Load();
        WidgetItems.Load();
        DesktopIcons.Load();
        Usage.Load(Settings.Current.StartMostUsed);
        BarLayout.Load();

        Accent.Start(Settings.Current.AccentSource);
        Accent.SetCustomColor(Settings.Current.AccentCustomColor);
        Settings.Changed += () =>
        {
            Accent.SetSource(Settings.Current.AccentSource);
            Accent.SetCustomColor(Settings.Current.AccentCustomColor);
        };
        Settings.Changed += StartTrayWhenWanted;
        Settings.Changed += QueueDisplayCopies;
        Settings.Changed += OnReplaceExplorerChanged;
        ExplorerShell.ElevationDeclined += OnExplorerElevationDeclined;
        VolumeKeys.SetOption(Settings.Current.DynalandLevels);
        Settings.Changed += () => VolumeKeys.SetOption(Settings.Current.DynalandLevels);

        // Acrylic and Energy saver exclude each other: Energy saver on turns acrylic off
        // (Energy saver disables transparency, so acrylic would render black anyway) and
        // back on when it goes off; turning acrylic on asks Windows to turn Energy saver off.
        _acrylicOnAtLastChange = Settings.Current.EnableAcrylic;
        Settings.Changed += OnAcrylicSettingChanged;
        Accent.Changed += () =>
        {
            // The strip cover's accent colour (the bar and Start follow the accent themselves).
            if (!_shuttingDown)
            {
                LayoutCorners();
            }
        };

        _bar = new BarWindow(this);
        _barCreatedWhileSaverOn = _startupEnergySaverOn == true && _energySaverOn == true;
        _bar.Start();
        QueueDisplayCopies();
        StartTrayWhenWanted();
        Tray.ExplorerTrayChanged += OnExplorerTrayChanged;
        AppBarLocal.WorkAreaChanged += OnAppBarWorkAreaChanged;

        // Only now that Machitan's bar is on screen: no moment without any taskbar.
        // (Restored in Main's finally block, on sign-out, and by the guardian.)
        ExplorerTaskbar.Hide();

        try
        {
            StartMenu = new StartMenuWindow(this);
            _startMenuCreatedWhileSaverOn = _startupEnergySaverOn == true && _energySaverOn == true;
            Catalog.RefreshIfStale(StartMenu.ListIconPixels, StartMenu.IsDark);
        }
        catch (Exception ex)
        {
            StartMenu = null;
            _startMenuCreatedWhileSaverOn = false;
            Log.Error("The Start menu could not be created; Start hands over to Windows' own.", ex);
        }

        try
        {
            _keyboard = KeyboardService.Start(
                queue,
                StartToggleAction(),
                HotkeyActions.Build(this));
            ExplorerShell.ReplacedChanged += OnExplorerReplacedChanged;
        }
        catch (Exception ex)
        {
            _keyboard = null;
            Log.Error("The keyboard hook and shortcuts could not be started; Windows handles the keys as usual.", ex);
        }

        StartAdminKeysIfOn();

        // Cleanup of unsafe standing tasks earlier builds made, and an owed
        // AutoRestartShell restore from a killed run: both may ask Windows, off the UI thread.
        _ = System.Threading.Tasks.Task.Run(PrepareElevationOnStart);

        try
        {
            _systemUi = new SystemUiWatcher(this);
        }
        catch (Exception ex)
        {
            _systemUi = null;
            Log.Error("Windows' Start cannot be watched this run.", ex);
        }

        // The bar is already up and usable. The app watcher and the corner widgets take
        // seconds of UI-thread time between them; they trickle in on idle slots after the
        // bar appears instead of freezing it.
        queue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (!_shuttingDown)
            {
                StartAppWatcher(queue);
            }
        });
        StartCornerWidgets();
        queue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_shuttingDown)
            {
                return;
            }

            // Machitan's own desktop and the Explorer handover: window creation is XAML work,
            // so it waits for an idle slot like the corner widgets did.
            try
            {
                OwnDesktop = new OwnDesktop(this, queue);
                OwnDesktop.Start();
                OnReplaceExplorerChanged();
            }
            catch (Exception ex)
            {
                Log.Error("The desktop could not be started.", ex);
            }
        });
        queue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_shuttingDown)
            {
                return;
            }

            // 30 seconds from now, then once a day, while Settings > About's option is on.
            Updates.Start(queue, () => Settings.Current.CheckForUpdates, () => Settings.Current.OfferPreReleasesNow, () => Settings.Current.UpdateVariant);
            Log.Info("Shell started.");
        });

        // The listener keeps itself alive on its own background thread.
        _ = new ExitSignal(queue, Shutdown);
    }

    /// <summary>A change to the language setting applies it at once, live.</summary>
    private void ApplyLanguageIfChanged()
    {
        string code = Settings.Current.Language;
        if (string.Equals(code, _appliedLanguage, StringComparison.Ordinal))
        {
            return;
        }

        _appliedLanguage = code;
        Languages.ApplyLive(code);
    }

    /// <summary>
    /// The info line, the status ring and Dynaland; each one that fails stays off for this run.
    /// Each window costs hundreds of ms of UI-thread time, so they are created one per idle
    /// slot: the bar stays responsive while they appear.
    /// </summary>
    private void StartCornerWidgets()
    {
        QueueCornerWidget(() =>
        {
            try
            {
                _infoLine = new InfoLineWindow(this);
                _infoLine.Start();
                QueueDisplayCopies();
            }
            catch (Exception ex)
            {
                _infoLine = null;
                Log.Error("The info line could not be created; it stays off this run.", ex);
            }
        });

        QueueCornerWidget(() =>
        {
            try
            {
                _duoRing = new DuoRingWindow(this);
                _duoRing.Start();
                QueueDisplayCopies();
            }
            catch (Exception ex)
            {
                _duoRing = null;
                Log.Error("The status ring could not be created; it stays off this run.", ex);
            }
        });

        QueueCornerWidget(() =>
        {
            try
            {
                _dynaland = new DynalandWindow(this);
                _dynaland.Start();
                QueueDisplayCopies();
            }
            catch (Exception ex)
            {
                _dynaland = null;
                Log.Error("Dynaland could not be created; it stays off this run.", ex);
            }
        });

        QueueCornerWidget(() =>
        {
            try
            {
                _sidebar = new SidebarWindow(this);
                _sidebar.Start();
            }
            catch (Exception ex)
            {
                _sidebar = null;
                Log.Error("The widget sidebar could not be created; it stays off this run.", ex);
            }
        });

        QueueCornerWidget(() =>
        {
            try
            {
                _desktopWidgets = new DesktopWidgets(this);
                _desktopWidgets.Start();
            }
            catch (Exception ex)
            {
                _desktopWidgets = null;
                Log.Error("The desktop widgets could not be shown; they stay off this run.", ex);
            }
        });

        QueueCornerWidget(() =>
        {
            if (Settings.IsFirstRun)
            {
                ShowOobe();
            }
        });
    }

    /// <summary>Runs <paramref name="create"/> on an idle slot of the UI thread, unless the shell is already closing.</summary>
    private void QueueCornerWidget(Action create)
    {
        _queue?.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (!_shuttingDown)
            {
                create();
            }
        });
    }

    /// <summary>Settings > Widgets > Show the sidebar.</summary>
    internal void ShowSidebar()
    {
        _sidebar?.ShowFromCommand();
    }

    /// <summary>Win+W: the sidebar, open or closed.</summary>
    internal void ToggleSidebar()
    {
        _sidebar?.ToggleFromCommand();
    }

    /// <summary>The first-run setup: once, unless it is already open.</summary>
    internal void ShowOobe()
    {
        try
        {
            if (_oobe is not null)
            {
                _oobe.Activate();
                return;
            }

            var oobe = new OobeWindow(this);
            oobe.Closed += (_, _) => _oobe = null;
            _oobe = oobe;
            oobe.Activate();
        }
        catch (Exception ex)
        {
            _oobe = null;
            Log.Error("The first-run setup could not be shown.", ex);
        }
    }

    /// <summary>A desktop widget is being dragged, the pointer here (physical pixels): the sidebar marks where it would go.</summary>
    internal void SidebarDragOver(POINT at)
    {
        _sidebar?.DesktopDragOver(at);
    }

    /// <summary>The desktop widget being dragged was let go.</summary>
    internal void SidebarDragEnded()
    {
        _sidebar?.DesktopDragEnded();
    }

    /// <summary>
    /// A desktop widget let go here (physical pixels): true when that is on the shown sidebar,
    /// with the card it goes before (null: at the end).
    /// </summary>
    internal bool SidebarDropAt(POINT at, out string? before)
    {
        if (_sidebar is SidebarWindow sidebar)
        {
            return sidebar.DesktopDropAt(at, out before);
        }

        before = null;
        return false;
    }

    /// <summary>
    /// Closes the shell cleanly and puts Explorer's taskbar back.
    ///
    /// Done in steps. Right away: the keyboard hook stops and every pop-up is hidden. Then,
    /// once whatever asked for the exit has finished (a click on "Exit Machitan" is still
    /// closing its menu at that moment), the windows close one at a time, each in a turn of
    /// its own, and last the bar closes, the taskbar comes back and the app ends. Closing
    /// windows underneath a menu that is still closing once ended in an internal Windows App
    /// SDK error (0xC000027B). Each step is logged, so a failure shows where it happened.
    /// </summary>
    internal void Shutdown()

    {
        if (_shuttingDown)
        {
            return;
        }

        _shuttingDown = true;
        Settings.Changed -= QueueDisplayCopies;
        ExplorerShell.ElevationDeclined -= OnExplorerElevationDeclined;
        Log.Info("Shutdown requested.");
        Accent.Dispose();
        Updates.Stop();
        VolumeKeys.Dispose();

        try
        {
            // First, so no key press reaches a window that is closing.
            _keyboard?.Stop();
            AdminKeys.Current?.Dispose();
            _systemUi?.Dispose();
            _appWatcher?.Dispose();
            _appWatcher = null;
            _systemUi = null;
        }
        catch (Exception ex)
        {
            Log.Error("The keyboard hook did not stop cleanly.", ex);
        }

        try
        {
            _bar?.CancelDrag();
            Custom.Done();
            StartMenu?.HideMenu();
            foreach (FlyoutWindow? flyout in new FlyoutWindow?[] { _calendar, _quickSettings, _switcher, _preview, _searchResults, _trayBox, _winX })
            {
                flyout?.HideFlyout();
            }

            _infoLine?.Stop();
            _duoRing?.Stop();
            _dynaland?.Stop();
            _sidebar?.Stop();
            _desktopWidgets?.Stop();
            OwnDesktop?.Stop();
        }
        catch (Exception ex)
        {
            Log.Error("Start, a flyout or a corner widget could not be hidden.", ex);
        }

        try
        {
            // Give every display its work area back before closing the bars.
            ReleaseTopStrips();
        }
        catch (Exception ex)
        {
            Log.Error("The edge strips did not close cleanly.", ex);
        }

        var steps = new Queue<(string Name, Action Run)>();
        foreach (DisplayCopy copy in _displayCopies.Values)
        {
            steps.Enqueue(("a display copy", () => CloseDisplayCopy(copy)));
        }
        _displayCopies.Clear();
        if (_settingsWindow is SettingsWindow settings)
        {
            steps.Enqueue(("the Settings window", settings.Close));
        }

        if (StartMenu is StartMenuWindow start)
        {
            steps.Enqueue(("the Start menu", start.Close));

            // From here on the Start button and Win do nothing, so Start cannot reopen while closing.
            StartMenu = null;
        }

        foreach ((string name, FlyoutWindow? flyout) in new (string, FlyoutWindow?)[]
                 {
                     ("the calendar", _calendar),
                     ("quick settings", _quickSettings),
                     ("the switcher", _switcher),
                     ("the window preview", _preview),
                     ("the search results", _searchResults),
                     ("the tray box", _trayBox),
                     ("the Win+X menu", _winX),
                 })
        {
            if (flyout is not null)
            {
                steps.Enqueue((name, flyout.Close));
            }
        }

        if (_infoLine is InfoLineWindow infoLine)
        {
            steps.Enqueue(("the info line", infoLine.Close));
        }

        if (_duoRing is DuoRingWindow duoRing)
        {
            steps.Enqueue(("the status ring", duoRing.Close));
        }

        if (_dynaland is DynalandWindow dynaland)
        {
            steps.Enqueue(("Dynaland", dynaland.Close));
        }

        if (_sidebar is SidebarWindow sidebar)
        {
            steps.Enqueue(("the widget sidebar", sidebar.Close));
        }

        if (_desktopWidgets is DesktopWidgets desktopWidgets)
        {
            steps.Enqueue(("the desktop widgets", desktopWidgets.Close));
        }

        if (_bar?.DragLayer is BarDragLayer dragLayer)
        {
            steps.Enqueue(("the bar's drag layer", dragLayer.Close));
        }

        foreach (Window custom in Custom.OpenWindows)
        {
            steps.Enqueue(("a custom mode window", custom.Close));
        }

        if (_queue is null || !_queue.TryEnqueue(DispatcherQueuePriority.Low, () => RunShutdownSteps(steps)))
        {
            // No dispatcher to wait for: do it all now.
            while (steps.Count > 0)
            {
                RunShutdownStep(steps.Dequeue());
            }

            FinishShutdown();
        }
    }

    /// <summary>One window per turn; the bar and the app's end come last.</summary>
    private void RunShutdownSteps(Queue<(string Name, Action Run)> steps)
    {
        if (steps.Count == 0)
        {
            FinishShutdown();
            return;
        }

        RunShutdownStep(steps.Dequeue());
        if (_queue is null || !_queue.TryEnqueue(DispatcherQueuePriority.Low, () => RunShutdownSteps(steps)))
        {
            RunShutdownSteps(steps);
        }
    }

    private static void RunShutdownStep((string Name, Action Run) step)
    {
        try
        {
            Log.Info("Shutdown: closing " + step.Name + ".");
            step.Run();
        }
        catch (Exception ex)
        {
            Log.Error("Shutdown: " + step.Name + " did not close cleanly.", ex);
        }
    }

    /// <summary>The bar, then Explorer's taskbar comes back, then the app ends.</summary>
    /// <summary>Settings > Desktop > Replace Explorer changed: show or hide the own desktop, hand Explorer back when off.</summary>
    private bool _replaceBegun;
    private bool _elevationBegun;

    /// <summary>
    /// The disable prompt was answered no: Windows' question is the only way in, so the
    /// setting goes back off and Explorer is left alone. On the UI thread (Settings update).
    /// </summary>
    private void OnExplorerElevationDeclined()
    {
        if (_shuttingDown)
        {
            return;
        }

        _replaceBegun = false;
        _elevationBegun = false;
        if (Settings.Current.ReplaceExplorer)
        {
            Settings.Update(s => s.ReplaceExplorer = false);
        }

        OwnDesktop?.Sync();
    }

    /// <summary>
    /// Start of a run: delete unsafe standing tasks earlier builds made, preserving the
    /// installed copy's valid AdminKeys task, then offer the AutoRestartShell restore when
    /// it is owed (a declined restore from a killed run, or state left behind). Off thread:
    /// both may ask Windows.
    /// </summary>
    private void PrepareElevationOnStart()
    {
        try
        {
            bool adminKeysWillRepair = AdminAppShortcutsOn && AdminKeys.IsProtectedCurrentCopy;
            ExplorerShell.RemoveLegacyStandingTasks(adminKeysWillRepair);
        }
        catch (Exception ex)
        {
            Log.Error("Explorer: the old standing tasks could not be removed on start.", ex);
        }

        if (System.IO.File.Exists(System.IO.Path.Combine(Machitan.Core.AppPaths.DataFolder, "desktop-shell.state"))
            && ExplorerShell.AutoRestartRestoreOwed)
        {
            Log.Info("Explorer: an auto-restart restore is owed from an earlier run; asking Windows to put it back now.");
            ExplorerShell.TryRestoreOwedFromStart();
        }
    }

    private void OnReplaceExplorerChanged()
    {
        if (_shuttingDown)
        {
            return;
        }

        if (ReplaceExplorerActive)
        {
            OwnDesktop?.Sync();
            if (!_replaceBegun && _queue is not null)
            {
                _replaceBegun = true;
                DispatcherQueue queue = _queue;
                ExplorerShell.BeginReplace(queue, () => OwnDesktop?.Sync() == true);
            }

            // Windows asks for admin now, at this moment; the wait then sees AutoRestartShell = 0.
            if (!_elevationBegun)
            {
                _elevationBegun = true;
                ExplorerShell.BeginElevation();
            }
        }
        else
        {
            _replaceBegun = false;
            _elevationBegun = false;
            OwnDesktop?.Sync();
            ExplorerShell.Restore();
        }
    }

    /// <summary>Explorer's shell came or went: the shortcuts it owned (Win+E, Win+R) changed hands, so register again.</summary>
    private void OnExplorerReplacedChanged(bool replaced)
    {
        _keyboard?.Reregister();
    }

    private void FinishShutdown()
    {
        ExplorerShell.ReplacedChanged -= OnExplorerReplacedChanged;
        try
        {
            // The tray receiver steps aside, so the apps reach Explorer's tray again.
            Tray.ExplorerTrayChanged -= OnExplorerTrayChanged;
            AppBarLocal.WorkAreaChanged -= OnAppBarWorkAreaChanged;
            Tray.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error("The tray receiver did not stop cleanly.", ex);
        }

        try
        {
            Log.Info("Shutdown: closing the bar.");
            _bar?.PrepareForExit();
        }
        catch (Exception ex)
        {
            Log.Error("The bar did not close cleanly.", ex);
        }

        // Also done in Main's finally block and by the guardian; doing it here first means
        // the taskbar is back before the process starts to unwind.
        ExplorerTaskbar.Restore();

        // If Machitan's own desktop had replaced Explorer's shell, Explorer is owed its job
        // back before the process goes (a crash is covered by the marker + the guardian).
        ExplorerShell.Restore();

        try
        {
            Application.Current.Exit();
        }
        catch (Exception ex)
        {
            Log.Error("Application exit failed.", ex);
        }
    }
}
