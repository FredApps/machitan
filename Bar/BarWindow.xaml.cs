using System;
using System.Numerics;
using Machitan.Config;
using Machitan.Core;
using Machitan.Custom;
using Machitan.Interop;
using Machitan.Shell;
using Machitan.Visuals;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;

namespace Machitan.Bar;

/// <summary>
/// The bar window: borderless, always on top, never takes focus, docked to a screen edge.
///
/// The window is see-through (proven by Batch 2's see-through test): a backdrop that draws
/// nothing, Windows alpha (DWM blur-behind with a region off the window), and a window
/// region cut to the segments, 2 px wider than each. So the gaps between segments show the
/// desktop and pass clicks through, and segment edges stay smooth.
///
/// This file: window plumbing (setup, placement, region, timers, auto-hide, messages).
/// BarWindow.Layout.cs: segments, Start group, apps group, Show Desktop.
/// BarWindow.Dock.cs: the app dock buttons.
/// BarWindow.Drag.cs: dragging groups, search and apps on the bar.
///
/// Sizes: the bar strip is BarSize DIP thick; the visible pill is BarSize - 14 DIP,
/// centred in the strip; the bar keeps 16 DIP away from the side edges of the screen.
/// </summary>
public sealed partial class BarWindow : Window
{
    private const int PillInsetDip = 14;
    private const int EdgeMarginDip = 16;
    private const int RegionSlackPx = 8;

    /// <summary>
    /// Empty space between the window's edge and the segments. Windows 11 draws a thin outline
    /// along a window's edge; with this space, the edge lies outside the region cut, so the
    /// outline is cut away with the rest of the empty area.
    /// </summary>
    private const double WindowPadDip = 8;
    private const uint AppBarCallbackMessage = User32.WM_APP + 0x51;

    private const int AutoHideDelayMs = 800;
    private const int StartupGraceMs = 3000;
    private const int RevealZonePx = 2;
    private const int HoverSlackPx = 6;
    private const int SlideMs = 180;

    private readonly ShellHost _host;
    private readonly nint _hwnd;
    private readonly DispatcherQueueTimer _healTimer;
    private readonly DispatcherQueueTimer _fastTimer;

    private WindowSubclass? _subclass;
    private AppBarHost? _appBar;

    private RECT _monitor;
    private RECT _barRect;
    private string _regionSignature = string.Empty;
    private bool _regionLogged;
    private nint _lastNotedFront;
    private string _lastVisibilityProblem = string.Empty;
    private uint _shellHookMessage;
    private long _lastInsideTick;

    private SlideState _slide = SlideState.Shown;

    // Expand/shrink animation: the window jumps to its final rectangle once (one layout,
    // one region cut), then the compositor slides and clips the already-laid-out content
    // from the old rectangle's place to its own, with a slight overshoot. No per-frame
    // window resizing, relayout or region rebuild while it moves.
    private const int WidthAnimMs = 260;
    private const int WidthAnimSteps = 16;

    private Visual? _barHostVisual;
    private InsetClip? _widthClip;
    private bool _animActive;
    private double _animFromLeft;
    private double _animFromWidth;
    private RECT _animTo;
    private DateTime _animStart;
    private int _animGeneration;
    private bool _fullscreenApp;
    private bool _menuOpen;
    private bool _placing;
    private bool _closing;
    private string _barLook = string.Empty;
    private readonly string? _fixedDisplay;

    internal BarWindow(ShellHost host, string? fixedDisplay = null)
    {
        _host = host;
        _fixedDisplay = fixedDisplay;
        InitializeComponent();
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

        // Unconditional timers: neither depends on the shell hook working.
        _healTimer = DispatcherQueue.CreateTimer();
        _healTimer.Interval = TimeSpan.FromSeconds(2);
        _healTimer.Tick += (_, _) => OnHealTick();

        _fastTimer = DispatcherQueue.CreateTimer();
        _fastTimer.Interval = TimeSpan.FromMilliseconds(250);
        _fastTimer.Tick += (_, _) => OnFastTick();

        Closed += OnClosed;
        Root.Padding = new Thickness(WindowPadDip);

        // Every move on the bar, even over buttons that keep their pointer events (Show Desktop's
        // line shows only near it).
        Root.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(OnRootPointerMoved), handledEventsToo: true);

        // The first real layout pass can change the measured width of the content.
        Root.Loaded += (_, _) => ApplyPlacement(forceReservation: false);

