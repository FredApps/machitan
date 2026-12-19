using System;
using System.Collections.Generic;

namespace Machitan.Config;

public enum ThemeMode
{
    Dark = 0,
    Light = 1,
    System = 2,
}

public enum TaskbarMode
{
    Segmented = 0,
    Joined = 1,
    Classic = 2,
    Compact = 3,
}

/// <summary>
/// Pinned apps and open apps on the bar: together (default), or split with the pinned apps on
/// top and the open apps below, either as two rows in one bar or as two bars stacked.
/// </summary>
public enum TaskbarSplit
{
    Off = 0,
    Rows = 1,
    Stacked = 2,
}

/// <summary>
/// The bar segments' corner radius (Settings > Taskbar): Auto keeps each mode's own look
/// (16 DIP in Classic, a capsule elsewhere); the rest set one radius for every mode.
/// </summary>
public enum TaskbarCorners
{
    Auto = 0,
    Square = 1,
    Small = 2,
    Medium = 3,
    Large = 4,
    Full = 5,
}

/// <summary>How hovering a running app on the bar shows its windows (Windows: "Show taskbar previews as").</summary>
public enum PreviewStyle
{
    Thumbnails = 0,
    List = 1,
}

/// <summary>
/// Which installer an update downloads: Automatic (Trimmed when .NET 10 is on this PC, Full
/// when it is not), or a fixed Full or Trimmed.
/// </summary>
public enum UpdateVariant
{
    Automatic = 0,
    Full = 1,
    Trimmed = 2,
}

public enum DockEdge
{
    Bottom = 0,
    Top = 1,
}

public enum DockAlignment
{
    Left = 0,
    Center = 1,
    Right = 2,
}

public enum SearchMode
{
    Icon = 0,
    Box = 1,
    Hidden = 2,
}

/// <summary>Where search sits: with Start, or inside the apps group at its start or end.</summary>
public enum SearchPlace
{
    WithStart = 0,
    BeforeApps = 1,
    AfterApps = 2,
}

/// <summary>The order of the info line's parts (Settings > Widgets).</summary>
public enum InfoLineOrder
{
    WeatherTimeDate = 0,
    WeatherDateTime = 1,
    TimeWeatherDate = 2,
    TimeDateWeather = 3,
    DateWeatherTime = 4,
    DateTimeWeather = 5,
}

public enum ScreenCorner
{
    TopLeft = 0,
    TopRight = 1,
    BottomLeft = 2,
    BottomRight = 3,
}

/// <summary>Dynaland's shape.</summary>
public enum DynalandStyle
{
    /// <summary>Notch Nook style: hanging from the top edge (the default).</summary>
    Notch = 0,

    /// <summary>iPhone-inspired island: floating just below the top edge, round all around.</summary>
    Island = 1,
}

/// <summary>The notch's sides (Dynaland's notch shape only).</summary>
public enum DynalandNotchShape
{
    /// <summary>Straight sides that curve out into the screen's edge at the top (the default).</summary>
    Default = 0,

    /// <summary>Sides that slant out towards the screen's edge: wider at the edge than at the bottom.</summary>
    Trapezoid = 1,
}

/// <summary>Which screen edge Dynaland sits on.</summary>
public enum DynalandPosition
{
    /// <summary>The edge without the bar: the top while the bar is at the bottom, and the other way round.</summary>
    Auto = 0,
    Top = 1,
    Bottom = 2,
}

/// <summary>The colour of the cover over the top strip.</summary>
public enum StripCoverColour
{
    Dark = 0,
    Light = 1,

    /// <summary>Machitan's accent colour (see <see cref="AccentSource"/>).</summary>
    Accent = 2,
}

/// <summary>Where Machitan's accent colour comes from.</summary>
public enum AccentSource
{
    /// <summary>Windows' current accent colour.</summary>
    Automatic = 0,

    /// <summary>A colour the user picks, kept in AccentCustomColor. 1 was WindowsAccent, which now means Automatic.</summary>
    Custom = 2,
}

/// <summary>How Machitan's own desktop wallpaper fits its screen (Settings > Desktop).</summary>
public enum DesktopWallpaperFit
{
    Fill = 0,
    Fit = 1,
    Stretch = 2,
    Center = 3,
    Tile = 4,
}

/// <summary>How a desktop icon shows its name (Settings > Desktop > Icons).</summary>
public enum DesktopIconView
{
    /// <summary>Picture above the name, the usual desktop stack.</summary>
    Stacked = 0,

    /// <summary>Picture and name on one line, like a list row.</summary>
    Line = 1,

    /// <summary>Picture only; the name shows on hover and in the menu.</summary>
    IconOnly = 2,
}

/// <summary>
/// The user's settings. The property initialisers are the fresh-install defaults from the spec.
/// A record, so two instances compare equal when every value matches.
/// </summary>
public sealed record ShellSettings
{
    public const int MinBarSize = 40;
    public const int MaxBarSize = 96;
    public const int MinIconSize = 16;
    public const int MaxIconSize = 48;
    public const double MinOpacity = 0.2;
    public const double MaxOpacity = 1.0;

