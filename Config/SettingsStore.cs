using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Machitan.Core;
using Microsoft.UI.Dispatching;

namespace Machitan.Config;

/// <summary>
/// Loads and saves %AppData%\Machitan\settings.json.
/// - A missing file is a fresh install: the defaults are written once.
/// - An existing file keeps every value the user saved; only missing or unreadable values
///   fall back to their default, one by one.
/// - Enums are written as text and read as text or as the older numeric form.
/// - Keys this version does not know are kept untouched when saving.
/// - Writes are atomic.
/// </summary>
internal sealed class SettingsStore
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private JsonObject _document = new(NodeOptions);
    private string? _lastWrittenText;
    private FileSystemWatcher? _watcher;

    /// <summary>Raised on the UI thread when the values changed.</summary>
    internal event Action? Changed;

    internal ShellSettings Current { get; private set; } = new();

    /// <summary>
    /// Changes settings from inside Machitan (the Settings window, or a flyout): applies,
    /// saves, and tells everyone at once. Does nothing when nothing actually changed.
    /// <paramref name="source"/> is named in the log.
    /// </summary>
    internal void Update(Action<ShellSettings> change, string source = "the Settings window")
    {
        try
        {
            ShellSettings before = Current;
            ShellSettings next = before with { };
            change(next);
            next.Normalize();
            if (next.Equals(before))
            {
                return;
            }

            Current = next;
            Log.Info("Settings: changed in " + source + ": " + DescribeChanges(before, next) + ".");
            Save();
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Error("Settings: a change could not be applied.", ex);
        }
    }

    /// <summary>
    /// True when settings.json exists but could not be read at the last Load. At startup the
    /// defaults are in use; after a failed reload the settings in use are kept. Either way the
    /// file is not written while this is true. Machitan.exe --setup-adminkeys (the installer)
    /// then changes nothing.
    /// </summary>
    internal bool ReadFailed { get; private set; }

    /// <summary>True when the last Load found no settings file at all: a first run, so the first-run setup shows.</summary>
    internal bool IsFirstRun { get; private set; }

    /// <summary>Reads the file. Never throws.</summary>
    internal void Load()
    {
        ReadFailed = false;
        IsFirstRun = false;
        try
        {
            if (!File.Exists(AppPaths.SettingsFile))
            {
                _document = new JsonObject(NodeOptions);
                Current = new ShellSettings();
                Save();
                IsFirstRun = true;
                Log.Info("Settings: no file found, defaults written.");
                return;
            }

            string text = File.ReadAllText(AppPaths.SettingsFile);
            if (JsonNode.Parse(text, NodeOptions, DocumentOptions) is not JsonObject document)
            {
                throw new JsonException("The settings file does not contain a JSON object.");
            }

            _document = document;
            Current = ReadValues(document);
        }
        catch (Exception ex)
        {
            Log.Error("Settings: the file could not be read.", ex);
            ReadFailed = true;
            KeepCopyOfUnreadableFile();
            _document = new JsonObject(NodeOptions);
            Current = new ShellSettings();
        }
    }

    /// <summary>Writes the current values. Never throws.</summary>
    internal void Save()
    {
        if (ReadFailed)
        {
            // The file is left as it is (a copy was kept when it was read): the change applies for this run only.
            Log.Warn("Settings: the change is not saved, because settings.json cannot be read.");
            return;
        }

        try
        {
            ShellSettings s = Current;
            s.Normalize();

            _document["Theme"] = s.Theme.ToString();
            _document["TaskbarMode"] = s.TaskbarMode.ToString();
            _document["TaskbarSplit"] = s.TaskbarSplit.ToString();
            _document["TaskbarCorners"] = s.TaskbarCorners.ToString();
            _document["PreviewStyle"] = s.PreviewStyle.ToString();
            _document["DockEdge"] = s.DockEdge.ToString();
            _document["BarDisplay"] = s.BarDisplay;
            _document["DynalandDisplay"] = s.DynalandDisplay;
            _document["IndicatorDisplay"] = s.IndicatorDisplay;
            _document["DockAlignment"] = s.DockAlignment.ToString();
            _document["BarSize"] = s.BarSize;
            _document["SegmentGap"] = s.SegmentGap;
            _document["WheelScrollReversed"] = s.WheelScrollReversed;
            _document["WheelScrollStep"] = s.WheelScrollStep;
            _document["UpdateVariant"] = s.UpdateVariant.ToString();
            _document["IconSize"] = s.IconSize;
            _document["AcrylicOpacity"] = s.AcrylicOpacity;
            _document["PlainOpacity"] = s.PlainOpacity;
            _document.Remove("Opacity");
            _document["EnableAcrylic"] = s.EnableAcrylic;
            _document["AcrylicRestorePending"] = s.AcrylicRestorePending;
            _document["TurnOffAnimations"] = s.TurnOffAnimations;
            _document["SearchMode"] = s.SearchMode.ToString();

            // The bar's order lives in bar-layout.json now (it holds app groups too).
            _document.Remove("SegmentOrder");
            _document["SearchPlace"] = s.SearchPlace.ToString();
            _document["DockLabels"] = s.DockLabels;
            _document["DockLabelsFocusedOnly"] = s.DockLabelsFocusedOnly;
            _document["DockLabelsTwoLines"] = s.DockLabelsTwoLines;
            _document["ShowStartOnBar"] = s.ShowStartOnBar;
            _document["ShowAppsOnBar"] = s.ShowAppsOnBar;
            _document["TrayOnBar"] = s.TrayOnBar;
            _document["PeekAtDesktop"] = s.PeekAtDesktop;
            _document["ShowSystemStats"] = s.ShowSystemStats;
            _document["ShowFocusedAppName"] = s.ShowFocusedAppName;
            _document["ShowRecentItems"] = s.ShowRecentItems;
            _document["AutoHideBar"] = s.AutoHideBar;
            _document["EnableDynaland"] = s.EnableDynaland;
            _document["InfoLineEnabled"] = s.InfoLineEnabled;
            _document["InfoLineShowDate"] = s.InfoLineShowDate;
            _document["InfoLineShowTime"] = s.InfoLineShowTime;
            _document["InfoLineShowSeconds"] = s.InfoLineShowSeconds;
            _document["InfoLineShowWeather"] = s.InfoLineShowWeather;
            _document["InfoLineCorner"] = s.InfoLineCorner.ToString();
            _document["InfoLineOrder"] = s.InfoLineOrder.ToString();
            _document["InfoLineDividers"] = s.InfoLineDividers;
            _document["WeatherUseManualPlace"] = s.WeatherUseManualPlace;
            _document["WeatherPlaceName"] = s.WeatherPlaceName;
            _document["WeatherLatitude"] = s.WeatherLatitude;
            _document["WeatherLongitude"] = s.WeatherLongitude;
            _document["ShowDuoRing"] = s.ShowDuoRing;
            _document.Remove("DuoRingEnabled");
            _document["ShowPrivacyDots"] = s.ShowPrivacyDots;
            _document["DynalandLevels"] = s.DynalandLevels;
            _document["DynalandNotifications"] = s.DynalandNotifications;
            _document["AllowRemoteNotificationPictures"] = s.AllowRemoteNotificationPictures;
            _document["DynalandCharging"] = s.DynalandCharging;
            _document["DynalandClipboard"] = s.DynalandClipboard;
            _document["DynalandLyrics"] = s.DynalandLyrics;
            _document["LyricsExcluded"] = s.LyricsExcluded;
            _document["SidebarOn"] = s.SidebarOn;
            _document["SidebarDocked"] = s.SidebarDocked;
            _document["SidebarLeaveRoom"] = s.SidebarLeaveRoom;
            _document["SidebarLeft"] = s.SidebarLeft;
            _document["SidebarEdgeHover"] = s.SidebarEdgeHover;
            _document["SidebarWidth"] = s.SidebarWidth;
            _document["DynalandStyle"] = s.DynalandStyle.ToString();
            _document["DynalandPosition"] = s.DynalandPosition.ToString();
            _document["DynalandNotchShape"] = s.DynalandNotchShape.ToString();
            _document["DynalandTransparency"] = s.DynalandTransparency;
            _document["TopStripCover"] = s.TopStripCover;
            _document["TopStripCoverColour"] = s.TopStripCoverColour.ToString();
            _document["TopStripCoverOpacity"] = s.TopStripCoverOpacity;
            _document["AccentSource"] = s.AccentSource.ToString();
            _document["AccentCustomColor"] = s.AccentCustomColor;
            _document["InfoLineSize"] = s.InfoLineSize;
            _document["DuoRingSize"] = s.DuoRingSize;
            _document["DynalandSize"] = s.DynalandSize;
            _document["DynalandWidth"] = s.DynalandWidth;
            _document["DuoRingCorner"] = s.DuoRingCorner.ToString();
            _document["DuoRingLowBattery"] = s.DuoRingLowBattery;
            _document["DuoRingTransparencyAuto"] = s.DuoRingTransparencyAuto;
            _document["DuoRingTransparency"] = s.DuoRingTransparency;
            _document["ReserveTopStrip"] = s.ReserveTopStrip;
            _document["CalendarShowSeconds"] = s.CalendarShowSeconds;
            _document["Language"] = s.Language;
            _document["AdminAppShortcuts"] = s.AdminAppShortcuts;
            _document["AdminAppShortcutsFor"] = s.AdminAppShortcutsFor;
            _document["AdminAppShortcutsChosen"] = s.AdminAppShortcutsChosen;
            _document["CheckForUpdates"] = s.CheckForUpdates;
            _document["OfferPreReleases"] = s.OfferPreReleases;
            _document["OfferPreReleasesChosen"] = s.OfferPreReleasesChosen;
            _document["CalendarCollapsed"] = s.CalendarCollapsed;
            _document["QuickTileOrder"] = s.QuickTileOrder;
            _document["QuickTilesHidden"] = s.QuickTilesHidden;
            _document["QuickSliderOrder"] = s.QuickSliderOrder;
            foreach (var option in StartOptions)
            {
                _document[option.Key] = option.Read(s);
            }

            _document["FolderOrder"] = s.FolderOrder;
            _document["StartMostUsed"] = s.StartMostUsed;
            _document["StartMostUsedCollapsed"] = s.StartMostUsedCollapsed;
            _document["StartProfileJoined"] = s.StartProfileJoined;
            _document["StartProfileCircular"] = s.StartProfileCircular;
            _document["StartLeftWidth"] = s.StartLeftWidth;
            _document["StartAppsWidth"] = s.StartAppsWidth;
            _document["StartAvatarWidth"] = s.StartAvatarWidth;
            _document["StartMenuHeight"] = s.StartMenuHeight;
            _document["CustomStartButton"] = s.CustomStartButton;
            _document["StartButtonPicture"] = s.StartButtonPicture;
            _document["StartButtonPictureHover"] = s.StartButtonPictureHover;
            _document["StartButtonPicturePressed"] = s.StartButtonPicturePressed;
            _document["ShowExperimental"] = s.ShowExperimental;
            _document["ReplaceExplorer"] = s.ReplaceExplorer;
            _document["DesktopWallpaper"] = s.DesktopWallpaper;
            _document["DesktopWallpaperFit"] = s.DesktopWallpaperFit.ToString();
            _document["DesktopWallpaperVideo"] = s.DesktopWallpaperVideo;
            _document["DesktopWallpaperPerMonitor"] = s.DesktopWallpaperPerMonitor;
            _document["DesktopWallpaperByMonitor"] = s.DesktopWallpaperByMonitor;
            _document["DesktopIconView"] = s.DesktopIconView.ToString();

            string text = _document.ToJsonString(WriteOptions);
            AtomicFile.WriteAllText(AppPaths.SettingsFile, text);
            _lastWrittenText = text;
        }
        catch (Exception ex)
        {
            Log.Error("Settings: the file could not be saved.", ex);
        }
    }

    /// <summary>
    /// Watches the file so an edit made by hand is picked up while the shell runs.
    /// (There is no Settings window until Batch 3.)
    /// </summary>
    internal void StartWatching(DispatcherQueue queue)
    {
        try
        {
            DispatcherQueueTimer timer = queue.CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(400);
            timer.IsRepeating = false;
            timer.Tick += (_, _) => ReloadFromDisk();

            AppPaths.EnsureDataFolder();
            _watcher = new FileSystemWatcher(AppPaths.DataFolder, Path.GetFileName(AppPaths.SettingsFile))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };

            // Watcher events arrive on a worker thread; hop to the UI thread and debounce there.
            void Schedule()
            {
                queue.TryEnqueue(() =>
                {
                    timer.Stop();
                    timer.Start();
                });
            }

            _watcher.Changed += (_, _) => Schedule();
            _watcher.Created += (_, _) => Schedule();
            _watcher.Renamed += (_, _) => Schedule();
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex)
        {
            Log.Warn("Settings: the file watcher could not be started; edits apply on the next start.", ex);
        }
    }

    private void ReloadFromDisk()
    {
        try
        {
            if (!File.Exists(AppPaths.SettingsFile))
            {
                return;
            }

            // Machitan's own save (from the Settings window) is already applied.
            if (!ReadFailed && _lastWrittenText is not null && File.ReadAllText(AppPaths.SettingsFile) == _lastWrittenText)
            {
                return;
            }

            ShellSettings before = Current;
            JsonObject previousDocument = _document;
            Load();
            if (ReadFailed)
            {
                // Load has logged the error and kept a copy. The settings in use stay as they were,
                // so nothing is raised and nothing reverts to the defaults.
                Current = before;
                _document = previousDocument;
                Log.Warn("Settings: the current settings are kept until the file reads again.");
                return;
            }

            if (Current.Equals(before))
            {
                Log.Info("Settings: file saved, but no setting changed.");
                return;
            }

            Log.Info("Settings: file changed on disk: " + DescribeChanges(before, Current) + ".");
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Error("Settings: reload failed.", ex);
        }
    }

    private static ShellSettings ReadValues(JsonObject document)
    {
        var s = new ShellSettings();

        if (TryEnum(document["Theme"], out ThemeMode theme))
        {
            s.Theme = theme;
        }
        else
        {
            NoteUnreadable(document, "Theme");
        }

        if (TryEnum(document["TaskbarMode"], out TaskbarMode mode))
        {
            s.TaskbarMode = mode;
        }
        else
        {
            NoteUnreadable(document, "TaskbarMode");
        }

        if (TryEnum(document["TaskbarSplit"], out TaskbarSplit split))
        {
            s.TaskbarSplit = split;
        }
        else
        {
            NoteUnreadable(document, "TaskbarSplit");
        }

        if (TryEnum(document["TaskbarCorners"], out TaskbarCorners corners))
        {
            s.TaskbarCorners = corners;
        }
        else
        {
            NoteUnreadable(document, "TaskbarCorners");
        }

        if (TryEnum(document["PreviewStyle"], out PreviewStyle previews))
        {
            s.PreviewStyle = previews;
        }
        else
        {
            NoteUnreadable(document, "PreviewStyle");
        }

        if (TryEnum(document["DockEdge"], out DockEdge edge))
        {
            s.DockEdge = edge;
        }
        else
        {
            NoteUnreadable(document, "DockEdge");
        }

        if (TryEnum(document["DockAlignment"], out DockAlignment alignment))
        {
            s.DockAlignment = alignment;
        }
        else
        {
            NoteUnreadable(document, "DockAlignment");
        }

        if (TryInt(document["BarSize"], out int barSize))
        {
            s.BarSize = barSize;
        }
        else
        {
            NoteUnreadable(document, "BarSize");
        }

        if (TryInt(document["SegmentGap"], out int segmentGap))
        {
            s.SegmentGap = segmentGap;
        }
        else
        {
            NoteUnreadable(document, "SegmentGap");
        }

        if (TryBool(document["WheelScrollReversed"], out bool wheelReversed))
        {
            s.WheelScrollReversed = wheelReversed;
        }
        else
        {
            NoteUnreadable(document, "WheelScrollReversed");
        }

        if (TryInt(document["WheelScrollStep"], out int wheelStep))
        {
            s.WheelScrollStep = wheelStep;
        }
        else
        {
            NoteUnreadable(document, "WheelScrollStep");
        }

        if (TryEnum(document["UpdateVariant"], out UpdateVariant updateVariant))
        {
            s.UpdateVariant = updateVariant;
        }
        else
        {
            NoteUnreadable(document, "UpdateVariant");
        }

        if (TryInt(document["IconSize"], out int iconSize))
        {
            s.IconSize = iconSize;
        }
        else
        {
            NoteUnreadable(document, "IconSize");
        }

        if (TryBool(document["EnableAcrylic"], out bool acrylic))
        {
            s.EnableAcrylic = acrylic;
        }

        if (TryBool(document["AcrylicRestorePending"], out bool restorePending))
        {
            s.AcrylicRestorePending = restorePending;
        }
        else
        {
            NoteUnreadable(document, "EnableAcrylic");
        }

        // One opacity before the split: it seeds both modes, then each mode's own
        // value, when present, wins.
        if (TryDouble(document["Opacity"], out double opacity))
        {
            s.AcrylicOpacity = opacity;
            s.PlainOpacity = opacity;
        }

        if (TryDouble(document["AcrylicOpacity"], out double acrylicOpacity))
        {
            s.AcrylicOpacity = acrylicOpacity;
        }

        if (TryDouble(document["PlainOpacity"], out double plainOpacity))
        {
            s.PlainOpacity = plainOpacity;
        }

        if (TryBool(document["TurnOffAnimations"], out bool noAnimations))
        {
            s.TurnOffAnimations = noAnimations;
        }
        else
        {
            NoteUnreadable(document, "TurnOffAnimations");
        }

        if (TryEnum(document["SearchMode"], out SearchMode search))
        {
            s.SearchMode = search;
        }
        else
        {
            NoteUnreadable(document, "SearchMode");
        }

        if (TryEnum(document["SearchPlace"], out SearchPlace place))
        {
            s.SearchPlace = place;
        }
        else
        {
            NoteUnreadable(document, "SearchPlace");
        }

        if (TryBool(document["ShowSystemStats"], out bool stats))
        {
            s.ShowSystemStats = stats;
        }
        else
        {
            NoteUnreadable(document, "ShowSystemStats");
        }

        if (TryBool(document["ShowFocusedAppName"], out bool focusedName))
        {
            s.ShowFocusedAppName = focusedName;
        }
        else
        {
            NoteUnreadable(document, "ShowFocusedAppName");
        }

        if (TryBool(document["ShowRecentItems"], out bool recent))
        {
            s.ShowRecentItems = recent;
        }
        else
        {
            NoteUnreadable(document, "ShowRecentItems");
        }

        if (TryBool(document["AutoHideBar"], out bool autoHide))
        {
            s.AutoHideBar = autoHide;
        }
        else
        {
            NoteUnreadable(document, "AutoHideBar");
        }

        if (TryBool(document["InfoLineEnabled"], out bool infoLine))
        {
            s.InfoLineEnabled = infoLine;
        }
        else
        {
            NoteUnreadable(document, "InfoLineEnabled");
        }

        if (TryBool(document["InfoLineShowDate"], out bool infoDate))
        {
            s.InfoLineShowDate = infoDate;
        }
        else
        {
            NoteUnreadable(document, "InfoLineShowDate");
        }

        if (TryBool(document["InfoLineShowTime"], out bool infoTime))
        {
            s.InfoLineShowTime = infoTime;
        }
        else
        {
            NoteUnreadable(document, "InfoLineShowTime");
        }

        if (TryBool(document["InfoLineShowWeather"], out bool infoWeather))
        {
            s.InfoLineShowWeather = infoWeather;
        }
        else
        {
            NoteUnreadable(document, "InfoLineShowWeather");
        }

        if (TryEnum(document["InfoLineOrder"], out InfoLineOrder infoOrder))
        {
            s.InfoLineOrder = infoOrder;
        }
        else
        {
            NoteUnreadable(document, "InfoLineOrder");
        }

        if (TryBool(document["InfoLineDividers"], out bool infoDividers))
        {
            s.InfoLineDividers = infoDividers;
        }
        else
        {
            NoteUnreadable(document, "InfoLineDividers");
        }

        if (TryEnum(document["InfoLineCorner"], out ScreenCorner infoCorner))
        {
            s.InfoLineCorner = infoCorner;
        }
        else
        {
            NoteUnreadable(document, "InfoLineCorner");
        }

        // The old name is still read, so a saved choice carries over.
        if (TryBool(document["ShowDuoRing"], out bool duoRing)
            || TryBool(document["DuoRingEnabled"], out duoRing))
        {
            s.ShowDuoRing = duoRing;
        }
        else
        {
            NoteUnreadable(document, "ShowDuoRing");
        }

        if (TryBool(document["ShowPrivacyDots"], out bool privacyDots))
        {
            s.ShowPrivacyDots = privacyDots;
        }
        else
        {
            NoteUnreadable(document, "ShowPrivacyDots");
        }

        ReadBool(document, "DynalandLevels", value => s.DynalandLevels = value);
        ReadBool(document, "DynalandNotifications", value => s.DynalandNotifications = value);
        ReadBool(document, "AllowRemoteNotificationPictures", value => s.AllowRemoteNotificationPictures = value);
        ReadBool(document, "DynalandCharging", value => s.DynalandCharging = value);
        ReadBool(document, "DynalandClipboard", value => s.DynalandClipboard = value);
        ReadBool(document, "DynalandLyrics", value => s.DynalandLyrics = value);
        if (TryString(document["LyricsExcluded"], out string lyricsExcluded))
        {
            s.LyricsExcluded = lyricsExcluded;
        }
        else
        {
            NoteUnreadable(document, "LyricsExcluded");
        }
        ReadBool(document, "SidebarOn", value => s.SidebarOn = value);
        ReadBool(document, "SidebarDocked", value => s.SidebarDocked = value);
        ReadBool(document, "SidebarLeaveRoom", value => s.SidebarLeaveRoom = value);
        ReadBool(document, "SidebarLeft", value => s.SidebarLeft = value);
        ReadBool(document, "SidebarEdgeHover", value => s.SidebarEdgeHover = value);
        if (TryInt(document["SidebarWidth"], out int sidebarWidth))
        {
            s.SidebarWidth = sidebarWidth;
        }
        else
        {
            NoteUnreadable(document, "SidebarWidth");
        }

        bool quickTileOrderRead = TryString(document["QuickTileOrder"], out string quickTileOrder);
        if (quickTileOrderRead)
        {
            s.QuickTileOrder = quickTileOrder;
        }
        else
        {
            NoteUnreadable(document, "QuickTileOrder");
        }

        if (TryString(document["QuickTilesHidden"], out string quickTilesHidden))
        {
            // Without a readable order every default-hidden tile would look new and be hidden again, so the list is kept as read.
            s.QuickTilesHidden = quickTileOrderRead
                ? ShellSettings.AddNewHiddenQuickTiles(quickTileOrder, quickTilesHidden)
                : quickTilesHidden;
        }
        else
        {
            NoteUnreadable(document, "QuickTilesHidden");
        }

        ReadString(document, "BarDisplay", value => s.BarDisplay = value);
        ReadString(document, "DynalandDisplay", value => s.DynalandDisplay = value);
        ReadString(document, "IndicatorDisplay", value => s.IndicatorDisplay = value);

        if (TryString(document["QuickSliderOrder"], out string quickSliderOrder))
        {
            s.QuickSliderOrder = quickSliderOrder;
        }
        else
        {
            NoteUnreadable(document, "QuickSliderOrder");
        }

        if (TryEnum(document["DynalandStyle"], out DynalandStyle dynalandStyle))
        {
            s.DynalandStyle = dynalandStyle;
        }
        else
        {
            NoteUnreadable(document, "DynalandStyle");
        }

        if (TryEnum(document["DynalandPosition"], out DynalandPosition dynalandPosition))
        {
            s.DynalandPosition = dynalandPosition;
        }
        else
        {
            NoteUnreadable(document, "DynalandPosition");
        }

        if (TryEnum(document["DynalandNotchShape"], out DynalandNotchShape notchShape))
        {
            s.DynalandNotchShape = notchShape;
        }
        else
        {
            NoteUnreadable(document, "DynalandNotchShape");
        }

        if (TryInt(document["DynalandTransparency"], out int dynalandTransparency))
        {
            s.DynalandTransparency = dynalandTransparency;
        }
        else
        {
            NoteUnreadable(document, "DynalandTransparency");
        }

        if (TryBool(document["TopStripCover"], out bool cover))
        {
            s.TopStripCover = cover;
        }
        else
        {
            NoteUnreadable(document, "TopStripCover");
        }

        if (TryEnum(document["TopStripCoverColour"], out StripCoverColour coverColour))
        {
            s.TopStripCoverColour = coverColour;
        }
        else
        {
            NoteUnreadable(document, "TopStripCoverColour");
        }

        if (TryDouble(document["TopStripCoverOpacity"], out double coverOpacity))
        {
            s.TopStripCoverOpacity = coverOpacity;
        }
        else
        {
            NoteUnreadable(document, "TopStripCoverOpacity");
        }

        if (TryEnum(document["AccentSource"], out AccentSource accentSource))
        {
            s.AccentSource = accentSource;
        }
        else
        {
            NoteUnreadable(document, "AccentSource");
        }

        if (TryString(document["AccentCustomColor"], out string accentCustomColor))
        {
            s.AccentCustomColor = accentCustomColor;
        }
        else
        {
            NoteUnreadable(document, "AccentCustomColor");
        }

        if (TryInt(document["InfoLineSize"], out int infoLineSize))
        {
            s.InfoLineSize = infoLineSize;
        }
        else
        {
            NoteUnreadable(document, "InfoLineSize");
        }

        if (TryInt(document["DuoRingSize"], out int duoRingSize))
        {
            s.DuoRingSize = duoRingSize;
        }
        else
        {
            NoteUnreadable(document, "DuoRingSize");
        }

        if (TryInt(document["DynalandSize"], out int dynalandSize))
        {
            s.DynalandSize = dynalandSize;
        }
        else
        {
            NoteUnreadable(document, "DynalandSize");
        }

        if (TryInt(document["DynalandWidth"], out int dynalandWidth))
        {
            s.DynalandWidth = dynalandWidth;
        }
        else
        {
            NoteUnreadable(document, "DynalandWidth");
        }

        if (TryEnum(document["DuoRingCorner"], out ScreenCorner duoCorner))
        {
            s.DuoRingCorner = duoCorner;
        }
        else
        {
            NoteUnreadable(document, "DuoRingCorner");
        }

        if (TryInt(document["DuoRingLowBattery"], out int lowBattery))
        {
            s.DuoRingLowBattery = lowBattery;
        }
        else
        {
            NoteUnreadable(document, "DuoRingLowBattery");
        }

        if (TryBool(document["DuoRingTransparencyAuto"], out bool ringAuto))
        {
            s.DuoRingTransparencyAuto = ringAuto;
        }
        else
        {
            NoteUnreadable(document, "DuoRingTransparencyAuto");
        }

        if (TryInt(document["DuoRingTransparency"], out int ringTransparency))
        {
            s.DuoRingTransparency = ringTransparency;
        }
        else
        {
            NoteUnreadable(document, "DuoRingTransparency");
        }

        if (TryBool(document["InfoLineShowSeconds"], out bool infoSeconds))
        {
            s.InfoLineShowSeconds = infoSeconds;
        }
        else
        {
            NoteUnreadable(document, "InfoLineShowSeconds");
        }

        if (TryBool(document["WeatherUseManualPlace"], out bool manualPlace))
        {
            s.WeatherUseManualPlace = manualPlace;
        }
        else
        {
            NoteUnreadable(document, "WeatherUseManualPlace");
        }

        if (TryString(document["WeatherPlaceName"], out string placeName))
        {
            s.WeatherPlaceName = placeName;
        }
        else
        {
            NoteUnreadable(document, "WeatherPlaceName");
        }

        if (TryDouble(document["WeatherLatitude"], out double latitude))
        {
            s.WeatherLatitude = latitude;
        }
        else
        {
            NoteUnreadable(document, "WeatherLatitude");
        }

        if (TryDouble(document["WeatherLongitude"], out double longitude))
        {
            s.WeatherLongitude = longitude;
        }
        else
        {
            NoteUnreadable(document, "WeatherLongitude");
        }

        if (TryBool(document["ReserveTopStrip"], out bool topStrip))
        {
            s.ReserveTopStrip = topStrip;
        }
        else
        {
            NoteUnreadable(document, "ReserveTopStrip");
        }

        if (TryBool(document["CalendarShowSeconds"], out bool calendarSeconds))
        {
            s.CalendarShowSeconds = calendarSeconds;
        }
        else
        {
            NoteUnreadable(document, "CalendarShowSeconds");
        }

        if (TryBool(document["CalendarCollapsed"], out bool calendarCollapsed))
        {
            s.CalendarCollapsed = calendarCollapsed;
        }
        else
        {
            NoteUnreadable(document, "CalendarCollapsed");
        }

        foreach (var option in StartOptions)
        {
            if (TryBool(document[option.Key], out bool on))
            {
                option.Write(s, on);
            }
            else
            {
                NoteUnreadable(document, option.Key);
            }
        }

        if (TryString(document["Language"], out string language))
        {
            s.Language = language.Trim();
        }
        else
        {
            NoteUnreadable(document, "Language");
        }

        if (TryBool(document["AdminAppShortcuts"], out bool adminKeys))
        {
            s.AdminAppShortcuts = adminKeys;
        }
        else
        {
            NoteUnreadable(document, "AdminAppShortcuts");
        }

        if (TryString(document["AdminAppShortcutsFor"], out string adminKeysFor))
        {
            s.AdminAppShortcutsFor = adminKeysFor;
        }
        else
        {
            NoteUnreadable(document, "AdminAppShortcutsFor");
        }

        if (TryBool(document["AdminAppShortcutsChosen"], out bool adminKeysChosen))
        {
            s.AdminAppShortcutsChosen = adminKeysChosen;
        }
        else
        {
            NoteUnreadable(document, "AdminAppShortcutsChosen");
        }

        if (TryBool(document["CheckForUpdates"], out bool checkForUpdates))
        {
            s.CheckForUpdates = checkForUpdates;
        }
        else
        {
            NoteUnreadable(document, "CheckForUpdates");
        }

        if (TryBool(document["OfferPreReleases"], out bool offerPreReleases))
        {
            s.OfferPreReleases = offerPreReleases;
        }
        else
        {
            NoteUnreadable(document, "OfferPreReleases");
        }

        if (TryBool(document["OfferPreReleasesChosen"], out bool offerPreReleasesChosen))
        {
            s.OfferPreReleasesChosen = offerPreReleasesChosen;
        }
        else
        {
            NoteUnreadable(document, "OfferPreReleasesChosen");
        }

        if (TryString(document["FolderOrder"], out string folderOrder))
        {
            s.FolderOrder = folderOrder;
        }
        else
        {
            NoteUnreadable(document, "FolderOrder");
        }

        if (TryBool(document["DockLabels"], out bool labels))
        {
            s.DockLabels = labels;
        }
        else
        {
            NoteUnreadable(document, "DockLabels");
        }

        if (TryBool(document["DockLabelsFocusedOnly"], out bool labelsFocused))
        {
            s.DockLabelsFocusedOnly = labelsFocused;
        }
        else
        {
            NoteUnreadable(document, "DockLabelsFocusedOnly");
        }

        if (TryBool(document["DockLabelsTwoLines"], out bool labelsTwoLines))
        {
            s.DockLabelsTwoLines = labelsTwoLines;
        }
        else
        {
            NoteUnreadable(document, "DockLabelsTwoLines");
        }

        if (TryBool(document["ShowStartOnBar"], out bool startOnBar))
        {
            s.ShowStartOnBar = startOnBar;
        }
        else
        {
            NoteUnreadable(document, "ShowStartOnBar");
        }

        if (TryBool(document["ShowAppsOnBar"], out bool appsOnBar))
        {
            s.ShowAppsOnBar = appsOnBar;
        }
        else
        {
            NoteUnreadable(document, "ShowAppsOnBar");
        }

        if (TryBool(document["TrayOnBar"], out bool trayOnBar))
        {
            s.TrayOnBar = trayOnBar;
        }
        else
        {
            NoteUnreadable(document, "TrayOnBar");
        }

        if (TryBool(document["EnableDynaland"], out bool dynaland))
        {
            s.EnableDynaland = dynaland;
        }
        else
        {
            NoteUnreadable(document, "EnableDynaland");
        }

        if (TryBool(document["PeekAtDesktop"], out bool peekDesktop))
        {
            s.PeekAtDesktop = peekDesktop;
        }
        else
        {
            NoteUnreadable(document, "PeekAtDesktop");
        }

        if (TryBool(document["StartMostUsed"], out bool mostUsed))
        {
            s.StartMostUsed = mostUsed;
        }
        else
        {
            NoteUnreadable(document, "StartMostUsed");
        }

        if (TryBool(document["StartMostUsedCollapsed"], out bool mostUsedCollapsed))
        {
            s.StartMostUsedCollapsed = mostUsedCollapsed;
        }
        else
        {
            NoteUnreadable(document, "StartMostUsedCollapsed");
        }

        if (TryBool(document["StartProfileJoined"], out bool profileJoined))
        {
            s.StartProfileJoined = profileJoined;
        }
        else
        {
            NoteUnreadable(document, "StartProfileJoined");
        }

        if (TryBool(document["StartProfileCircular"], out bool profileCircular))
        {
            s.StartProfileCircular = profileCircular;
        }
        else
        {
            NoteUnreadable(document, "StartProfileCircular");
        }

        if (TryInt(document["StartLeftWidth"], out int startLeftWidth))
        {
            s.StartLeftWidth = startLeftWidth;
        }
        else
        {
            NoteUnreadable(document, "StartLeftWidth");
        }

        if (TryInt(document["StartAppsWidth"], out int startAppsWidth))
        {
            s.StartAppsWidth = startAppsWidth;
        }
        else
        {
            NoteUnreadable(document, "StartAppsWidth");
        }

        if (TryInt(document["StartAvatarWidth"], out int startAvatarWidth))
        {
            s.StartAvatarWidth = startAvatarWidth;
        }
        else
        {
            NoteUnreadable(document, "StartAvatarWidth");
        }

        if (TryInt(document["StartMenuHeight"], out int startMenuHeight))
        {
            s.StartMenuHeight = startMenuHeight;
        }
        else
        {
            NoteUnreadable(document, "StartMenuHeight");
        }

        if (TryBool(document["CustomStartButton"], out bool ownStartPictures))
        {
            s.CustomStartButton = ownStartPictures;
        }
        else
        {
            NoteUnreadable(document, "CustomStartButton");
        }

        if (TryString(document["StartButtonPicture"], out string startPicture))
        {
            s.StartButtonPicture = startPicture;
        }
        else
        {
            NoteUnreadable(document, "StartButtonPicture");
        }

        if (TryString(document["StartButtonPictureHover"], out string startPictureHover))
        {
            s.StartButtonPictureHover = startPictureHover;
        }
        else
        {
            NoteUnreadable(document, "StartButtonPictureHover");
        }

        if (TryString(document["StartButtonPicturePressed"], out string startPicturePressed))
        {
            s.StartButtonPicturePressed = startPicturePressed;
        }
        else
        {
            NoteUnreadable(document, "StartButtonPicturePressed");
        }

        if (TryBool(document["ShowExperimental"], out bool showExperimental))
        {
            s.ShowExperimental = showExperimental;
        }
        else
        {
            NoteUnreadable(document, "ShowExperimental");
        }

        if (TryBool(document["ReplaceExplorer"], out bool replaceExplorer))
        {
            s.ReplaceExplorer = replaceExplorer;
        }
        else
        {
            NoteUnreadable(document, "ReplaceExplorer");
        }

        if (TryString(document["DesktopWallpaper"], out string desktopWallpaper))
        {
            s.DesktopWallpaper = desktopWallpaper;
        }
        else
        {
            NoteUnreadable(document, "DesktopWallpaper");
        }

        if (TryEnum(document["DesktopWallpaperFit"], out DesktopWallpaperFit wallpaperFit))
        {
            s.DesktopWallpaperFit = wallpaperFit;
        }
        else
        {
            NoteUnreadable(document, "DesktopWallpaperFit");
        }

        if (TryBool(document["DesktopWallpaperVideo"], out bool wallpaperVideo))
        {
            s.DesktopWallpaperVideo = wallpaperVideo;
        }
        else
        {
            NoteUnreadable(document, "DesktopWallpaperVideo");
        }

        if (TryBool(document["DesktopWallpaperPerMonitor"], out bool wallpaperPerMonitor))
        {
            s.DesktopWallpaperPerMonitor = wallpaperPerMonitor;
        }
        else
        {
            NoteUnreadable(document, "DesktopWallpaperPerMonitor");
        }

        if (TryString(document["DesktopWallpaperByMonitor"], out string wallpaperByMonitor))
        {
            s.DesktopWallpaperByMonitor = wallpaperByMonitor;
        }
        else
        {
            NoteUnreadable(document, "DesktopWallpaperByMonitor");
        }

        if (TryEnum(document["DesktopIconView"], out DesktopIconView iconView))
        {
            s.DesktopIconView = iconView;
        }
        else
        {
            NoteUnreadable(document, "DesktopIconView");
        }

        s.Normalize();
        return s;
    }

    /// <summary>Start's power menu items and folder buttons: name in settings.json, read, write.</summary>
    private static readonly (string Key, Func<ShellSettings, bool> Read, Action<ShellSettings, bool> Write)[] StartOptions =
    {
        ("PowerSleep", s => s.PowerSleep, (s, v) => s.PowerSleep = v),
        ("PowerHibernate", s => s.PowerHibernate, (s, v) => s.PowerHibernate = v),
        ("PowerRestart", s => s.PowerRestart, (s, v) => s.PowerRestart = v),
        ("PowerShutDown", s => s.PowerShutDown, (s, v) => s.PowerShutDown = v),
        ("PowerUpdateRestart", s => s.PowerUpdateRestart, (s, v) => s.PowerUpdateRestart = v),
        ("PowerUpdateShutDown", s => s.PowerUpdateShutDown, (s, v) => s.PowerUpdateShutDown = v),
        ("FolderSettings", s => s.FolderSettings, (s, v) => s.FolderSettings = v),
        ("FolderExplorer", s => s.FolderExplorer, (s, v) => s.FolderExplorer = v),
        ("FolderDocuments", s => s.FolderDocuments, (s, v) => s.FolderDocuments = v),
        ("FolderDownloads", s => s.FolderDownloads, (s, v) => s.FolderDownloads = v),
        ("FolderMusic", s => s.FolderMusic, (s, v) => s.FolderMusic = v),
        ("FolderPictures", s => s.FolderPictures, (s, v) => s.FolderPictures = v),
        ("FolderVideos", s => s.FolderVideos, (s, v) => s.FolderVideos = v),
        ("FolderNetwork", s => s.FolderNetwork, (s, v) => s.FolderNetwork = v),
        ("FolderPersonal", s => s.FolderPersonal, (s, v) => s.FolderPersonal = v),
        ("FolderMachitan", s => s.FolderMachitan, (s, v) => s.FolderMachitan = v),
    };

    /// <summary>A key that is present but whose value is not understood keeps its default; say so.</summary>
    /// <summary>A true/false setting: set when the file has it, the default kept (and an odd value noted) when not.</summary>
    private static void ReadBool(JsonObject document, string key, Action<bool> set)
    {
        if (TryBool(document[key], out bool value))
        {
            set(value);
        }
        else
        {
            NoteUnreadable(document, key);
        }
    }

    private static void NoteUnreadable(JsonObject document, string key)
    {
        JsonNode? node = document[key];
        if (node is null)
        {
            return;
        }

        Log.Warn("Settings: \"" + key + "\" has a value that is not understood (" + node.ToJsonString() + "); the default is used.");
    }

    /// <summary>Names every setting that differs, with its old and new value.</summary>
    private static string DescribeChanges(ShellSettings before, ShellSettings after)
    {
        var changes = new System.Collections.Generic.List<string>();
        foreach (System.Reflection.PropertyInfo property in typeof(ShellSettings).GetProperties(
                     System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            object? oldValue = property.GetValue(before);
            object? newValue = property.GetValue(after);
            if (!Equals(oldValue, newValue))
            {
                changes.Add(property.Name + " " + Convert.ToString(oldValue, CultureInfo.InvariantCulture)
                    + " -> " + Convert.ToString(newValue, CultureInfo.InvariantCulture));
            }
        }

        return string.Join(", ", changes);
    }

    private static bool TryInt(JsonNode? node, out int value)
    {
        value = 0;
        if (node is not JsonValue json)
        {
            return false;
        }

        if (json.TryGetValue(out int whole))
        {
            value = whole;
            return true;
        }

        if (json.TryGetValue(out double number) && !double.IsNaN(number) && !double.IsInfinity(number)
            && number >= int.MinValue && number <= int.MaxValue)
        {
            value = (int)Math.Round(number);
            return true;
        }

        return false;
    }

    private static bool TryDouble(JsonNode? node, out double value)
    {
        value = 0;
        if (node is not JsonValue json)
        {
            return false;
        }

        if (json.TryGetValue(out double number) && !double.IsNaN(number) && !double.IsInfinity(number))
        {
            value = number;
            return true;
        }

        return false;
    }

    private static bool TryString(JsonNode? node, out string value)
    {
        value = string.Empty;
        if (node is JsonValue json && json.TryGetValue(out string? text) && text is not null)
        {
            value = text;
            return true;
        }

        return false;
    }

    private static void ReadString(JsonObject document, string name, Action<string> apply)
    {
        if (TryString(document[name], out string value))
        {
            apply(value);
        }
        else
        {
            NoteUnreadable(document, name);
        }
    }

    private static bool TryBool(JsonNode? node, out bool value)
    {
        value = false;
        return node is JsonValue json && json.TryGetValue(out value);
    }

    /// <summary>Accepts the name ("Dark") or the older numeric form (0).</summary>
    private static bool TryEnum<T>(JsonNode? node, out T value)
        where T : struct, Enum
    {
        value = default;
        if (node is not JsonValue json)
        {
            return false;
        }

        if (json.TryGetValue(out string? text) && text is not null)
        {
            text = text.Trim();

            // Enum.TryParse would also accept "7"; a number in quotes is handled below instead.
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int quoted))
            {
                return TryEnumFromNumber(quoted, out value);
            }

            return Enum.TryParse(text, ignoreCase: true, out value) && Enum.IsDefined(value);
        }

        return TryInt(node, out int number) && TryEnumFromNumber(number, out value);
    }

    private static bool TryEnumFromNumber<T>(int number, out T value)
        where T : struct, Enum
    {
        value = default;
        if (!Enum.IsDefined(typeof(T), number))
        {
            return false;
        }

        value = (T)Enum.ToObject(typeof(T), number);
        return true;
    }

    private static void KeepCopyOfUnreadableFile()
    {
        try
        {
            if (!File.Exists(AppPaths.SettingsFile))
            {
                return;
            }

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string copy = Path.Combine(AppPaths.DataFolder, "settings.unreadable-" + stamp + ".json");
            File.Copy(AppPaths.SettingsFile, copy, overwrite: true);
            Log.Info("Settings: a copy of the unreadable file was kept as " + Path.GetFileName(copy) + ".");
        }
        catch (Exception ex)
        {
            Log.Warn("Settings: could not keep a copy of the unreadable file.", ex);
        }
    }
}