        // Segment sizes change with the dock; keep the window region in step.
        BarHost.LayoutUpdated += (_, _) => UpdateRegion();
    }

    private enum SlideState
    {
        Shown,
        Hiding,
        Hidden,
        Showing,
    }

    /// <summary>Where the visible bar is on screen, in physical pixels.</summary>
    internal RECT BarScreenRect => _barRect;

    internal RECT MonitorBounds => _monitor;
    internal string? PlacedDisplayName { get; private set; }
    internal bool IsClosing => _closing;
    internal bool IsFullScreenApp => _fullscreenApp;

    /// <summary>The bar's window, so pop-ups can keep it above a window brought forward for a moment (Peek).</summary>
    internal nint Handle => _hwnd;

    /// <summary>True while the bar is hidden or on its way out.</summary>
    private bool IsAutoHidden => _slide is SlideState.Hidden or SlideState.Hiding;

    /// <summary>Builds the window, hooks everything up and shows the bar.</summary>
    internal void Start()
    {
        ConfigureWindow();

        _subclass = new WindowSubclass(_hwnd, OnWindowMessage);
        _appBar = new AppBarHost(_hwnd, AppBarCallbackMessage);
        ElementCompositionPreview.SetIsTranslationEnabled(Root, true);

        if (_fixedDisplay is null)
        {
            _host.Tasks.AttachShellHook(_hwnd, _subclass.IsInstalled);
            _shellHookMessage = _host.Tasks.ShellHookMessage;
        }
        Activated += OnBarActivated;
        _host.Tasks.Changed += OnTasksChanged;
        _host.Settings.Changed += OnSettingsChanged;
        _host.Accent.Changed += OnAccentChanged;
        _host.Pins.Changed += OnPinsChanged;
        _host.BarLayout.Changed += OnBarLayoutChanged;
        _host.Custom.Changed += OnCustomChanged;
        _host.Tray.Changed += OnTrayChanged;
        Root.Tapped += OnRootTapped;
        _host.Icons.Changed += OnIconsChanged;
        _host.Desktop.Changed += OnDesktopChanged;
        Machitan.Start.StartMenuWindow.OpenChanged += OnStartMenuOpenChanged;
        Machitan.Flyouts.TrayBoxWindow.OpenChanged += OnTrayBoxOpenChanged;

        if (_fixedDisplay is null)
        {
            _host.Tasks.Refresh();
        }
        PrepareDragging();
        _barLook = BarLook(_host.Settings.Current);
        BuildLayout();
        ApplyPlacement(forceReservation: false);

        // First show. Later shows never take focus.
        if (_fixedDisplay is null)
        {
            Activate();
        }
        else if (_barRect.Width > 0)
        {
            AppWindow.Show(false);
        }
        ApplyPlacement(forceReservation: false);

        _lastInsideTick = Environment.TickCount64 + StartupGraceMs;
        _healTimer.Start();
        _fastTimer.Start();

        Log.Info("Bar window shown (" + _host.Settings.Current.TaskbarMode + " mode).");
    }

    /// <summary>Stops timers and hooks and closes the window. Called once, on shutdown.</summary>
    internal void PrepareForExit(bool closeWindow = true)
    {
        if (_closing)
        {
            return;
        }

        _closing = true;

        // Each risky step runs even if an earlier one fails: _closing blocks a second try.
        static void Run(Action step)
        {
            try
            {
                step();
            }
            catch (Exception ex)
            {
                Log.Warn("Bar window: a cleanup step failed; the rest still runs.", ex);
            }
        }

        _healTimer.Stop();
        _fastTimer.Stop();
        _dragTimer?.Stop();
        Run(() => ResetWidthAnimation());
        Run(() => _appBar?.Release());

        Run(() => CancelDrag());
        Run(() => StopDesktopPeek());
        Run(() => StopIndicators());
        foreach (FrameworkElement oldFill in _fills)
        {
            SurfaceFill.Release(oldFill);
        }

        _fills.Clear();

        // A peek from the previews too: no window may stay see-through after Machitan.
        if (_fixedDisplay is null)
        {
            Run(() => LivePeek.End());
        }

        _host.Tasks.Changed -= OnTasksChanged;
        _host.Settings.Changed -= OnSettingsChanged;
        _host.Accent.Changed -= OnAccentChanged;
        _host.Pins.Changed -= OnPinsChanged;
        _host.BarLayout.Changed -= OnBarLayoutChanged;
        _host.Custom.Changed -= OnCustomChanged;
        _host.Tray.Changed -= OnTrayChanged;
        _host.Icons.Changed -= OnIconsChanged;
        _host.Desktop.Changed -= OnDesktopChanged;
        Machitan.Start.StartMenuWindow.OpenChanged -= OnStartMenuOpenChanged;
        Machitan.Flyouts.TrayBoxWindow.OpenChanged -= OnTrayBoxOpenChanged;
        Run(() => EndTyping(restoreFocus: false));
        if (_resultsMenuWatched)
        {
            _host.SearchResults.MenuClosed -= OnResultsMenuClosed;
        }

        if (_fixedDisplay is null)
        {
            Run(() => _host.Tasks.DetachShellHook());
        }
        else
        {
            Run(() => _host.ForgetPopupBar(this));
            Run(() => _dragLayer?.Close());
            _dragLayer = null;
        }

        Run(() => _subclass?.Dispose());
        _subclass = null;

        if (closeWindow)
        {
            Close();
        }
    }

    /// <summary>Stops the bar's timers and subscriptions, then closes the window and its drag layer for replacement.</summary>
    internal void Retire()
    {
        if (_closing)
        {
            return;
        }

        try
        {
            PrepareForExit();
        }
        finally
        {
            BarDragLayer? layer = _dragLayer;
            _dragLayer = null;
            if (layer is not null)
            {
                try
                {
                    layer.Close();
                }
                catch (Exception ex)
                {
                    Log.Warn("Bar window: the drag layer did not close cleanly after replacement.", ex);
                }
            }
        }
    }

    // ---------------------------------------------------------------- window setup

    private void ConfigureWindow()
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }
        else
        {
            Log.Warn("The bar window has no overlapped presenter; border and title bar stay as they are.");
        }

        // Tool window: no Alt+Tab entry and no button on our own bar.
        // No-activate: clicking the bar must not take focus away from the app in front.
        long exStyle = User32.GetWindowLongPtrW(_hwnd, User32.GWL_EXSTYLE);
        exStyle |= User32.WS_EX_TOOLWINDOW | User32.WS_EX_NOACTIVATE;
        exStyle &= ~User32.WS_EX_APPWINDOW;
        User32.SetWindowLongPtrW(_hwnd, User32.GWL_EXSTYLE, (nint)exStyle);

        // A plain popup window: no caption, no resize edge, no border. Windows 11 draws its
        // thin outline and rounded corners only for framed windows; WinUI keeps some frame
        // styles even with border and title bar switched off.
        long style = User32.GetWindowLongPtrW(_hwnd, User32.GWL_STYLE);
        style &= ~(User32.WS_BORDER | User32.WS_DLGFRAME | User32.WS_THICKFRAME
            | User32.WS_SYSMENU | User32.WS_MINIMIZEBOX | User32.WS_MAXIMIZEBOX);
        style |= User32.WS_POPUP;
        User32.SetWindowLongPtrW(_hwnd, User32.GWL_STYLE, (nint)style);
        User32.SetWindowPos(
            _hwnd,
            0,
            0,
            0,
            0,
            0,
            User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOZORDER | User32.SWP_NOACTIVATE | User32.SWP_FRAMECHANGED);

        int none = Dwmapi.DWMWA_COLOR_NONE;
        Dwmapi.DwmSetWindowAttribute(_hwnd, Dwmapi.DWMWA_BORDER_COLOR, ref none, sizeof(int));
        int square = Dwmapi.DWMWCP_DONOTROUND;
        Dwmapi.DwmSetWindowAttribute(_hwnd, Dwmapi.DWMWA_WINDOW_CORNER_PREFERENCE, ref square, sizeof(int));

        // See-through, step 1: a backdrop that draws nothing, so WinUI drops its solid fill.
        SystemBackdrop = new TransparentBackdrop();

        // See-through, step 2: Windows alpha. Blur-behind with a region off the window blurs
        // nothing, but makes DWM show what is behind fully transparent pixels.
        nint offWindow = Gdi32.CreateRectRgn(-2, -2, -1, -1);
        try
        {
            var blur = new DWM_BLURBEHIND
            {
                dwFlags = Dwmapi.DWM_BB_ENABLE | Dwmapi.DWM_BB_BLURREGION,
                fEnable = 1,
                hRgnBlur = offWindow,
            };

            int hr = Dwmapi.DwmEnableBlurBehindWindow(_hwnd, ref blur);
            if (hr != 0)
            {
                Log.Warn("Windows refused the see-through request for the bar (0x" + hr.ToString("X8") + "); gaps may show black.");
            }
        }
        finally
        {
            // DWM keeps its own copy; the region stays ours to free.
            Gdi32.DeleteObject(offWindow);
        }

        // Step 3 (the region cut to the segments) happens in UpdateRegion after each layout.
    }

    // ---------------------------------------------------------------- events from the shell

    private void OnTasksChanged()
    {
        if (_closing)
        {
            return;
        }

        _host.Desktop.OnTasksChanged(_host.Tasks.Groups);
        if (IsDragging)
        {
            // The bar does not change under a drag; the dock catches up when it ends.
            _dockSyncPending = true;
            return;
        }

        SyncDock(rebuild: false);
        ApplyPlacement(forceReservation: false);
    }

    /// <summary>Tray icons came, went or changed: the tray bubble follows (and comes or goes with its first or last icon).</summary>
    private void OnTrayChanged()
    {
        if (_closing || !_host.Settings.Current.TrayOnBar)
        {
            return;
        }

        if (IsDragging)
        {
            _dockSyncPending = true;
            return;
        }

        SyncDock(rebuild: false);
        FillTrayBubble();
        ApplyPlacement(forceReservation: false);
    }

    /// <summary>Bubbles moved, made or ended, or an app moved between them.</summary>
    private void OnBarLayoutChanged()
    {
        if (_closing)
        {
            return;
        }

        if (IsDragging)
        {
            _dockSyncPending = true;
            return;
        }

        SyncDock(rebuild: true);
        ApplyPlacement(forceReservation: false);
    }

    private void OnPinsChanged()
    {
        if (_closing)
        {
            return;
        }

        if (IsDragging)
        {
            _dockSyncPending = true;
            return;
        }

        SyncDock(rebuild: true);
        ApplyPlacement(forceReservation: false);
    }

    private void OnIconsChanged()
    {
        if (_closing)
        {
            return;
        }

        if (IsDragging)
        {
            _dockSyncPending = true;
            return;
        }

        SyncDock(rebuild: false);
    }

    private void OnDesktopChanged()
    {
        if (_closing)
        {
            return;
        }

        UpdateDesktopStrip();
    }

    /// <summary>The accent colour changed (a new wallpaper, or Settings): the focused app's line and Show Desktop.</summary>
    private void OnAccentChanged()
    {
        SyncDock(rebuild: false);
        UpdateDesktopStrip();
    }

    /// <summary>Remakes every segment fill, for when acrylic returns after Energy saver.</summary>
    internal void RebuildFills()
    {
        _barLook = string.Empty;
        OnSettingsChanged();
    }

    private void OnSettingsChanged()
    {
        if (_closing)
        {
            return;
        }

        if (_fixedDisplay is not null && _host.Settings.Current.BarDisplay != ShellSettings.AllDisplays)
        {
            HideUnplacedCopy();
            return;
        }

        // Only the bar's own settings matter here: a change elsewhere (the calendar, the
        // corner widgets) leaves the bar as it is instead of rebuilding it.
        string look = BarLook(_host.Settings.Current);
        if (look == _barLook)
        {
            return;
        }

        _barLook = look;
        BuildLayout();

        if (!_host.Settings.Current.AutoHideBar && IsAutoHidden)
        {
            Reveal();
        }

        ApplyPlacement(forceReservation: true);
    }

    /// <summary>Every setting the bar's look or place depends on, in one string to compare.</summary>
    private static string BarLook(ShellSettings settings)
    {
        return string.Join(
            "|",
            settings.Theme,
            settings.TaskbarMode,
            settings.TaskbarSplit,
            settings.TaskbarCorners,
            settings.DockEdge,
            settings.BarDisplay,
            settings.DockAlignment,
            settings.BarSize,
            settings.IconSize,
            settings.Opacity,
            settings.EnableAcrylic,
            settings.SearchMode,
            settings.SearchPlace,
            settings.DockLabels,
            settings.DockLabelsFocusedOnly,
            settings.DockLabelsTwoLines,
            settings.SegmentGap,
            settings.InfoLineEnabled,
            settings.ShowDuoRing,
            settings.InfoLineShowDate,
            settings.InfoLineShowTime,
            settings.InfoLineShowSeconds,
            settings.InfoLineShowWeather,
            settings.ShowStartOnBar,
            settings.ShowAppsOnBar,
            settings.TrayOnBar,
            settings.AutoHideBar,
            settings.CustomStartButton,
            settings.StartButtonPicture,
            settings.StartButtonPictureHover,
            settings.StartButtonPicturePressed);
    }

    // ---------------------------------------------------------------- placement

    /// <summary>
    /// Works out where the bar belongs and moves the window there if it is anywhere else.
    /// Safe to call often: it does nothing when everything is already in place.
    /// </summary>
    private void ApplyPlacement(bool forceReservation)
    {
        // During a drag the bar stays put (the drag works from where things were); it is
        // placed again when the drag ends.
        if (_closing || _placing || IsDragging)
        {
            return;
        }

        _placing = true;
        try
        {
            ShellSettings settings = _host.Settings.Current;
            if (_fixedDisplay is not null && settings.BarDisplay != ShellSettings.AllDisplays)
            {
                HideUnplacedCopy();
                return;
            }

            RECT previousMonitor = _monitor;
            double scale;
            bool monitorPlacement = _fixedDisplay is not null || _host.HasMonitorPlacement || PlacedDisplayName is not null;
            if (monitorPlacement && _host.TryPlaceOnDisplay(_hwnd, out User32.SpikeDisplay display, out scale, bar: true, fixedDisplay: _fixedDisplay))
            {
                _monitor = display.Bounds;
                PlacedDisplayName = _host.HasMonitorPlacement ? ScreenPlacementSpike.ShortName(display.Name) : null;
            }
            else
            {
                if (_fixedDisplay is not null)
                {
                    HideUnplacedCopy();
                    return;
                }

                PlacedDisplayName = null;
                RectInt32 outer = DisplayArea.Primary.OuterBounds;
                _monitor = new RECT
                {
                    Left = outer.X,
                    Top = outer.Y,
                    Right = outer.X + outer.Width,
                    Bottom = outer.Y + outer.Height,
                };
                scale = Scale();
            }

            bool monitorMoved = previousMonitor.Width > 0 && !previousMonitor.SameAs(_monitor);
            if (monitorMoved)
            {
                // Do not carry an old screen's work-area reservation into the new screen.
                _appBar?.Release();
            }

            bool top = settings.DockEdge == DockEdge.Top;

            // A split bar (Settings > Taskbar) is taller than one pill: its strip grows by the same.
            int strip = (int)Math.Round((settings.BarSize + BarHeightDip() - PillHeightDip()) * scale);
            int pillHeight = (int)Math.Round(BarHeightDip() * scale);
            int margin = (int)Math.Round(EdgeMarginDip * scale);
            int pad = (int)Math.Round(WindowPadDip * scale);
            int maxWidth = Math.Max(_monitor.Width - (2 * margin), pillHeight);

            // Labels shrink/hide before the bar runs off the display (FitLabels).
            FitLabels(maxWidth / scale);

            int barWidth;
            if (settings.TaskbarMode == TaskbarMode.Classic)
            {
                barWidth = maxWidth;
            }
            else
            {
                BarHost.Measure(new Windows.Foundation.Size(double.PositiveInfinity, BarHeightDip()));
                barWidth = (int)Math.Ceiling(BarHost.DesiredSize.Width * scale);
                barWidth = Math.Clamp(barWidth, Math.Min(pillHeight, maxWidth), maxWidth);
            }

            // The strip the bar sits in: reserved through the AppBar system unless auto-hide is on.
            RECT stripRect = _monitor;
            if (top)
            {
                stripRect.Bottom = _monitor.Top + strip;
            }
            else
            {
                stripRect.Top = _monitor.Bottom - strip;
            }

            if (_appBar is not null)
            {
                if (settings.AutoHideBar)
                {
                    _appBar.Release();
                }
                else
                {
                    RECT? granted = _appBar.Reserve(top ? Shell32.ABE_TOP : Shell32.ABE_BOTTOM, _monitor, strip, forceReservation, checkMonitor: monitorPlacement);
                    if (granted is RECT grantedRect)
                    {
                        stripRect = grantedRect;
                    }
                }
            }

            DockAlignment alignment = settings.TaskbarMode == TaskbarMode.Classic ? DockAlignment.Center : settings.DockAlignment;
            int x = alignment switch
            {
                DockAlignment.Left => _monitor.Left + margin,
                DockAlignment.Right => _monitor.Right - margin - barWidth,
                _ => _monitor.Left + ((_monitor.Width - barWidth) / 2),
            };
            int y = stripRect.Top + ((stripRect.Height - pillHeight) / 2);

            // The visible bar; the window is the same rectangle grown by the pad on every side.
            RECT previous = _barRect;
            _barRect = new RECT { Left = x, Top = y, Right = x + barWidth, Bottom = y + pillHeight };
            if (monitorMoved || !previous.SameAs(_barRect))
            {
                // The corner widgets and Dynaland place themselves around the bar.
                _host.NoteBarMoved();
            }
            var windowRect = new RECT
            {
                Left = x - pad,
                Top = y - pad,
                Right = x + barWidth + pad,
                Bottom = y + pillHeight + pad,
            };

            if (_slide == SlideState.Hidden || _fullscreenApp)
            {
                // Hidden on purpose; the rectangle is remembered for the next reveal.
                return;
            }

            bool inPlace = User32.GetWindowRect(_hwnd, out RECT current) && current.SameAs(windowRect);
            bool animatingHere = _animActive && _animTo.SameAs(windowRect);
            if (!inPlace || (_animActive && !animatingHere))
            {
                // Where the bar visibly is now: last target, or the middle of a width
                // animation already running (a takeover starts from there, not from the
                // window rectangle, which is already at its final place).
                double fromLeft = previous.Left - pad;
                double fromWidth = previous.Width + (2 * pad);
                int fromHeight = previous.Height + (2 * pad);
                if (_animActive)
                {
                    (fromLeft, fromWidth) = CurrentAnimLeftWidth();
                    fromHeight = _animTo.Height;
                }

                // Width changes (apps opening/closing, labels flipping) ease with a
                // little bounce; first placement, monitor moves and height changes jump.
                bool animate = Motion.IsOn(settings)
                    && previous.Width > 0
                    && !monitorMoved
                    && Math.Abs(windowRect.Width - fromWidth) > 2
                    && windowRect.Height == fromHeight;

                // The window goes to its final rectangle once, whatever happens next:
                // one layout at the final size, then only the compositor moves.
                bool moved = User32.SetWindowPos(
                    _hwnd,
                    User32.HWND_TOPMOST,
                    windowRect.Left,
                    windowRect.Top,
                    windowRect.Width,
                    windowRect.Height,
                    User32.SWP_NOACTIVATE);
                if (!moved && monitorPlacement)
                {
                    Log.Warn("Monitor placement: Windows refused the final bar position.");
                    if (_fixedDisplay is not null)
                    {
                        HideUnplacedCopy();
                    }
                }

                if (moved && animate)
                {
                    // How content sits inside the window's width: left (0), centred
                    // (0.5) or right (1). Only the stacked bars centre or right-align
                    // their lines inside the window; every other mode left-aligns its
                    // content and the window's own place does the aligning.
                    double anchor = settings.TaskbarSplit == TaskbarSplit.Stacked
                        && settings.TaskbarMode != TaskbarMode.Classic
                        ? settings.DockAlignment switch
                        {
                            DockAlignment.Left => 0d,
                            DockAlignment.Right => 1d,
                            _ => 0.5d,
                        }
                        : 0d;
                    AnimateWidth(fromLeft, fromWidth, windowRect, scale, anchor, pad);
                }
                else
                {
                    ResetWidthAnimation();
                }
            }
        }
        catch (Exception ex)
        {
            if (_fixedDisplay is not null)
            {
                HideUnplacedCopy();
            }
            Log.Error("The bar could not be placed.", ex);
        }
        finally
        {
            _placing = false;
        }
    }

    /// <summary>
    /// Eases the bar from the window rectangle it visibly had (<paramref name="fromLeft"/>/
    /// <paramref name="fromWidth"/>, physical pixels) to <paramref name="to"/> over 260 ms
    /// with an ease-out-back curve: it overshoots the new width a touch, then settles.
    /// The window is already at <paramref name="to"/> and the content is laid out at its
    /// final size; only the BarHost visual's offset and clip move, on the compositor, so
    /// segments keep their real sizes and gaps and nothing relayouts per frame.
    /// <paramref name="anchor"/> is where content sits across the window's width: 0 left,
    /// 0.5 centred, 1 right (only the stacked bars centre or right-align inside the
    /// window; elsewhere the window's own place does the aligning).
    /// A newer placement takes over from wherever the animation currently is.
    /// </summary>
    private void AnimateWidth(double fromLeft, double fromWidth, RECT to, double scale, double anchor, int padPx)
    {
        try
        {
            Visual visual = BarHostVisual();
            _widthClip ??= visual.Compositor.CreateInsetClip();
            visual.Clip = _widthClip;
            Compositor compositor = visual.Compositor;

            _animFromLeft = fromLeft;
            _animFromWidth = fromWidth;
            _animTo = to;
            _animStart = DateTime.UtcNow;
            _animActive = true;
            int generation = ++_animGeneration;

            // Keyframes sampled from the same ease-out-back curve the timer used, so the
            // bounce is unchanged and a takeover reads the same curve back (below).
            var move = compositor.CreateScalarKeyFrameAnimation();
            var clipLeft = compositor.CreateScalarKeyFrameAnimation();
            var clipRight = compositor.CreateScalarKeyFrameAnimation();
            double toWidth = to.Width;
            for (int i = 0; i <= WidthAnimSteps; i++)
            {
                double eased = EaseOutBack(i / (double)WidthAnimSteps);
                double width = fromWidth + ((toWidth - fromWidth) * eased);
                double left = fromLeft + ((to.Left - fromLeft) * eased);

                // Offset: follow the window edge's old place, plus the content's own
                // shift across the old width (centred/right lines sat further over).
                double offsetDip = ((left - to.Left) + (anchor * (width - toWidth))) / scale;

                // Clip (BarHost-local DIP): show exactly the bar area the old window
                // showed at this point of the curve.
                double shownLeftDip = (-anchor * (width - toWidth)) / scale;
                double shownWidthDip = Math.Max(width - (2 * padPx), 0) / scale;
                double barWidthDip = Math.Max(toWidth - (2 * padPx), 0) / scale;

                float progress = i / (float)WidthAnimSteps;
                move.InsertKeyFrame(progress, (float)offsetDip);
                clipLeft.InsertKeyFrame(progress, (float)shownLeftDip);
                clipRight.InsertKeyFrame(progress, (float)(barWidthDip - shownLeftDip - shownWidthDip));
            }

            move.Duration = TimeSpan.FromMilliseconds(WidthAnimMs);
            clipLeft.Duration = move.Duration;
            clipRight.Duration = move.Duration;

            CompositionScopedBatch batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            visual.StartAnimation("Translation.X", move);
            _widthClip.StartAnimation("LeftInset", clipLeft);
            _widthClip.StartAnimation("RightInset", clipRight);
            batch.End();
            batch.Completed += (_, _) => DispatcherQueue.TryEnqueue(() =>
            {
                // Also raised when a newer animation replaces this one; the generation
                // check keeps that harmless. The end values are the rest values (0 offset,
                // 0 insets), so nothing needs putting back here.
                if (generation == _animGeneration)
                {
                    _animActive = false;
                }
            });
        }
        catch (Exception ex)
        {
            // No animation: the window is already at its final place, content unclipped.
            Log.Warn("The bar's width change could not be animated; it jumps straight.", ex);
            ResetWidthAnimation();
        }
    }

    /// <summary>Where the running width animation visibly is (window left and width, physical pixels).</summary>
    private (double Left, double Width) CurrentAnimLeftWidth()
    {
        double t = Math.Clamp((DateTime.UtcNow - _animStart).TotalMilliseconds / WidthAnimMs, 0, 1);
        double eased = EaseOutBack(t);
        double left = _animFromLeft + ((_animTo.Left - _animFromLeft) * eased);
        double width = _animFromWidth + ((_animTo.Width - _animFromWidth) * eased);
        return (left, width);
    }

    /// <summary>Ease-out-back, overshoot 1.2: a small bounce past the target, then it settles.</summary>
    private static double EaseOutBack(double t)
    {
        const double c = 1.2;
        double u = t - 1;
        return 1 + ((c + 1) * u * u * u) + (c * u * u);
    }

    /// <summary>The BarHost visual, with translation enabled (created on first use).</summary>
    private Visual BarHostVisual()
    {
        if (_barHostVisual is null)
        {
            ElementCompositionPreview.SetIsTranslationEnabled(BarHost, true);
            _barHostVisual = ElementCompositionPreview.GetElementVisual(BarHost);
        }

        return _barHostVisual;
    }

    /// <summary>Stops any width animation and puts the content back at rest: no offset, no clip.</summary>
    private void ResetWidthAnimation()
    {
        _animGeneration++;
        _animActive = false;
        try
        {
            if (_barHostVisual is { } visual)
            {
                visual.StopAnimation("Translation.X");
                visual.Properties.InsertVector3("Translation", Vector3.Zero);
            }

            if (_widthClip is { } clip)
            {
                clip.StopAnimation("LeftInset");
                clip.StopAnimation("RightInset");
                clip.LeftInset = 0f;
                clip.RightInset = 0f;
            }
        }
        catch (Exception ex)
        {
            Log.Warn("The bar's width animation could not be stopped cleanly.", ex);
        }
    }

    private void HideUnplacedCopy()
    {
        bool wasPlaced = _barRect.Width > 0;
        _barRect = default;
        _monitor = default;
        PlacedDisplayName = null;
        _appBar?.Release();
        User32.ShowWindow(_hwnd, User32.SW_HIDE);
        if (wasPlaced)
        {
            _host.ForgetPopupBar(this);
            _host.NoteBarMoved();
        }
    }

    /// <summary>One pill: one row of buttons.</summary>
    private double PillHeightDip()
    {
        return Math.Max(_host.Settings.Current.BarSize - PillInsetDip, 16);
    }

    /// <summary>
    /// A segment's height: one pill, or (two rows in one bar, Settings > Taskbar) room for two
    /// rows of buttons with the same 4 DIP above and below them as in one pill.
    /// </summary>
    private double SegmentHeightDip()
    {
        double pill = PillHeightDip();
        if (_host.Settings.Current.TaskbarSplit != TaskbarSplit.Rows)
        {
            return pill;
        }

        double button = Math.Max(pill - 8, _host.Settings.Current.IconSize + 14);
        return Math.Max((2 * pill) - 8 + SplitRowGapDip, (2 * button) + SplitRowGapDip + 8);
    }

    /// <summary>The whole bar's height: its segments, or both bars when they are stacked.</summary>
    private double BarHeightDip()
    {
        return _host.Settings.Current.TaskbarSplit == TaskbarSplit.Stacked
            ? (2 * PillHeightDip()) + SegmentGapDip
            : SegmentHeightDip();
    }

    private double Scale()
    {
        uint dpi = User32.GetDpiForWindow(_hwnd);
        return (dpi == 0 ? 96 : dpi) / 96.0;
    }

    /// <summary>
    /// Cuts the window to the segments, each 2 px wider than drawn, so smooth edges stay inside
    /// and the gaps between segments are not part of the window (clicks there go through).
    /// Skips the work when nothing changed.
    /// </summary>
    private void UpdateRegion()
    {
        if (_closing || Root.XamlRoot is null || _shapes.Count == 0)
        {
            return;
        }

        try
        {
            double scale = Root.XamlRoot.RasterizationScale;
            var rects = new System.Collections.Generic.List<(int Left, int Top, int Right, int Bottom, int Ellipse)>(_shapes.Count);
            var signature = new System.Text.StringBuilder();

            for (int i = 0; i < _shapes.Count; i++)
            {
                (FrameworkElement element, double radiusDip) = _shapes[i];
                if (element.Visibility != Visibility.Visible)
                {
                    // A pill that is hidden (the apps pill with no apps) is not part of the window.
                    continue;
                }

                if (element.ActualWidth <= 0 || element.ActualHeight <= 0)
                {
                    // Not laid out yet; the next layout pass cuts.
                    return;
                }

                Windows.Foundation.Rect bounds = element.TransformToVisual(Root)
                    .TransformBounds(new Windows.Foundation.Rect(0, 0, element.ActualWidth, element.ActualHeight));

                int left = (int)Math.Floor(bounds.Left * scale) - RegionSlackPx;
                int top = (int)Math.Floor(bounds.Top * scale) - RegionSlackPx;
                int right = (int)Math.Ceiling(bounds.Right * scale) + RegionSlackPx + 1;
                int bottom = (int)Math.Ceiling(bounds.Bottom * scale) + RegionSlackPx + 1;
                int ellipse = (int)Math.Round(((radiusDip * scale) + RegionSlackPx) * 2);

                rects.Add((left, top, right, bottom, ellipse));
                signature.Append(left).Append(',').Append(top).Append(',').Append(right).Append(',')
                    .Append(bottom).Append(',').Append(ellipse).Append(';');
            }

            string newSignature = signature.ToString();
            if (rects.Count == 0 || newSignature == _regionSignature)
            {
                return;
            }

            nint total = Gdi32.CreateRectRgn(0, 0, 0, 0);
            if (total == 0)
            {
                return;
            }

            foreach ((int left, int top, int right, int bottom, int ellipse) in rects)
            {
                nint shape = Gdi32.CreateRoundRectRgn(left, top, right, bottom, ellipse, ellipse);
                if (shape != 0)
                {
                    Gdi32.CombineRgn(total, total, shape, Gdi32.RGN_OR);
                    Gdi32.DeleteObject(shape);
                }
            }

            if (User32.SetWindowRgn(_hwnd, total, true) == 0)
            {
                // The system took no ownership, so the region is still ours to free.
                Gdi32.DeleteObject(total);
                Log.Warn("The bar's window region was refused by Windows.");
                return;
            }

            if (_regionSignature.Length == 0 && !_regionLogged)
            {
                Log.Info("Bar window cut to " + _shapes.Count + " segment(s).");
                _regionLogged = true;
            }

            _regionSignature = newSignature;
        }
        catch (Exception ex)
        {
            Log.Error("The bar's window region could not be updated.", ex);
        }
    }

    // ---------------------------------------------------------------- timers

    /// <summary>
    /// Every 2 seconds, always: put the bar back if something minimised, hid or moved it.
    /// Also polls the task list, but only when the shell hook is not working.
    /// </summary>
    private void OnHealTick()
    {
        if (_closing)
        {
            return;
        }

        try
        {
            if (_fixedDisplay is null && _host.Tasks.UsesPolling)
            {
                _host.Tasks.Refresh();
            }

            if (!IsDragging && _dragLayer is { IsShown: true } layer)
            {
                // Never left over a strip of the screen after a drag.
                Log.Warn("Bar drag: the drag layer was still shown with no drag running; hiding it.");
                layer.HideLayer();
            }

            if (_slide != SlideState.Shown || _fullscreenApp || IsDragging)
            {
                if (_host.HasMonitorPlacement && (_slide == SlideState.Hidden || _fullscreenApp))
                {
                    ApplyPlacement(forceReservation: false);
                }

                return;
            }

            ApplyPlacement(forceReservation: false);
            if (_fixedDisplay is not null && _barRect.Width <= 0)
            {
                return;
            }

            if (User32.IsIconic(_hwnd))
            {
                Log.Info("Self-heal: the bar was minimised; restoring it.");
                User32.ShowWindow(_hwnd, User32.SW_SHOWNOACTIVATE);
                if (User32.IsIconic(_hwnd))
                {
                    User32.ShowWindow(_hwnd, User32.SW_RESTORE);
                }
            }

            if (!User32.IsWindowVisible(_hwnd))
            {
                Log.Info("Self-heal: the bar was hidden; showing it.");
                User32.ShowWindow(_hwnd, User32.SW_SHOWNOACTIVATE);
            }

            // Something (a style or size change inside WinUI) can drop the window region.
            if (_shapes.Count > 0 && User32.GetWindowRgnBox(_hwnd, out _) == 0)
            {
                Log.Info("Self-heal: the bar's window region was gone; cutting it again.");
                _regionSignature = string.Empty;
                UpdateRegion();
            }

            User32.SetWindowPos(
                _hwnd,
                User32.HWND_TOPMOST,
                0,
                0,
                0,
                0,
                User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE);
        }
        catch (Exception ex)
        {
            Log.Error("Bar self-heal failed.", ex);
        }
    }

    /// <summary>
    /// Four times a second, always: keep Explorer's taskbar hidden and run auto-hide.
    /// Auto-hide: the bar slides away shortly after the pointer leaves it and slides back
    /// when the pointer touches the docked screen edge.
    /// </summary>
    private void OnFastTick()
    {
        if (_closing)
        {
            return;
        }

        try
        {
            if (_fixedDisplay is null)
            {
                ExplorerTaskbar.EnsureHidden();
            }
            else if (_barRect.Width <= 0)
            {
                return;
            }

            CheckFullScreen();
            NoteCoveringFrontWindow();
            if (_fullscreenApp)
            {
                return;
            }

            WatchBarVisibility();

            long now = Environment.TickCount64;

            if (!_host.Settings.Current.AutoHideBar)
            {
                if (IsAutoHidden)
                {
                    Reveal();
                }

                return;
            }

            if (!User32.GetCursorPos(out POINT cursor))
            {
                return;
            }

            bool top = _host.Settings.Current.DockEdge == DockEdge.Top;
            bool withinMonitorSides = cursor.X >= _monitor.Left && cursor.X < _monitor.Right;
            bool atEdge = withinMonitorSides && (top
                ? cursor.Y <= _monitor.Top + RevealZonePx - 1 && cursor.Y >= _monitor.Top
                : cursor.Y >= _monitor.Bottom - RevealZonePx && cursor.Y < _monitor.Bottom);

            if (IsAutoHidden)
            {
                if (atEdge)
                {
                    Log.Info("Auto-hide: pointer at the edge (" + cursor.X + ", " + cursor.Y + "); sliding in.");
                    Reveal();
                }

                return;
            }

            bool overBar = _barRect.Contains(cursor, HoverSlackPx);
            bool startOpen = _host.IsPopupBar(this) && _host.StartMenu?.IsOpen == true;
            if (overBar || atEdge || _menuOpen || startOpen || _host.PreviewShownOn(this) || _typing || IsDragging || _host.Custom.IsOn)
            {
                if (now > _lastInsideTick)
                {
                    _lastInsideTick = now;
                }

                return;
            }

            if (now - _lastInsideTick > AutoHideDelayMs)
            {
                Log.Info(
                    "Auto-hide: pointer away (" + cursor.X + ", " + cursor.Y + "; bar " + _barRect.Left + "," + _barRect.Top
                    + " to " + _barRect.Right + "," + _barRect.Bottom + "; screen bottom " + _monitor.Bottom + "); sliding out.");
                BeginHide();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Bar auto-hide failed.", ex);
        }
    }

    // ---------------------------------------------------------------- auto-hide slide

    /// <summary>
    /// Slides the bar's content out of its window (Composition, no window resizing), then
    /// hides the window.
    /// </summary>
    private void BeginHide()
    {
        if (IsAutoHidden)
        {
            return;
        }

        if (_host.PreviewShownOn(this))
        {
            _host.HidePreview();
        }

        _slide = SlideState.Hiding;
        AnimateSlide(SlideOutOffset(), () =>
        {
            if (_slide == SlideState.Hiding)
            {
                User32.ShowWindow(_hwnd, User32.SW_HIDE);
                _slide = SlideState.Hidden;
            }
        });
    }

    /// <summary>Shows the window with the content just out of view, then slides it in.</summary>
    private void Reveal()
    {
        if (_slide is SlideState.Shown or SlideState.Showing || (_fixedDisplay is not null && _barRect.Width <= 0))
        {
            return;
        }

        bool wasHidden = _slide == SlideState.Hidden;
        _slide = SlideState.Showing;
        _lastInsideTick = Environment.TickCount64;

        if (wasHidden)
        {
            SetSlide(SlideOutOffset());
            User32.ShowWindow(_hwnd, User32.SW_SHOWNOACTIVATE);
            ApplyPlacement(forceReservation: false);
        }

        AnimateSlide(0f, () =>
        {
            if (_slide == SlideState.Showing)
            {
                _slide = SlideState.Shown;
            }
        });
    }

    /// <summary>How far the content moves to leave the window: down for a bottom bar, up for a top bar.</summary>
    private float SlideOutOffset()
    {
        float distance = (float)(BarHeightDip() + PillInsetDip);
        return _host.Settings.Current.DockEdge == DockEdge.Top ? -distance : distance;
    }

    private void SetSlide(float offset)
    {
        Visual visual = ElementCompositionPreview.GetElementVisual(Root);
        visual.StopAnimation("Translation.Y");
        visual.Properties.InsertVector3("Translation", new Vector3(0f, offset, 0f));
    }

    private void AnimateSlide(float to, Action completed)
    {
        // Animations turned off (here or in Windows): the bar simply appears or goes.
        if (!Motion.IsOn(_host.Settings.Current))
        {
            SetSlide(to);
            completed();
            return;
        }

        try
        {
            Visual visual = ElementCompositionPreview.GetElementVisual(Root);
            Compositor compositor = visual.Compositor;

            ScalarKeyFrameAnimation animation = compositor.CreateScalarKeyFrameAnimation();
            animation.InsertKeyFrame(
                1f,
                to,
                compositor.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1f)));
            animation.Duration = TimeSpan.FromMilliseconds(SlideMs);

            CompositionScopedBatch batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            visual.StartAnimation("Translation.Y", animation);
            batch.End();

            // Also raised when a newer animation replaces this one; the state checks in the
            // callbacks make that harmless.
            batch.Completed += (_, _) => DispatcherQueue.TryEnqueue(() => completed());
        }
        catch (Exception ex)
        {
            // No animation: jump straight to the end state.
            Log.Warn("The bar slide could not be animated.", ex);
            SetSlide(to);
            completed();
        }
    }

    // ---------------------------------------------------------------- window messages

    private bool OnWindowMessage(uint message, nint wParam, nint lParam, out nint result)
    {
        result = 0;
        if (_closing)
        {
            return false;
        }

        if (_shellHookMessage != 0 && message == _shellHookMessage)
        {
            _host.Tasks.OnShellHookMessage(wParam, lParam);
            return false;
        }

        switch (message)
        {
            case User32.WM_ERASEBKGND:
                // Erase to black: under Windows alpha, black with zero alpha is see-through.
                if (User32.GetClientRect(_hwnd, out RECT client))
                {
                    User32.FillRect(wParam, ref client, Gdi32.GetStockObject(Gdi32.BLACK_BRUSH));
                    result = 1;
                    return true;
                }

                return false;

            case AppBarCallbackMessage:
                OnAppBarCallback((uint)wParam, lParam);
                return true;

            case User32.WM_DISPLAYCHANGE:
                QueuePlacement(forceReservation: true);
                if (_fixedDisplay is null)
                {
                    _host.QueueDisplayCopies();
                }
                if (_host.HasMonitorPlacement)
                {
                    _host.QueueCornerLayout();
                }

                return false;

            case User32.WM_DPICHANGED:
                QueuePlacement(forceReservation: true);
                return false;

            case User32.WM_SETTINGCHANGE:
                if (wParam == (nint)User32.SPI_SETWORKAREA)
                {
                    QueuePlacement(forceReservation: false);
                }

                return false;

            case User32.WM_ENDSESSION:
                if (wParam != 0 && _fixedDisplay is null)
                {
                    // Signing out or shutting down: nobody gets another chance to put the taskbar back.
                    ExplorerTaskbar.Restore();
                }

                return false;

            case User32.WM_SYSCOMMAND:
                // Swallow minimise requests; the bar is never meant to be minimised.
                return ((long)wParam & 0xFFF0) == User32.SC_MINIMIZE;

            case User32.WM_SIZE:
                if (wParam == (nint)User32.SIZE_MINIMIZED)
                {
                    DispatcherQueue.TryEnqueue(OnHealTick);
                }

                return false;
        }

        return false;
    }

    private void OnAppBarCallback(uint notification, nint lParam)
    {
        switch (notification)
        {
            case Shell32.ABN_POSCHANGED:
                // Another app bar or the work area changed. Ignore the echo of our own change.
                if (_appBar is not null && !_appBar.ChangedJustNow)
                {
                    QueuePlacement(forceReservation: true);
                }

                break;

            case Shell32.ABN_FULLSCREENAPP:
                // Windows' own signal also fires for full-screen overlays (screen recorders,
                // capture tools). Only use it as a hint to check the front window now.
                DispatcherQueue.TryEnqueue(CheckFullScreen);
                break;
        }
    }

    /// <summary>
    /// Steps the bar aside while a real full-screen app is in front (a game, a video, a browser
    /// in F11), and brings it back afterwards. Runs four times a second.
    /// </summary>
    private void CheckFullScreen()
    {
        if (_closing)
        {
            return;
        }

        string what = string.Empty;
        bool fullScreen = _monitor.Width > 0 && IsFrontWindowFullScreen(_monitor, out what);
        if (fullScreen == _fullscreenApp)
        {
            return;
        }

        _fullscreenApp = fullScreen;
        if (_fixedDisplay is null)
        {
            _host.NoteFullScreen(fullScreen);
        }
        else
        {
            _host.QueueCornerLayout();
        }
        if (fullScreen)
        {
            Log.Info("Full-screen app in front (" + what + "); the bar steps aside.");
            User32.ShowWindow(_hwnd, User32.SW_HIDE);
        }
        else
        {
            Log.Info("Full-screen app gone; the bar is back.");
            if (_slide != SlideState.Hidden && (_fixedDisplay is null || _barRect.Width > 0))
            {
                User32.ShowWindow(_hwnd, User32.SW_SHOWNOACTIVATE);
                ApplyPlacement(forceReservation: false);
            }
        }
    }

    /// <summary>
    /// A window counts as full-screen only when it covers the whole screen the bar is on and is
    /// a real app window: not the desktop, not one of Machitan's own windows, not a maximised
    /// window with a frame (a maximised window keeps its title bar and border; a full-screen
    /// window is borderless, and a capture overlay can keep its frame style without showing a
    /// title bar), not hidden by the system, and not a click-through overlay. Capture tools put up
    /// full-screen overlays; they count when they take input (the Snipping Tool's capture overlay
    /// does), and not when they are click-through. The front window is checked first; a topmost
    /// overlay that never takes the focus (so the front window is the app underneath it) is
    /// checked next, front to back, so a capture overlay still counts.
    /// </summary>
    internal static bool IsFrontWindowFullScreen(RECT monitor, out string what)
    {
        what = string.Empty;

        nint front = User32.GetForegroundWindow();
        if (front != 0 && IsFullScreenWindow(front, monitor, out what))
        {
            return true;
        }

        // A capture overlay sits on top of the screen without ever taking the focus, so the
        // front window is the app underneath it. Walk the windows front to back and take the
        // first one that covers the screen; the overlay is topmost, so it is near the front.
        int checkedCount = 0;
        foreach (nint hwnd in WindowInfo.EnumerateTopLevel())
        {
            if (hwnd == 0 || hwnd == front)
            {
                continue;
            }

            if (IsFullScreenWindow(hwnd, monitor, out what))
            {
                return true;
            }

            if (++checkedCount >= 16)
            {
                break;
            }
        }

        what = string.Empty;
        return false;
    }

    /// <summary>
    /// True when the window is a real full-screen app window. The screen cover is checked first,
    /// so most windows are turned away after one rectangle read; the process, class and style are
    /// only read for a window that covers the screen.
    /// </summary>
    private static bool IsFullScreenWindow(nint hwnd, RECT monitor, out string what)
    {
        what = string.Empty;

        if (!User32.IsWindowVisible(hwnd)
            || !User32.GetWindowRect(hwnd, out RECT rect)
            || rect.Left > monitor.Left
            || rect.Top > monitor.Top
            || rect.Right < monitor.Right
            || rect.Bottom < monitor.Bottom
            || WindowInfo.IsCloaked(hwnd))
        {
            return false;
        }

        User32.GetWindowThreadProcessId(hwnd, out uint processId);

        // Machitan's own windows are not a full-screen app (the shell does not hide itself).
        if (processId == (uint)Environment.ProcessId)
        {
            return false;
        }

        // A click-through overlay lets the user work underneath; it must not hide the bar.
        long exStyle = User32.GetWindowLongPtrW(hwnd, User32.GWL_EXSTYLE);
        if ((exStyle & User32.WS_EX_TRANSPARENT) != 0)
        {
            return false;
        }

        string className = WindowInfo.GetClassName(hwnd);
        switch (className)
        {
            case "Progman":
            case "WorkerW":
            case "Shell_TrayWnd":
            case "Shell_SecondaryTrayWnd":
            case "XamlExplorerHostIslandWindow":
                return false;
        }

        // A maximised window with a frame (a title bar, a resizable border) is a normal
        // window, not full-screen. But a frame alone does not turn a window away: a full-screen
        // window can report as maximised while being borderless, and a capture overlay can keep
        // its frame style without showing a title bar (the Snipping Tool's overlay is framed
        // but not maximised). So only a maximised window with a frame is turned away.
        long style = User32.GetWindowLongPtrW(hwnd, User32.GWL_STYLE);
        if (User32.IsZoomed(hwnd) && (style & (User32.WS_CAPTION | User32.WS_THICKFRAME)) != 0)
        {
            return false;
        }

        string? path = WindowInfo.GetProcessPath(processId);
        what = (path is null ? "unknown app" : System.IO.Path.GetFileName(path)) + ", window class " + className;
        return true;
    }

    /// <summary>
    /// Diagnostics: when a window that covers the whole screen comes to the front but is not
    /// treated as full-screen (an overlay), log what it is, once per window.
    /// </summary>
    private void NoteCoveringFrontWindow()
    {
        nint front = User32.GetForegroundWindow();
        if (front == 0 || front == _lastNotedFront || front == _hwnd)
        {
            return;
        }

        _lastNotedFront = front;
        string frontClass = WindowInfo.GetClassName(front);
        if (frontClass is "Progman" or "WorkerW")
        {
            // The desktop itself always covers the screen; not worth a log line.
            return;
        }

        if (_fullscreenApp
            || !User32.GetWindowRect(front, out RECT rect)
            || rect.Left > _monitor.Left
            || rect.Top > _monitor.Top
            || rect.Right < _monitor.Right
            || rect.Bottom < _monitor.Bottom)
        {
            return;
        }

        Log.Info("Window covering the screen came to the front, not treated as full-screen: " + DescribeWindow(front) + ".");
    }

    /// <summary>
    /// The bar should be on screen right now (not auto-hidden, no full-screen app). If it is not
    /// visible, is minimised, or is hidden by the system, log what is in front and put it back.
    /// Logs only when the problem changes, so a stuck state is one line, not four a second.
    /// </summary>
    private void WatchBarVisibility()
    {
        if (_slide != SlideState.Shown)
        {
            _lastVisibilityProblem = string.Empty;
            return;
        }

        bool visible = User32.IsWindowVisible(_hwnd);
        bool minimized = User32.IsIconic(_hwnd);
        bool cloaked = WindowInfo.IsCloaked(_hwnd);

        string problem = !visible ? "not visible"
            : minimized ? "minimised"
            : cloaked ? "hidden by the system (cloaked)"
            : string.Empty;

        if (problem != _lastVisibilityProblem)
        {
            if (problem.Length > 0)
            {
                Log.Warn("The bar is " + problem + " although it should be shown. In front: "
                    + DescribeWindow(User32.GetForegroundWindow()) + ".");
            }
            else if (_lastVisibilityProblem.Length > 0)
            {
                Log.Info("The bar is shown again.");
            }

            _lastVisibilityProblem = problem;
        }

        if (!visible || minimized)
        {
            User32.ShowWindow(_hwnd, minimized ? User32.SW_RESTORE : User32.SW_SHOWNOACTIVATE);
            User32.SetWindowPos(
                _hwnd,
                User32.HWND_TOPMOST,
                0,
                0,
                0,
                0,
                User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE);
        }
    }

    /// <summary>For the log: the app's file name, window class, extended style, and state flags.</summary>
    private static string DescribeWindow(nint hwnd)
    {
        if (hwnd == 0)
        {
            return "nothing";
        }

        User32.GetWindowThreadProcessId(hwnd, out uint processId);
        string? path = WindowInfo.GetProcessPath(processId);
        long style = User32.GetWindowLongPtrW(hwnd, User32.GWL_STYLE);
        long exStyle = User32.GetWindowLongPtrW(hwnd, User32.GWL_EXSTYLE);

        return (path is null ? "unknown app" : System.IO.Path.GetFileName(path))
            + ", window class " + WindowInfo.GetClassName(hwnd)
            + ", style 0x" + style.ToString("X8")
            + ", extended style 0x" + exStyle.ToString("X8")
            + (User32.IsZoomed(hwnd) ? ", maximised" : string.Empty)
            + (WindowInfo.IsCloaked(hwnd) ? ", cloaked" : string.Empty);
    }

    private void QueuePlacement(bool forceReservation)
    {
        DispatcherQueue.TryEnqueue(() => ApplyPlacement(forceReservation));
    }

    /// <summary>The shell's top strip came, went or changed: the bar takes its place again.</summary>
    internal void RequestPlacement()
    {
        QueuePlacement(forceReservation: true);
    }

    /// <summary>
    /// Explorer's taskbar went away or came back: the strip's registration is dropped and taken
    /// again, so it lands with whoever answers AppBar messages now (AppBarLocal or Explorer).
    /// </summary>
    internal void RequestReRegistration()
    {
        _appBar?.Reregister();
        QueuePlacement(forceReservation: true);
    }

    // ---------------------------------------------------------------- pointer, menus, closing

    private void OnRootPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _barHovered = true;
        UpdateDesktopStrip();
    }

    private void OnRootPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _barHovered = false;
        _desktopNear = false;
        UpdateDesktopStrip();
    }

    private void OnRootPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        bool near = IsNearDesktopStrip(e);
        if (near != _desktopNear)
        {
            _desktopNear = near;
            UpdateDesktopStrip();
        }
    }

    /// <summary>The bar's own right-click menu: filled when it opens.</summary>
    private void OnMenuOpening(object? sender, object e)
    {
        if (sender is Microsoft.UI.Xaml.Controls.MenuFlyout menu)
        {
            FillBarMenu(menu);
        }

        NoteMenuOpening();
    }

    /// <summary>Any bar menu (the bar's own or an app's) is opening.</summary>
    private void NoteMenuOpening()
    {
        _menuOpen = true;
        Log.Info("Bar menu opened.");

        // As on Windows' taskbar: a right-click on the bar closes Start.
        if (_host.StartMenu is { IsOpen: true } start)
        {
            start.HideMenu();
        }

        // The bar never takes focus by itself. Take it for the menu, so that a click
        // anywhere else closes the menu again.
        User32.SetForegroundWindow(_hwnd);
    }

    private void OnMenuClosed(object? sender, object e)
    {
        _menuOpen = false;
        _lastInsideTick = Environment.TickCount64;
    }

    private void OnSettingsClicked(object sender, RoutedEventArgs e)
    {
        _host.OpenSettings();
    }

    /// <summary>
    /// The bar's own menu: Customize, Settings, Exit; in custom mode the black menu for the
    /// bubble under the pointer (Settings / Remove) and Done.
    /// </summary>
    private void FillBarMenu(Microsoft.UI.Xaml.Controls.MenuFlyout menu)
    {
        if (_host.Custom.IsOn)
        {
            CustomMenus.Fill(menu, _host.Custom, BubbleUnderCursor());
            return;
        }

        CustomMenus.MakeThemed(menu, _host.Settings.Current, IsDarkTheme());
        menu.Items.Clear();
        var customize = new Microsoft.UI.Xaml.Controls.MenuFlyoutItem { Text = Strings.BarCustomize };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(customize, Strings.BarCustomizeName);
        customize.Click += (_, _) => _host.Custom.Enter();
        var settings = new Microsoft.UI.Xaml.Controls.MenuFlyoutItem { Text = Strings.BarSettings };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(settings, Strings.FolderMachitan);
        settings.Click += OnSettingsClicked;
        var exit = new Microsoft.UI.Xaml.Controls.MenuFlyoutItem { Text = Strings.BarExit };
        exit.Click += OnExitClicked;
        menu.Items.Add(customize);
        menu.Items.Add(settings);
        menu.Items.Add(new Microsoft.UI.Xaml.Controls.MenuFlyoutSeparator());
        menu.Items.Add(exit);
    }

    /// <summary>In custom mode, a tap on a bubble's empty space picks the bubble.</summary>
    private void OnRootTapped(object sender, TappedRoutedEventArgs e)
    {
        if (_host.Custom.IsOn && !IsDragging)
        {
            _host.Custom.Select(BubbleUnderCursor());
        }
    }

    private void OnCustomChanged()
    {
        if (_closing)
        {
            return;
        }

        if (_host.Custom.IsOn)
        {
            // Ctrl+click picks belong to normal use; custom mode picks whole bubbles.
            ClearSelection();
            _host.HidePreview();
            if (IsAutoHidden)
            {
                QueuePlacement(forceReservation: false);
            }
        }
    }

    private void OnExitClicked(object sender, RoutedEventArgs e)
    {
        _host.Shutdown();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        if (!_closing)
        {
            if (_fixedDisplay is not null)
            {
                PrepareForExit(closeWindow: false);
                _host.QueueDisplayCopies();
                return;
            }

            // Closed by something other than our own shutdown path: leave cleanly anyway.
            Log.Warn("The bar window was closed from outside; shutting the shell down.");
            _host.Shutdown();
        }
    }
}