    public ThemeMode Theme { get; set; } = ThemeMode.Dark;

    public TaskbarMode TaskbarMode { get; set; } = TaskbarMode.Segmented;

    /// <summary>Pinned apps on top and open apps below (Settings > Taskbar). Off by default.</summary>
    public TaskbarSplit TaskbarSplit { get; set; } = TaskbarSplit.Off;

    /// <summary>The bar segments' corner radius (Settings > Taskbar). Auto keeps each mode's own look.</summary>
    public TaskbarCorners TaskbarCorners { get; set; } = TaskbarCorners.Auto;

    /// <summary>Window previews on the bar: live pictures (default) or a list of titles.</summary>
    public PreviewStyle PreviewStyle { get; set; } = PreviewStyle.Thumbnails;

    public const int MinWheelScrollStep = 1;
    public const int MaxWheelScrollStep = 20;

    /// <summary>Reverse the mouse wheel on the volume and brightness sliders: scrolling up lowers, scrolling down raises. Off by default.</summary>
    public bool WheelScrollReversed { get; set; }

    /// <summary>How much one mouse-wheel notch moves a volume or brightness slider, 1 to 20. Default 5.</summary>
    public int WheelScrollStep { get; set; } = 5;

    public DockEdge DockEdge { get; set; } = DockEdge.Bottom;

    public string BarDisplay { get; set; } = string.Empty;
    public string DynalandDisplay { get; set; } = string.Empty;
    public string IndicatorDisplay { get; set; } = string.Empty;

    public DockAlignment DockAlignment { get; set; } = DockAlignment.Center;

    public int BarSize { get; set; } = 64;

    public const int MinSegmentGap = 0;
    public const int MaxSegmentGap = 32;

    /// <summary>The see-through gap between the bar's segments, in DIP (Settings > Taskbar). Default 8.</summary>
    public int SegmentGap { get; set; } = 8;

    public int IconSize { get; set; } = 24;

    /// <summary>Opacity with acrylic on. Remembered separately from the plain fill's.</summary>
    public double AcrylicOpacity { get; set; } = 0.9;

    /// <summary>Opacity with acrylic off. Remembered separately from acrylic's.</summary>
    public double PlainOpacity { get; set; } = 0.9;

    /// <summary>
    /// The active mode's opacity: acrylic's while acrylic is on, the plain fill's while
    /// it is off. Toggling acrylic swaps which value this reads, so each mode comes
    /// back at the opacity it was left at.
    /// </summary>
    public double Opacity
    {
        get => EnableAcrylic ? AcrylicOpacity : PlainOpacity;
        set
        {
            if (EnableAcrylic)
            {
                AcrylicOpacity = value;
            }
            else
            {
                PlainOpacity = value;
            }
        }
    }

    public bool EnableAcrylic { get; set; } = true;

    /// <summary>Energy saver turned acrylic off; turn it back on when Energy saver goes off, even across restarts.</summary>
    public bool AcrylicRestorePending { get; set; }

    /// <summary>
    /// Start, the tray box and the bar appear and go at once, with no motion (Visuals/Motion.cs).
    /// Off by default; Windows' own Animation effects setting being off does the same.
    /// </summary>
    public bool TurnOffAnimations { get; set; }

    public SearchMode SearchMode { get; set; } = SearchMode.Icon;

    /// <summary>Set by dragging the search icon on the bar, or in Settings.</summary>
    public SearchPlace SearchPlace { get; set; } = SearchPlace.WithStart;

    /// <summary>App dock variant: each app's name beside its icon (custom mode, Settings).</summary>
    public bool DockLabels { get; set; }

    /// <summary>With labels on, only the focused app keeps its name; the rest are icons only.</summary>
    public bool DockLabelsFocusedOnly { get; set; }

    /// <summary>App names may wrap over two lines when the bar is tall enough. On by default.</summary>
    public bool DockLabelsTwoLines { get; set; } = true;

    /// <summary>The Start bubble is on the bar (custom mode can remove it).</summary>
    public bool ShowStartOnBar { get; set; } = true;

    /// <summary>The apps bubble is on the bar (custom mode can remove it; groups stay).</summary>
    public bool ShowAppsOnBar { get; set; } = true;

    /// <summary>The tray icons sit in their own bubble on the bar instead of Dynaland's general page.</summary>
    public bool TrayOnBar { get; set; }

    /// <summary>
    /// Resting the pointer on Show Desktop peeks at the desktop (every window see-through, as
    /// Windows 7 and 10 did). Off by default, as in Windows 11.
    /// </summary>
    public bool PeekAtDesktop { get; set; }

    public bool ShowSystemStats { get; set; }

    public bool ShowFocusedAppName { get; set; }

    public bool ShowRecentItems { get; set; }

    public bool AutoHideBar { get; set; } = true;

    public bool EnableDynaland { get; set; } = true;

    /// <summary>Corner info line (date, time, weather). Used from Batch 5.</summary>
    public bool InfoLineEnabled { get; set; } = true;

    public bool InfoLineShowDate { get; set; } = true;

    public bool InfoLineShowTime { get; set; } = true;

    /// <summary>The info line's time shows seconds too. Off by default.</summary>
    public bool InfoLineShowSeconds { get; set; }

    public bool InfoLineShowWeather { get; set; } = true;

    /// <summary>The order the info line's parts sit in. Weather, time, date by default.</summary>
    public InfoLineOrder InfoLineOrder { get; set; } = InfoLineOrder.WeatherTimeDate;

    /// <summary>The | dividers between the info line's parts. On by default.</summary>
    public bool InfoLineDividers { get; set; } = true;

    public ScreenCorner InfoLineCorner { get; set; } = ScreenCorner.TopLeft;

    /// <summary>Weather for a place the user chose instead of Windows' location.</summary>
    public bool WeatherUseManualPlace { get; set; }

    /// <summary>The chosen place's name as found (shown in Settings and the tooltip).</summary>
    public string WeatherPlaceName { get; set; } = string.Empty;

    /// <summary>The chosen place, degrees; null when none is chosen.</summary>
    public double? WeatherLatitude { get; set; }

    public double? WeatherLongitude { get; set; }

    /// <summary>
    /// Corner duo status ring (battery, Wi-Fi, volume). Saved as "ShowDuoRing"; files from
    /// before the ring + Dynaland prompt said "DuoRingEnabled", which is still read.
    /// </summary>
    public bool ShowDuoRing { get; set; } = true;

    /// <summary>Dynaland's green camera and orange mic dots (and its "In use now" view on the pill).</summary>
    public bool ShowPrivacyDots { get; set; } = true;

    /// <summary>
    /// Volume and brightness show in Dynaland, not in Windows' flyout, while Dynaland is on screen
    /// (v0.9.3): Machitan handles the volume keys (VolumeKeys) and hides Windows' volume and
    /// brightness flyout (WindowsFlyouts). On by default (Sam, 2026-11-25).
    /// </summary>
    public bool DynalandLevels { get; set; } = true;

    /// <summary>
    /// New notifications show in Dynaland, not in Windows' popup, while Dynaland is on screen and
    /// Windows lets Machitan read them (v0.9.3). On by default (Sam asked for it, 2026-11-25).
    /// </summary>
    public bool DynalandNotifications { get; set; } = true;

    /// <summary>
    /// Notification pictures may be fetched from the web (Settings > Privacy). Off by default: a
    /// remote picture tells its server the notification was shown. Local and packaged pictures
    /// are unaffected.
    /// </summary>
    public bool AllowRemoteNotificationPictures { get; set; }

    /// <summary>The charger plugged in or out shows on Dynaland's pill (v0.9.3; Sam asked for it).</summary>
    public bool DynalandCharging { get; set; } = true;

    /// <summary>"Copied" or "Cut" shows on Dynaland's pill (v0.9.3; Sam asked for it). The clipboard's content is never read.</summary>
    public bool DynalandClipboard { get; set; } = true;

    /// <summary>
    /// Synced lyrics in Dynaland's pill and player, from LRCLIB (lrclib.net; v0.9.3, Sam asked for
    /// it). Off by default: each song's title, artist and length are sent to lrclib.net.
    /// </summary>
    public bool DynalandLyrics { get; set; }

    /// <summary>
    /// Synced lyrics are never looked up for these (v0.9.3, Sam asked for it): one entry per
    /// line, matched case-insensitively against the playing app, the title and the artist.
    /// Shipped with "reddit".
    /// </summary>
    public string LyricsExcluded { get; set; } = "reddit";

    /// <summary>The widget sidebar (v0.9.3; Sam asked for it, 2026-11-26). Off by default.</summary>
    public bool SidebarOn { get; set; }

    /// <summary>The sidebar stays open at its side and maximised windows stop beside it; off (the default), it slides in.</summary>
    public bool SidebarDocked { get; set; }

    /// <summary>The sidebar's side: the left; off (the default), the right.</summary>
    public bool SidebarLeft { get; set; }

    /// <summary>
    /// Docked, the sidebar leaves room for the indicators in its side's corners: they stay in the
    /// screen's corners and it starts below (or ends above) them. Off (the default): it is as
    /// tall as the screen's free height, Machitan's own top strip included, and those indicators
    /// stand beside it (Sam, 2026-11-26: "either it's full vertically side-to-side, or leave some
    /// room for Indicator(s)").
    /// </summary>
    public bool SidebarLeaveRoom { get; set; }

    /// <summary>A sliding sidebar opens when the pointer rests at its edge of the screen. On by default (it only matters while the sidebar is on).</summary>
    public bool SidebarEdgeHover { get; set; } = true;

    public const int MinSidebarWidth = 280;
    public const int MaxSidebarWidth = 640;
    public const int DefaultSidebarWidth = 360;

    /// <summary>The sidebar's width (DIP), set by dragging its inner edge or in Settings.</summary>
    public int SidebarWidth { get; set; } = DefaultSidebarWidth;

    /// <summary>Dynaland's shape: notch (default) or island.</summary>
    public DynalandStyle DynalandStyle { get; set; } = global::Machitan.Config.DynalandStyle.Notch;

    /// <summary>Dynaland's edge: Auto (opposite the bar, the default), Top or Bottom.</summary>
    public DynalandPosition DynalandPosition { get; set; } = global::Machitan.Config.DynalandPosition.Auto;

    /// <summary>The notch's sides: Default (curving out at the top) or Trapezoid (slanting). Notch shape only.</summary>
    public DynalandNotchShape DynalandNotchShape { get; set; } = global::Machitan.Config.DynalandNotchShape.Default;

    public const int MaxDynalandTransparency = 50;

    /// <summary>
    /// How see-through Dynaland's black is, in percent: 0 (solid, the default) to 50, so its
    /// white text stays easy to read. The text and pictures on it stay solid.
    /// </summary>
    public int DynalandTransparency { get; set; }

    /// <summary>A colour over the top strip (only while the strip is kept). Off by default.</summary>
    public bool TopStripCover { get; set; }

    public StripCoverColour TopStripCoverColour { get; set; } = StripCoverColour.Dark;

    public const double MinCoverOpacity = 0.1;
    public const double MaxCoverOpacity = 1.0;

    /// <summary>How solid the cover is: 0.1 (faint) to 1 (solid).</summary>
    public double TopStripCoverOpacity { get; set; } = 0.6;

    public ScreenCorner DuoRingCorner { get; set; } = ScreenCorner.TopRight;

    public const int MinRingLowBattery = 5;
    public const int MaxRingLowBattery = 50;

    /// <summary>The status ring's battery rim turns red below this charge, in percent (20 by default).</summary>
    public int DuoRingLowBattery { get; set; } = 20;

    /// <summary>
    /// The status ring's soft background, Auto (the default): only where the wallpaper behind it
    /// is too mixed for the ink alone, at the ring's own strength. Off: Manual, always shown, as
    /// see-through as <see cref="DuoRingTransparency"/>.
    /// </summary>
    public bool DuoRingTransparencyAuto { get; set; } = true;

    /// <summary>Manual transparency of the status ring's background, in percent: 0 (solid) to 100 (none).</summary>
    public int DuoRingTransparency { get; set; } = 60;

    /// <summary>Machitan's accent colour: Windows' current accent colour (Automatic), or a colour the user picks (Custom).</summary>
    public AccentSource AccentSource { get; set; } = AccentSource.Automatic;

    /// <summary>The custom accent colour, "#RRGGBB"; empty for none (Windows' accent colour is used then).</summary>
    public string AccentCustomColor { get; set; } = string.Empty;

    public const int MinWidgetSize = 75;
    public const int MaxWidgetSize = 150;

    /// <summary>The info line's size, in percent of its standard size (32 DIP tall).</summary>
    public int InfoLineSize { get; set; } = 100;

    /// <summary>The status ring's size, in percent of its standard size (32 DIP tall).</summary>
    public int DuoRingSize { get; set; } = 100;

    /// <summary>Dynaland's size, in percent: the pill and every page it opens.</summary>
    public int DynalandSize { get; set; } = 100;

    public const int MinDynalandWidth = 360;
    public const int MaxDynalandWidth = 560;

    /// <summary>Width of Dynaland's open pages (player, general page), DIP at 100% size.</summary>
    public int DynalandWidth { get; set; } = 400;

    /// <summary>
    /// Keeps a strip at the top of the screen for widgets in the top corners (an AppBar of its
    /// own), so maximised windows start below them. On by default.
    /// </summary>
    public bool ReserveTopStrip { get; set; } = true;

    /// <summary>
    /// Machitan's language: empty for Windows' display language, else a language code ("en",
    /// "id"). Read when Machitan starts.
    /// </summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>
    /// Machitan's shortcuts also while an app running as administrator is in front (a helper
    /// runs as administrator; Windows asks once when it is turned on in Settings). Off in a new
    /// settings file; the installer turns it on with its ticked box (it runs as administrator
    /// already, so Windows does not ask then), unless it was turned off in Settings.
    /// </summary>
    public bool AdminAppShortcuts { get; set; }

    /// <summary>The Machitan.exe the admin-keys task was made for (another copy needs it made again).</summary>
    public string AdminAppShortcutsFor { get; set; } = string.Empty;

    /// <summary>
    /// The admin-keys option was set on purpose (in Settings, or by the installer): the
    /// installer then leaves an "off" alone instead of turning it on again at every update.
    /// </summary>
    public bool AdminAppShortcutsChosen { get; set; }

    /// <summary>
    /// Settings > About: Machitan asks GitHub for its newest release at start (30 seconds after)
    /// and once a day while it runs (see UpdateService). On by default (v0.9.2 handoff): only a
    /// question to GitHub; nothing is downloaded or installed without a yes.
    /// </summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>
    /// The default for "Also offer pre-releases" while nobody chose (Sam, 2026-11-25: on until he
    /// says Machitan is ready for 1.0; then this becomes false and reaches everyone who never
    /// chose, since only a choice is kept).
    /// </summary>
    internal const bool PreReleasesByDefault = true;

    /// <summary>
    /// Settings > About: also offer pre-releases: every version before 1.0, one with a label, and
    /// one GitHub marks as pre-release. See <see cref="OfferPreReleasesNow"/>.
    /// </summary>
    public bool OfferPreReleases { get; set; } = PreReleasesByDefault;

    /// <summary>"Also offer pre-releases" was set in Settings; until then <see cref="PreReleasesByDefault"/> holds.</summary>
    public bool OfferPreReleasesChosen { get; set; }

    /// <summary>Whether pre-releases are offered now: the choice, or the default while there is none.</summary>
    public bool OfferPreReleasesNow => OfferPreReleasesChosen ? OfferPreReleases : PreReleasesByDefault;

    /// <summary>
    /// Settings > About: which installer an update downloads. Automatic picks Trimmed when
    /// .NET 10 is on this PC (the Trimmed installer needs it there), Full when it is not; pick
    /// Full when a new .NET build has landed.
    /// </summary>
    public UpdateVariant UpdateVariant { get; set; } = UpdateVariant.Automatic;

    /// <summary>Calendar flyout (Win+N): show seconds on its clock.</summary>
    public bool CalendarShowSeconds { get; set; }

    /// <summary>Calendar flyout (Win+N): the month calendar is folded away (set from the flyout itself).</summary>
    public bool CalendarCollapsed { get; set; }

    // Start's power menu. Restart and Shut down were always there; the rest are new and off.

    /// <summary>Power menu: Sleep (shown only when this PC can sleep).</summary>
    public bool PowerSleep { get; set; }

    /// <summary>Power menu: Hibernate (shown only when hibernation is turned on).</summary>
    public bool PowerHibernate { get; set; }

    public bool PowerRestart { get; set; } = true;

    public bool PowerShutDown { get; set; } = true;

    /// <summary>Power menu: Update and restart (shown only while Windows has an update waiting).</summary>
    public bool PowerUpdateRestart { get; set; }

    /// <summary>Power menu: Update and shut down (shown only while Windows has an update waiting).</summary>
    public bool PowerUpdateShutDown { get; set; }

    // Start's buttons next to the power button, as in Windows' Start > Folders. All off.

    /// <summary>
    /// Win+A's tiles, in their default order. Optional Windows controls start hidden.
    /// </summary>
    public static readonly string[] QuickTileIds =
    {
        "WiFi", "Bluetooth", "LiveCaptions", "MobileHotspot", "Cast", "Project", "AirplaneMode",
        "EnergySaver", "NightLight", "NearbySharing",
    };

    /// <summary>Win+A's tiles' order: their ids, comma separated (see QuickTileIds); set by moving tiles in its edit mode.</summary>
    public string QuickTileOrder { get; set; } = string.Join(",", QuickTileIds);

    internal const string DefaultHiddenQuickTiles = "EnergySaver,NightLight,NearbySharing";

    /// <summary>Win+A's tiles taken off in its edit mode: their ids, comma separated.</summary>
    public string QuickTilesHidden { get; set; } = DefaultHiddenQuickTiles;

    internal static string AddNewHiddenQuickTiles(string? oldOrder, string hidden)
    {
        var off = ParseQuickTilesHidden(hidden);
        string[] oldIds = (oldOrder ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        foreach (string id in DefaultHiddenQuickTiles.Split(','))
        {
            if (!off.Contains(id) && !Array.Exists(oldIds, old => string.Equals(old, id, StringComparison.OrdinalIgnoreCase)))
            {
                off.Add(id);
            }
        }

        return string.Join(",", off);
    }

    /// <summary>The tile order as a list: every known id once, unknown ones dropped, missing ones (new tiles) added at their default place.</summary>
    public static List<string> ParseQuickTileOrder(string? order)
    {
        return ParseOrder(order, QuickTileIds);
    }

    /// <summary>Win+A's sliders, in their default order: volume, then brightness (every screen's together).</summary>
    public static readonly string[] QuickSliderIds = { "Volume", "Brightness" };

    /// <summary>Win+A's sliders' order: their ids, comma separated (see QuickSliderIds); set by moving them in its edit mode.</summary>
    public string QuickSliderOrder { get; set; } = string.Join(",", QuickSliderIds);

    /// <summary>The slider order as a list: every known id once, unknown ones dropped, missing ones added at their default place.</summary>
    public static List<string> ParseQuickSliderOrder(string? order)
    {
        return ParseOrder(order, QuickSliderIds);
    }

    /// <summary>The hidden tiles: known ids, each once.</summary>
    public static List<string> ParseQuickTilesHidden(string? hidden)
    {
        var ids = new List<string>();
        foreach (string part in (hidden ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string? known = Array.Find(QuickTileIds, id => string.Equals(id, part, StringComparison.OrdinalIgnoreCase));
            if (known is not null && !ids.Contains(known))
            {
                ids.Add(known);
            }
        }

        return ids;
    }

    /// <summary>The folder buttons' ids, in their default order (left to right, the power button after the last).</summary>
    public static readonly string[] FolderIds =
    {
        "Settings", "Explorer", "Documents", "Downloads", "Music", "Pictures", "Videos", "Network", "Personal", "Machitan",
    };

    /// <summary>The folder buttons' order: their ids, comma separated (see FolderIds).</summary>
    public string FolderOrder { get; set; } = string.Join(",", FolderIds);

    public bool FolderSettings { get; set; }

    public bool FolderExplorer { get; set; }

    public bool FolderDocuments { get; set; }

    public bool FolderDownloads { get; set; }

    public bool FolderMusic { get; set; }

    public bool FolderPictures { get; set; }

    public bool FolderVideos { get; set; }

    public bool FolderNetwork { get; set; }

    public bool FolderPersonal { get; set; }

    /// <summary>A button for Machitan's own settings.</summary>
    public bool FolderMachitan { get; set; }

    /// <summary>
    /// Start's All apps begins with the apps opened most from Start, counted by Machitan on this
    /// PC (see AppUsage). Off by default; turning it off deletes the counts.
    /// </summary>
    public bool StartMostUsed { get; set; }

    /// <summary>Start's Most used list is folded away (set from Start itself).</summary>
    public bool StartMostUsedCollapsed { get; set; }

    /// <summary>The profile picture joins the greeting box as one piece instead of its own box. Off by default.</summary>
    public bool StartProfileJoined { get; set; }

    /// <summary>The profile picture is a circle instead of a rounded square. Off by default.</summary>
    public bool StartProfileCircular { get; set; }

    public const int MinStartColumnWidth = 200;
    public const int MaxStartColumnWidth = 720;

    /// <summary>The Start menu's left column (search over Pinned) width in DIP, set by dragging a segment edge.</summary>
    public int StartLeftWidth { get; set; } = 376;

    /// <summary>The Start menu's All apps column width in DIP, set by dragging a segment edge.</summary>
    public int StartAppsWidth { get; set; } = 276;

    /// <summary>The Start profile picture box width in DIP, set by dragging its edge. Height stays the strip's.</summary>
    public int StartAvatarWidth { get; set; } = 56;

    /// <summary>The Start menu height in DIP, set by dragging the Pinned or All apps top edge.</summary>
    public int StartMenuHeight { get; set; } = 480;

    /// <summary>Shows the unfinished features (the Desktop page: Machitan's own desktop replacing Explorer). Off by default.</summary>
    public bool ShowExperimental { get; set; }

    /// <summary>Machitan's own desktop (wallpaper and its own icons) replaces Explorer's; the shell explorer.exe is closed once Machitan is up. Off by default.</summary>
    public bool ReplaceExplorer { get; set; }

    /// <summary>The picture or video on Machitan's own desktop; empty shows a plain colour. Used only while ReplaceExplorer shows the desktop.</summary>
    public string DesktopWallpaper { get; set; } = string.Empty;

    /// <summary>How the desktop wallpaper fits its screen.</summary>
    public DesktopWallpaperFit DesktopWallpaperFit { get; set; } = DesktopWallpaperFit.Fill;

    /// <summary>The desktop wallpaper plays as a video instead of a still image.</summary>
    public bool DesktopWallpaperVideo { get; set; }

    /// <summary>Each screen gets its own wallpaper (DesktopWallpaperByMonitor).</summary>
    public bool DesktopWallpaperPerMonitor { get; set; }

    /// <summary>Per-screen wallpapers as JSON {device path: file path}; used while DesktopWallpaperPerMonitor is on.</summary>
    public string DesktopWallpaperByMonitor { get; set; } = string.Empty;

    /// <summary>How the icons on Machitan's own desktop show their names.</summary>
    public DesktopIconView DesktopIconView { get; set; } = DesktopIconView.Stacked;

    /// <summary>The Start button shows the user's own pictures instead of Machitan's logo. Off by default.</summary>
    public bool CustomStartButton { get; set; }

    /// <summary>Full path of the Start button's picture at rest; empty for none (the logo stays).</summary>
    public string StartButtonPicture { get; set; } = string.Empty;

    /// <summary>Full path of its picture while the pointer is on it; empty: the picture at rest.</summary>
    public string StartButtonPictureHover { get; set; } = string.Empty;

    /// <summary>Full path of its picture while it is pressed; empty: the hover picture, else the one at rest.</summary>
    public string StartButtonPicturePressed { get; set; } = string.Empty;

    /// <summary>Longest picture path kept (longer ones are dropped as broken).</summary>
    public const int MaxPicturePath = 2048;

    /// <summary>The folder order as a list: every known id once, unknown ones dropped, missing ones added at their default place.</summary>
    public static List<string> ParseFolderOrder(string? order)
    {
        return ParseOrder(order, FolderIds);
    }

    /// <summary>An order of known ids: every id once, unknown ones dropped, missing ones added at their default place.</summary>
    private static List<string> ParseOrder(string? order, string[] knownIds)
    {
        var ids = new List<string>();
        foreach (string part in (order ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string? known = Array.Find(knownIds, id => string.Equals(id, part, StringComparison.OrdinalIgnoreCase));
            if (known is not null && !ids.Contains(known))
            {
                ids.Add(known);
            }
        }

        for (int i = 0; i < knownIds.Length; i++)
        {
            if (ids.Contains(knownIds[i]))
            {
                continue;
            }

            // After the one that comes before it by default, so a new one lands where it would be.
            int after = i == 0 ? -1 : ids.IndexOf(knownIds[i - 1]);
            ids.Insert(after + 1, knownIds[i]);
        }

        return ids;
    }

    /// <summary>A custom accent colour as kept: "#RRGGBB", or empty when it is not one.</summary>
    private static string CleanAccentColor(string? color)
    {
        string clean = (color ?? string.Empty).Trim();
        if (clean.Length != 7 || clean[0] != '#')
        {
            return string.Empty;
        }

        for (int i = 1; i < clean.Length; i++)
        {
            if (!Uri.IsHexDigit(clean[i]))
            {
                return string.Empty;
            }
        }

        return clean.ToUpperInvariant();
    }

    /// <summary>A picture path as kept: trimmed; empty when missing, too long or not a full path.</summary>
    private static string CleanPicturePath(string? path)
    {
        string clean = (path ?? string.Empty).Trim();
        if (clean.Length == 0 || clean.Length > MaxPicturePath)
        {
            return string.Empty;
        }

        return System.IO.Path.IsPathFullyQualified(clean) ? clean : string.Empty;
    }

    /// <summary>Pulls every value back into its allowed range.</summary>
    public void Normalize()
    {
        BarDisplay = NormalizeDisplaySetting(BarDisplay);
        DynalandDisplay = NormalizeDisplaySetting(DynalandDisplay);
        IndicatorDisplay = NormalizeDisplaySetting(IndicatorDisplay);
        BarSize = Math.Clamp(BarSize, MinBarSize, MaxBarSize);
        SegmentGap = Math.Clamp(SegmentGap, MinSegmentGap, MaxSegmentGap);
        StartLeftWidth = Math.Clamp(StartLeftWidth, MinStartColumnWidth, MaxStartColumnWidth);
        StartAppsWidth = Math.Clamp(StartAppsWidth, MinStartColumnWidth, MaxStartColumnWidth);
        StartAvatarWidth = Math.Clamp(StartAvatarWidth, 40, 120);
        StartMenuHeight = Math.Clamp(StartMenuHeight, 300, 1200);
        WheelScrollStep = Math.Clamp(WheelScrollStep, MinWheelScrollStep, MaxWheelScrollStep);
        IconSize = Math.Clamp(IconSize, MinIconSize, MaxIconSize);

        if (double.IsNaN(AcrylicOpacity) || double.IsInfinity(AcrylicOpacity))
        {
            AcrylicOpacity = 0.9;
        }

        if (double.IsNaN(PlainOpacity) || double.IsInfinity(PlainOpacity))
        {
            PlainOpacity = 0.9;
        }

        AcrylicOpacity = Math.Clamp(AcrylicOpacity, MinOpacity, MaxOpacity);
        PlainOpacity = Math.Clamp(PlainOpacity, MinOpacity, MaxOpacity);

        if (!Enum.IsDefined(Theme))
        {
            Theme = ThemeMode.Dark;
        }

        if (!Enum.IsDefined(TaskbarMode))
        {
            TaskbarMode = TaskbarMode.Segmented;
        }

        if (TaskbarMode == TaskbarMode.Compact)
        {
            // Compact was offered in Settings and then removed: it was never built, so it shows as Segmented.
            TaskbarMode = TaskbarMode.Segmented;
        }

        if (!Enum.IsDefined(TaskbarSplit))
        {
            TaskbarSplit = TaskbarSplit.Off;
        }

        if (!Enum.IsDefined(TaskbarCorners))
        {
            TaskbarCorners = TaskbarCorners.Auto;
        }

        if (!Enum.IsDefined(PreviewStyle))
        {
            PreviewStyle = PreviewStyle.Thumbnails;
        }

        FolderOrder = string.Join(",", ParseFolderOrder(FolderOrder));
        QuickTileOrder = string.Join(",", ParseQuickTileOrder(QuickTileOrder));
        QuickTilesHidden = string.Join(",", ParseQuickTilesHidden(QuickTilesHidden));
        QuickSliderOrder = string.Join(",", ParseQuickSliderOrder(QuickSliderOrder));

        if (!Enum.IsDefined(DockEdge))
        {
            DockEdge = DockEdge.Bottom;
        }

        if (!Enum.IsDefined(DockAlignment))
        {
            DockAlignment = DockAlignment.Center;
        }

        if (!Enum.IsDefined(SearchMode))
        {
            SearchMode = SearchMode.Icon;
        }

        if (!Enum.IsDefined(SearchPlace))
        {
            SearchPlace = SearchPlace.WithStart;
        }

        if (!Enum.IsDefined(InfoLineOrder))
        {
            InfoLineOrder = InfoLineOrder.WeatherTimeDate;
        }

        if (!Enum.IsDefined(InfoLineCorner))
        {
            InfoLineCorner = ScreenCorner.TopLeft;
        }

        if (!Enum.IsDefined(DuoRingCorner))
        {
            DuoRingCorner = ScreenCorner.TopRight;
        }

        if (!Enum.IsDefined(DynalandStyle))
        {
            DynalandStyle = global::Machitan.Config.DynalandStyle.Notch;
        }

        if (!Enum.IsDefined(DynalandPosition))
        {
            DynalandPosition = global::Machitan.Config.DynalandPosition.Auto;
        }

        if (!Enum.IsDefined(DynalandNotchShape))
        {
            DynalandNotchShape = global::Machitan.Config.DynalandNotchShape.Default;
        }

        if (!Enum.IsDefined(TopStripCoverColour))
        {
            TopStripCoverColour = StripCoverColour.Dark;
        }

        if (double.IsNaN(TopStripCoverOpacity) || double.IsInfinity(TopStripCoverOpacity))
        {
            TopStripCoverOpacity = 0.6;
        }

        TopStripCoverOpacity = Math.Clamp(TopStripCoverOpacity, MinCoverOpacity, MaxCoverOpacity);

        if (!Enum.IsDefined(AccentSource))
        {
            // Old files named Wallpaper or WindowsAccent here; both now mean Automatic.
            AccentSource = AccentSource.Automatic;
        }

        AccentCustomColor = CleanAccentColor(AccentCustomColor);

        InfoLineSize = Math.Clamp(InfoLineSize, MinWidgetSize, MaxWidgetSize);
        DuoRingSize = Math.Clamp(DuoRingSize, MinWidgetSize, MaxWidgetSize);
        DynalandSize = Math.Clamp(DynalandSize, MinWidgetSize, MaxWidgetSize);
        DynalandWidth = Math.Clamp(DynalandWidth, MinDynalandWidth, MaxDynalandWidth);
        SidebarWidth = Math.Clamp(SidebarWidth, MinSidebarWidth, MaxSidebarWidth);
        DynalandTransparency = Math.Clamp(DynalandTransparency, 0, MaxDynalandTransparency);
        DuoRingLowBattery = Math.Clamp(DuoRingLowBattery, MinRingLowBattery, MaxRingLowBattery);
        DuoRingTransparency = Math.Clamp(DuoRingTransparency, 0, 100);

        StartButtonPicture = CleanPicturePath(StartButtonPicture);
        StartButtonPictureHover = CleanPicturePath(StartButtonPictureHover);
        StartButtonPicturePressed = CleanPicturePath(StartButtonPicturePressed);

        DesktopWallpaper = CleanPicturePath(DesktopWallpaper);
        if (!Enum.IsDefined(DesktopWallpaperFit))
        {
            DesktopWallpaperFit = DesktopWallpaperFit.Fill;
        }

        DesktopWallpaperByMonitor = (DesktopWallpaperByMonitor ?? string.Empty).Trim();
        if (DesktopWallpaperByMonitor.Length > 16384)
        {
            DesktopWallpaperByMonitor = string.Empty;
        }

        if (!Enum.IsDefined(DesktopIconView))
        {
            DesktopIconView = DesktopIconView.Stacked;
        }

        WeatherPlaceName = (WeatherPlaceName ?? string.Empty).Trim();
        if (WeatherPlaceName.Length > 200)
        {
            WeatherPlaceName = WeatherPlaceName[..200];
        }

        bool latitudeOk = WeatherLatitude is double latitude && double.IsFinite(latitude) && latitude is >= -90 and <= 90;
        bool longitudeOk = WeatherLongitude is double longitude && double.IsFinite(longitude) && longitude is >= -180 and <= 180;
        if (!latitudeOk || !longitudeOk)
        {
            // A place needs both; half a place is no place.
            WeatherLatitude = null;
            WeatherLongitude = null;
        }
    }

    internal const string AllDisplays = "all";

    private static string NormalizeDisplaySetting(string? value) =>
        AllDisplays.Equals(value?.Trim(), StringComparison.OrdinalIgnoreCase) ? AllDisplays : NormalizeDisplay(value);

    internal static string NormalizeDisplay(string? value)
    {
        string name = (value ?? string.Empty).Trim();
        const string prefix = "DISPLAY";
        if (name.Length is <= 7 or > 17 || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        foreach (char digit in name.AsSpan(prefix.Length))
        {
            if (digit is < '0' or > '9')
            {
                return string.Empty;
            }
        }

        return prefix + name[prefix.Length..];
    }
}
