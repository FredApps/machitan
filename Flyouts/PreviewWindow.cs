using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Machitan.Bar;
using Machitan.Config;
using Machitan.Core;
using Machitan.Interop;
using Machitan.Shell;
using Machitan.Visuals;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;

namespace Machitan.Flyouts;

/// <summary>
/// Window previews: hover a running app on the bar's dock and its windows show above the
/// button as live pictures (drawn by Windows through the DWM thumbnail API), each with the
/// app's name, the window's title and a close button. A click on a preview brings that
/// window back (restored if minimised). Pinned apps that are not running get none.
///
/// A window whose app is playing sound gets a volume row under its picture: a speaker,
/// a horizontal slider and the level, like KDE Plasma's thumbnail volume (Shell/AppAudio.cs
/// finds the app's audio session by its process).
///
/// It never takes the keyboard from the app in use. It opens about 0.4 s after the pointer
/// rests on a button, follows the pointer from button to button at once, stays while the
/// pointer is over it, and goes about 0.3 s after the pointer leaves both.
/// The cards are made once and reused, so hovering around builds nothing new.
///
/// List (Settings > Taskbar > Show previews as): instead of pictures, one box with a row per
/// window (the app's icon, the window's title, a close button), like Windows' list previews.
/// Pointing, peeking and clicking work the same.
///
/// Peek: resting on a card for about 0.3 s shows its window in place, as Windows' taskbar
/// does: Windows' own peek (Shell/LivePeek.cs) draws that window and turns every other
/// window see-through, without moving, activating or restoring anything (a minimised window
/// shows as it last looked), so ending the peek puts nothing back. Moving to another card
/// switches at once; a click keeps the window in front for real. A window whose app asked
/// for no peek (DWMWA_DISALLOW_PEEK) is not peeked at, as on Windows' taskbar.
/// When Windows refuses its own peek, Machitan peeks its own way: the window is brought to
/// the front for a moment (shown without activating if it was minimised), without taking the
/// keyboard, and moving away puts it back exactly where it was (behind the same window, or
/// minimised again). Windows does not let a background program simply move another app's
/// window in front of the active one, so for that moment the window is made always-on-top
/// (the bar and this preview are raised above it again), and that is always undone.
/// </summary>
public sealed partial class PreviewWindow : FlyoutWindow
{
    private const int MaxCards = 8;
    private const int MaxRows = 12;
    private const double ListWidthDip = 300;
    private const double RowHeightDip = 36;
    private const double RowSpacingDip = 2;
    private const double ListPadDip = 4;
    private const double ListMoreHeightDip = 28;
    private const double CardWidthDip = 232;
    private const double MinCardWidthDip = 160;
    private const double MoreCardWidthDip = 96;
    private const double CardPadDip = 8;
    private const double HeaderHeightDip = 36;
    private const double PictureGapDip = 6;
    private const double VolumeRowHeightDip = 32;
    private const double VolumeGapDip = 4;
    private const int VolumeGlyph = 0xE767;
    private const int MutedGlyph = 0xE74F;
    private const double CardSpacingDip = 8;
    private const double CardRadius = Radii.Large;
    private const double ScreenMarginDip = 8;
    private const double PictureAspect = 0.6;

    private const int ShowDelayMs = 400;
    private const int HideDelayMs = 300;
    private const int PeekDelayMs = 300;

    /// <summary>Moving from one card to the next: the gap between them does not end a peek.</summary>
    private const int PeekEndGraceMs = 120;
    private const int CloseGlyph = 0xE8BB;

    private readonly StackPanel _strip;
    private readonly List<Card> _cards = new();
    private readonly Grid _listBox;
    private readonly List<ListRow> _rows = new();
    private readonly TextBlock _listMore;
    private readonly Grid _moreBox;
    private readonly TextBlock _moreText;
    private readonly DispatcherQueueTimer _showTimer;
    private readonly DispatcherQueueTimer _hideTimer;
    private readonly DispatcherQueueTimer _peekTimer;
    private readonly DispatcherQueueTimer _peekEndTimer;

    private DockItem? _pendingItem;
    private RECT _pendingButton;
    private string? _groupKey;
    private RECT _button;
    internal BarWindow? AnchorBar { get; private set; }
    private bool _pointerInside;
    private string _pictureSignature = string.Empty;
    private bool _listShown;

    private nint _peekCandidate;
    private nint _peekWindow;
    private bool _peekWasMinimized;
    private nint _peekWasBehind;
    private bool _peekMadeTopmost;
    private bool _peekLogged;

    /// <summary>The peek shown now is Windows' own (nothing to put back).</summary>
    private bool _peekLive;

    internal PreviewWindow(ShellHost host)
        : base(host, "Window preview", takesFocus: false)
    {
        _strip = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = CardSpacingDip,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        Root.Children.Add(_strip);

        for (int i = 0; i < MaxCards; i++)
        {
            var card = new Card(this);
            card.Box = MakeBox(card.Content, CardRadius);
            card.Box.Visibility = Visibility.Collapsed;
            _strip.Children.Add(card.Box);
            _cards.Add(card);
        }

        _moreText = new TextBlock
        {
            FontSize = 13,
            Opacity = 0.85,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(CardPadDip),
        };
        Grid moreBox = MakeBox(_moreText, CardRadius);
        moreBox.Visibility = Visibility.Collapsed;
        _strip.Children.Add(moreBox);
        _moreBox = moreBox;

        // List style: one box, a row per window.
        var list = new StackPanel { Spacing = RowSpacingDip, Padding = new Thickness(ListPadDip) };
        for (int i = 0; i < MaxRows; i++)
        {
            var row = new ListRow(this);
            _rows.Add(row);
            list.Children.Add(row.Content);
        }

        _listMore = new TextBlock
        {
            FontSize = 12,
            Opacity = 0.75,
            Height = ListMoreHeightDip,
            Padding = new Thickness(12, 6, 12, 0),
            Visibility = Visibility.Collapsed,
        };
        list.Children.Add(_listMore);
        _listBox = MakeBox(list, CardRadius);
        _listBox.HorizontalAlignment = HorizontalAlignment.Left;
        _listBox.VerticalAlignment = VerticalAlignment.Top;
        _listBox.Visibility = Visibility.Collapsed;
        Root.Children.Add(_listBox);

        Root.LayoutUpdated += (_, _) => UpdatePictures();

        _showTimer = DispatcherQueue.CreateTimer();
        _showTimer.Interval = TimeSpan.FromMilliseconds(ShowDelayMs);
        _showTimer.IsRepeating = false;
        _showTimer.Tick += (_, _) =>
        {
            if (_pendingItem is not null)
            {
                Show(_pendingItem.Group?.Key, _pendingButton);
            }
        };

        _hideTimer = DispatcherQueue.CreateTimer();
        _hideTimer.Interval = TimeSpan.FromMilliseconds(HideDelayMs);
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) =>
        {
            if (!_pointerInside)
            {
                HideFlyout();
            }
        };

        _peekTimer = DispatcherQueue.CreateTimer();
        _peekTimer.Interval = TimeSpan.FromMilliseconds(PeekDelayMs);
        _peekTimer.IsRepeating = false;
        _peekTimer.Tick += (_, _) =>
        {
            if (IsOpen && _peekCandidate != 0)
            {
                StartPeek(_peekCandidate);
            }
        };

        _peekEndTimer = DispatcherQueue.CreateTimer();
        _peekEndTimer.Interval = TimeSpan.FromMilliseconds(PeekEndGraceMs);
        _peekEndTimer.IsRepeating = false;
        _peekEndTimer.Tick += (_, _) => EndPeek(putBack: true);

        // After the timers exist: these use them.
        Root.PointerEntered += (_, _) =>
        {
            _pointerInside = true;
            _hideTimer.Stop();
        };
        Root.PointerExited += (_, _) =>
        {
            _pointerInside = false;
            RestartHideTimer();
        };

        Host.Tasks.Changed += OnTasksChanged;
        Closed += (_, _) =>
        {
            Host.Tasks.Changed -= OnTasksChanged;
            EndPeek(putBack: true);
            ReleasePictures();
        };
    }

    /// <summary>The pointer rests on a dock button (its place on screen in physical pixels).</summary>
    internal void HoverStart(BarWindow bar, DockItem item, RECT button)
    {
        _hideTimer.Stop();
        if (item.Group is null || item.Group.Windows.Count == 0)
        {
            // Pinned but not running: no preview, and an open one for another app goes.
            _showTimer.Stop();
            _pendingItem = null;
            HideFlyout();
            return;
        }

        _pendingItem = item;
        _pendingButton = button;
        AnchorBar = bar;
        if (IsOpen)
        {
            // Back on the same app's button: keep what is showing. Another app: switch now.
            if (!string.Equals(_groupKey, item.Group.Key, StringComparison.OrdinalIgnoreCase) || !_button.SameAs(button))
            {
                Show(item.Group.Key, button);
            }

            return;
        }

        _showTimer.Stop();
        _showTimer.Start();
    }

    /// <summary>The pointer left the dock button.</summary>
    internal void HoverEnd()
    {
        _showTimer.Stop();
        _pendingItem = null;
        if (IsOpen)
        {
            RestartHideTimer();
        }
        else
        {
            AnchorBar = null;
        }
    }

    private protected override void OnHiding()
    {
        _showTimer.Stop();
        _hideTimer.Stop();
        _peekTimer.Stop();
        _peekEndTimer.Stop();
        _peekCandidate = 0;
        EndPeek(putBack: true);
        _pointerInside = false;
        _groupKey = null;
        AnchorBar = null;
        ReleasePictures();
    }

    /// <summary>The pointer rests on a card or a list row (its window).</summary>
    private void OnWindowEntered(nint window)
    {
        _peekEndTimer.Stop();
        if (window == 0)
        {
            return;
        }

        if (_peekWindow == window)
        {
            return;
        }

        if (_peekWindow != 0)
        {
            // Already peeking: switch to this window at once.
            EndPeek(putBack: true);
            StartPeek(window);
            return;
        }

        _peekCandidate = window;
        _peekTimer.Stop();
        _peekTimer.Start();
    }

    /// <summary>The pointer left a card or a list row.</summary>
    private void OnCardExited()
    {
        _peekTimer.Stop();
        _peekCandidate = 0;
        if (_peekWindow != 0)
        {
            _peekEndTimer.Stop();
            _peekEndTimer.Start();
        }
    }

    /// <summary>Brings a window to the front for a moment, without taking the keyboard; remembers where it was.</summary>
    private void StartPeek(nint window)
    {
        _peekTimer.Stop();
        _peekCandidate = 0;
        if (!User32.IsWindow(window))
        {
            return;
        }

        if (User32.IsHungAppWindow(window))
        {
            // Its app is not answering; moving it could make Machitan wait too.
            return;
        }

        if (Dwmapi.DwmGetWindowAttribute(window, Dwmapi.DWMWA_DISALLOW_PEEK, out int disallowed, sizeof(int)) == 0
            && disallowed != 0)
        {
            // Its app asked Windows not to peek at it; Windows' taskbar does not either.
            return;
        }

        // Windows' own peek first: nothing is moved, so there is nothing to put back.
        if (LivePeek.Start(window, Hwnd, desktop: false, "a window from the previews"))
        {
            _peekWindow = window;
            _peekLive = true;
            return;
        }

        _peekLive = false;
        _peekWasMinimized = User32.IsIconic(window);
        _peekWasBehind = User32.GetWindow(window, User32.GW_HWNDPREV);
        _peekMadeTopmost = (User32.GetWindowLongPtrW(window, User32.GWL_EXSTYLE) & User32.WS_EX_TOPMOST) == 0;
        _peekWindow = window;

        if (_peekWasMinimized)
        {
            User32.ShowWindow(window, User32.SW_SHOWNOACTIVATE);
        }

        const uint Keep = User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER;
        bool moved = User32.SetWindowPos(window, _peekMadeTopmost ? User32.HWND_TOPMOST : User32.HWND_TOP, 0, 0, 0, 0, Keep);

        // The bar and this preview stay above the window being peeked at.
        nint bar = Host.BarHandle;
        if (bar != 0)
        {
            User32.SetWindowPos(bar, User32.HWND_TOPMOST, 0, 0, 0, 0, Keep);
        }

        User32.SetWindowPos(Hwnd, User32.HWND_TOPMOST, 0, 0, 0, 0, Keep);

        if (!_peekLogged)
        {
            _peekLogged = true;
            Log.Info(moved
                ? "Peek: a window was brought forward for the first time this run (" + WindowInfo.GetTitle(window) + ")."
                : "Peek: Windows did not let the window come forward (error " + System.Runtime.InteropServices.Marshal.GetLastSystemError() + ").");
        }
    }

    /// <summary>
    /// Ends a peek. With <paramref name="putBack"/>, the window goes back: minimised again, or
    /// right behind the window that was in front of it. Without, it simply stays (a click).
    /// </summary>
    private void EndPeek(bool putBack)
    {
        _peekEndTimer.Stop();
        nint window = _peekWindow;
        if (window == 0)
        {
            return;
        }

        _peekWindow = 0;
        if (_peekLive)
        {
            // Windows' own peek moved nothing; a click then brings the window in front itself.
            _peekLive = false;
            LivePeek.End();
            return;
        }

        if (!User32.IsWindow(window))
        {
            return;
        }

        const uint Keep = User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER;
        if (_peekMadeTopmost)
        {
            // Always undone, also after a click: the window must not stay always-on-top.
            // It lands at the front of the normal windows.
            User32.SetWindowPos(window, User32.HWND_NOTOPMOST, 0, 0, 0, 0, Keep);
            _peekMadeTopmost = false;
        }

        if (!putBack)
        {
            return;
        }

        if (_peekWasMinimized)
        {
            User32.ShowWindow(window, User32.SW_SHOWMINNOACTIVE);
            return;
        }

        // Behind the window that was in front of it. When that one is always-on-top (or gone),
        // this window was already the front-most normal window, so there is nothing to undo.
        nint behind = _peekWasBehind;
        if (behind == 0 || !User32.IsWindow(behind)
            || (User32.GetWindowLongPtrW(behind, User32.GWL_EXSTYLE) & User32.WS_EX_TOPMOST) != 0)
        {
            return;
        }

        User32.SetWindowPos(window, behind, 0, 0, 0, 0, Keep);
    }

    private void RestartHideTimer()
    {
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    /// <summary>Windows closed, opened or renamed while the preview is open.</summary>
    private void OnTasksChanged()
    {
        if (!IsOpen || _groupKey is null)
        {
            return;
        }

        (TaskGroup? group, _) = Find(_groupKey);
        if (group is null || group.Windows.Count == 0)
        {
            HideFlyout();
            return;
        }

        // Same windows: only the titles may have changed. Otherwise lay the cards out again.
        List<TaskWindow> windows = Ordered(group);
        if (_listShown)
        {
            UpdateList(windows);
            return;
        }

        bool same = true;
        int shown = 0;
        foreach (Card card in _cards)
        {
            if (card.Box.Visibility == Visibility.Visible)
            {
                if (shown >= windows.Count || windows[shown].Handle != card.Window)
                {
                    same = false;
                    break;
                }

                card.Title.Text = windows[shown].Title;
                shown++;
            }
        }

        if (!same || (shown < windows.Count && _moreBox.Visibility != Visibility.Visible))
        {
            Show(_groupKey, _button);
        }
    }

    /// <summary>Fills the cards for one app's windows and places the strip above (or below) the button.</summary>
    private void Show(string? groupKey, RECT button)
    {
        if (groupKey is null)
        {
            return;
        }

        (TaskGroup? group, DockItem? item) = Find(groupKey);
        if (group is null || item is null || group.Windows.Count == 0)
        {
            HideFlyout();
            return;
        }

        _groupKey = groupKey;
        _button = button;
        ReleasePictures();

        List<TaskWindow> windows = Ordered(group);
        if (Host.Settings.Current.PreviewStyle == PreviewStyle.List)
        {
            ShowList(windows, item, button);
            return;
        }

        _listShown = false;
        _listBox.Visibility = Visibility.Collapsed;
        _strip.Visibility = Visibility.Visible;
        double scale = ScaleForWindow(AnchorBar?.Handle ?? 0);
        RectInt32 screen = PopupPlacement.ScreenOf(button);
        double room = (screen.Width / scale) - (2 * ScreenMarginDip) - (2 * PadDip);

        // As wide as possible, down to a minimum; past that, a "+N more" card.
        int count = windows.Count;
        double cardWidth = CardWidthDip;
        double needed = (count * CardWidthDip) + ((count - 1) * CardSpacingDip);
        if (needed > room)
        {
            cardWidth = Math.Max(MinCardWidthDip, (room - ((count - 1) * CardSpacingDip)) / count);
        }

        int shown = Math.Min(count, MaxCards);
        if ((shown * cardWidth) + ((shown - 1) * CardSpacingDip) > room || count > MaxCards)
        {
            int fit = (int)Math.Floor((room - MoreCardWidthDip) / (cardWidth + CardSpacingDip));
            shown = Math.Clamp(fit, 1, MaxCards);
        }

        bool more = shown < count;

        // A volume row under the picture, for windows whose app is playing sound: when
        // any shown window has one, every card is taller by that row, so the strip stays even.
        bool anyVolume = false;
        for (int i = 0; i < shown; i++)
        {
            if (AppAudio.TryGetVolume(windows[i].ProcessId, out _, out _))
            {
                anyVolume = true;
                break;
            }
        }

        double pictureHeight = Math.Round((cardWidth - (2 * CardPadDip)) * PictureAspect);
        double cardHeight = (2 * CardPadDip) + HeaderHeightDip + PictureGapDip + pictureHeight
            + (anyVolume ? VolumeGapDip + VolumeRowHeightDip : 0);
        int iconPixels = IconService.PickSize((int)Math.Ceiling(16 * scale));
        ImageSource? icon = Host.Icons.GetIcon(item, iconPixels);

        for (int i = 0; i < _cards.Count; i++)
        {
            Card card = _cards[i];
            if (i < shown)
            {
                card.Bind(windows[i], item.DisplayName, icon, cardWidth, cardHeight, pictureHeight);
                card.Picture = Register(windows[i].Handle);
                card.Box.Visibility = Visibility.Visible;
            }
            else
            {
                card.Window = 0;
                card.Box.Visibility = Visibility.Collapsed;
            }
        }

        if (more)
        {
            int rest = count - shown;
            _moreText.Text = Fmt.F(rest == 1 ? Strings.PreviewMoreOne : Strings.PreviewMoreMany, rest);
            _moreBox.Width = MoreCardWidthDip;
            _moreBox.Height = cardHeight;
            _moreBox.Visibility = Visibility.Visible;
        }
        else
        {
            _moreBox.Visibility = Visibility.Collapsed;
        }

        double contentWidth = (shown * cardWidth) + ((shown - 1) * CardSpacingDip) + (more ? CardSpacingDip + MoreCardWidthDip : 0);
        _pictureSignature = string.Empty;
        PlaceAbove(button, contentWidth, cardHeight);
    }

    /// <summary>The list style: one row per window (up to MaxRows, then "+N more").</summary>
    private void ShowList(List<TaskWindow> windows, DockItem item, RECT button)
    {
        _listShown = true;
        _strip.Visibility = Visibility.Collapsed;
        foreach (Card card in _cards)
        {
            card.Window = 0;
            card.Box.Visibility = Visibility.Collapsed;
        }

        _moreBox.Visibility = Visibility.Collapsed;

        int iconPixels = IconService.PickSize((int)Math.Ceiling(16 * Scale()));
        ImageSource? icon = Host.Icons.GetIcon(item, iconPixels);
        int shown = Math.Min(windows.Count, MaxRows);
        for (int i = 0; i < _rows.Count; i++)
        {
            if (i < shown)
            {
                _rows[i].Bind(windows[i], item.DisplayName, icon);
            }
            else
            {
                _rows[i].Clear();
            }
        }

        int rest = windows.Count - shown;
        _listMore.Text = rest > 0
            ? Fmt.F(rest == 1 ? Strings.PreviewMoreOne : Strings.PreviewMoreMany, rest)
            : string.Empty;
        _listMore.Visibility = rest > 0 ? Visibility.Visible : Visibility.Collapsed;

        double height = (2 * ListPadDip) + (shown * RowHeightDip) + ((shown - 1) * RowSpacingDip)
            + (rest > 0 ? RowSpacingDip + ListMoreHeightDip : 0);
        _listBox.Width = ListWidthDip;
        _listBox.Height = height;
        _listBox.Visibility = Visibility.Visible;
        PlaceAbove(button, ListWidthDip, height);
    }

    /// <summary>Windows changed while the list shows: new titles in place, or the list laid out again.</summary>
    private void UpdateList(List<TaskWindow> windows)
    {
        int shown = 0;
        foreach (ListRow row in _rows)
        {
            if (row.Window == 0)
            {
                break;
            }

            if (shown >= windows.Count || windows[shown].Handle != row.Window)
            {
                Show(_groupKey, _button);
                return;
            }

            row.SetTitle(windows[shown]);
            shown++;
        }

        if (shown != Math.Min(windows.Count, MaxRows) || (windows.Count > MaxRows) != (_listMore.Visibility == Visibility.Visible))
        {
            Show(_groupKey, _button);
        }
    }

    /// <summary>Puts the window (content of this size in DIP) above the button, or below it for a top bar, on the screen.</summary>
    private void PlaceAbove(RECT button, double contentWidth, double contentHeight)
    {
        double scale = ScaleForWindow(AnchorBar?.Handle ?? 0);
        RectInt32 screen = PopupPlacement.ScreenOf(button);
        int width = (int)Math.Round((contentWidth + (2 * PadDip)) * scale);
        int height = (int)Math.Round((contentHeight + (2 * PadDip)) * scale);
        int pad = (int)Math.Round(PadDip * scale);
        int gap = (int)Math.Round(GapToBarDip * scale);

        RECT bar = AnchorBar?.BarScreenRect ?? button;
        bool top = Host.Settings.Current.DockEdge == DockEdge.Top;
        int x = ((button.Left + button.Right) / 2) - (width / 2);
        int y = top ? bar.Bottom + gap - pad : bar.Top - gap - height + pad;
        int margin = (int)Math.Round(ScreenMarginDip * scale);
        int leftmost = screen.X + margin - pad;
        int rightmost = Math.Max(leftmost, screen.X + screen.Width - width - margin + pad);
        x = Math.Max(leftmost, Math.Min(x, rightmost));
        y = Math.Clamp(y, screen.Y, Math.Max(screen.Y, screen.Y + screen.Height - height));
        PresentAt(new RectInt32(x, y, width, height));
    }

    /// <summary>The app's task group and its dock item, by group key.</summary>
    private (TaskGroup? Group, DockItem? Item) Find(string groupKey)
    {
        foreach (DockItem item in DockModel.Build(Host.Pins.Pins, Host.Tasks.Groups))
        {
            if (item.Group is not null && string.Equals(item.Group.Key, groupKey, StringComparison.OrdinalIgnoreCase))
            {
                return (item.Group, item);
            }
        }

        return (null, null);
    }

    /// <summary>A steady order (by window handle), so cards do not swap places as windows take turns in front.</summary>
    private static List<TaskWindow> Ordered(TaskGroup group)
    {
        var windows = new List<TaskWindow>(group.Windows);
        windows.Sort((a, b) => a.Handle.CompareTo(b.Handle));
        return windows;
    }

    private nint Register(nint window)
    {
        int hr = Dwmapi.DwmRegisterThumbnail(Hwnd, window, out nint picture);
        return hr == 0 ? picture : 0;
    }

    private void ReleasePictures()
    {
        foreach (Card card in _cards)
        {
            if (card.Picture != 0)
            {
                Dwmapi.DwmUnregisterThumbnail(card.Picture);
                card.Picture = 0;
            }
        }

        _pictureSignature = string.Empty;
    }

    /// <summary>
    /// After each layout: tells Windows where each card's picture goes (physical pixels in this
    /// window), keeping the window's shape, never larger than the window itself.
    /// </summary>
    private void UpdatePictures()
    {
        if (!IsOpen || Root.XamlRoot is null)
        {
            return;
        }

        double scale = Root.XamlRoot.RasterizationScale;
        var signature = new StringBuilder();
        var updates = new List<(nint Picture, RECT Place)>();
        foreach (Card card in _cards)
        {
            if (card.Picture == 0 || card.Box.Visibility != Visibility.Visible || card.Area.ActualWidth <= 0)
            {
                continue;
            }

            Point origin = card.Area.TransformToVisual(Root).TransformPoint(new Point(0, 0));
            double areaLeft = origin.X * scale;
            double areaTop = origin.Y * scale;
            double areaWidth = card.Area.ActualWidth * scale;
            double areaHeight = card.Area.ActualHeight * scale;

            double width = areaWidth;
            double height = areaHeight;
            if (Dwmapi.DwmQueryThumbnailSourceSize(card.Picture, out SIZE source) == 0 && source.cx > 0 && source.cy > 0)
            {
                double fit = Math.Min(1.0, Math.Min(areaWidth / source.cx, areaHeight / source.cy));
                width = source.cx * fit;
                height = source.cy * fit;
            }

            var place = new RECT
            {
                Left = (int)Math.Round(areaLeft + ((areaWidth - width) / 2)),
                Top = (int)Math.Round(areaTop + ((areaHeight - height) / 2)),
            };
            place.Right = place.Left + (int)Math.Round(width);
            place.Bottom = place.Top + (int)Math.Round(height);

            signature.Append(card.Picture).Append(':').Append(place.Left).Append(',').Append(place.Top)
                .Append(',').Append(place.Right).Append(',').Append(place.Bottom).Append(';');
            updates.Add((card.Picture, place));
        }

        string text = signature.ToString();
        if (text == _pictureSignature)
        {
            return;
        }

        _pictureSignature = text;
        foreach ((nint picture, RECT place) in updates)
        {
            var properties = new DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = Dwmapi.DWM_TNP_RECTDESTINATION | Dwmapi.DWM_TNP_VISIBLE | Dwmapi.DWM_TNP_OPACITY,
                rcDestination = place,
                opacity = 255,
                fVisible = 1,
                fSourceClientAreaOnly = 0,
            };
            Dwmapi.DwmUpdateThumbnailProperties(picture, ref properties);
        }
    }

    private void SwitchTo(nint window)
    {
        // The window being peeked at stays in front for real; any other goes back first.
        EndPeek(putBack: _peekWindow != window);
        HideFlyout();
        WindowActivator.BringToFront(window);
    }

    private static bool IsWithin(object? source, DependencyObject ancestor)
    {
        var node = source as DependencyObject;
        while (node is not null)
        {
            if (ReferenceEquals(node, ancestor))
            {
                return true;
            }

            node = VisualTreeHelper.GetParent(node);
        }

        return false;
    }

    /// <summary>
    /// One window's card: header (icon, app name, title, close) over the picture area,
    /// with a volume row under the picture when the window's app is playing sound.
    /// </summary>
    private sealed class Card
    {
        private readonly PreviewWindow _owner;
        private readonly Grid _surface;
        private readonly Image _icon;
        private readonly TextBlock _app;
        private readonly Button _close;
        private readonly Grid _volumeRow;
        private readonly Slider _volumeSlider;
        private readonly TextBlock _volumeValue;
        private readonly FontIcon _volumeIcon;
        private uint _processId;
        private bool _updating;
        private bool _muted;

        internal Card(PreviewWindow owner)
        {
            _owner = owner;

            _icon = new Image
            {
                Width = 16,
                Height = 16,
                VerticalAlignment = VerticalAlignment.Center,
            };
            _app = new TextBlock
            {
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            Title = new TextBlock
            {
                FontSize = 11,
                Opacity = 0.75,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            names.Children.Add(_app);
            names.Children.Add(Title);

            _close = new Button
            {
                Content = MakeGlyph(CloseGlyph, 10),
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(Radii.Small),
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(_close, Strings.CloseWindow);
            ToolTipService.SetToolTip(_close, Strings.CloseWindow);
            _close.Click += (_, _) =>
            {
                if (Window != 0)
                {
                    // Closing what is being peeked at: nothing to put back.
                    _owner.EndPeek(putBack: _owner._peekWindow != Window);
                    User32.PostMessageW(Window, User32.WM_CLOSE, 0, 0);
                }
            };

            var header = new Grid { Height = HeaderHeightDip, ColumnSpacing = 8 };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(_icon);
            Grid.SetColumn(names, 1);
            header.Children.Add(names);
            Grid.SetColumn(_close, 2);
            header.Children.Add(_close);

            // Windows draws the live picture over this area.
            Area = new Border
            {
                Margin = new Thickness(0, PictureGapDip, 0, 0),
                CornerRadius = new CornerRadius(Radii.Small),
            };

            var body = new Grid { Padding = new Thickness(CardPadDip) };
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.Children.Add(header);
            Grid.SetRow(Area, 1);
            body.Children.Add(Area);

            // Per-app volume, under the picture: a speaker, a horizontal slider and the
            // level. Shown only for windows whose app is playing sound.
            _volumeValue = new TextBlock
            {
                FontSize = 12,
                Width = 36,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
            };
            _volumeSlider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                StepFrequency = 1,
                SmallChange = 1,
                LargeChange = 10,
                IsThumbToolTipEnabled = false,
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(_volumeSlider, Strings.QsVolume);
            ToolTipService.SetToolTip(_volumeSlider, Strings.QsVolume);
            _volumeSlider.ValueChanged += (_, e) =>
            {
                if (_updating || _processId == 0)
                {
                    return;
                }

                AppAudio.SetVolume(_processId, (float)(e.NewValue / 100.0));
                _volumeValue.Text = ((int)Math.Round(e.NewValue)).ToString(CultureInfo.InvariantCulture) + "%";
                if (_muted)
                {
                    // Dragging the slider unmutes, as SetVolume clears the mute.
                    _muted = false;
                    ShowMute();
                }
            };
            EnableWheel(_volumeSlider, () => _owner.Host.Settings.Current);

            _volumeRow = new Grid
            {
                Height = VolumeRowHeightDip,
                Margin = new Thickness(0, VolumeGapDip, 0, 0),
                ColumnSpacing = 8,
                Visibility = Visibility.Collapsed,
            };
            _volumeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _volumeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _volumeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _volumeIcon = MakeGlyph(VolumeGlyph, 14);
            _volumeIcon.VerticalAlignment = VerticalAlignment.Center;
            var mute = new Button
            {
                Content = _volumeIcon,
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(Radii.Small),
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(mute, Strings.QsMute);
            ToolTipService.SetToolTip(mute, Strings.QsMute);
            mute.Click += (_, _) =>
            {
                if (_processId == 0)
                {
                    return;
                }

                _muted = !_muted;
                AppAudio.SetMute(_processId, _muted);
                ShowMute();
            };
            _volumeRow.Children.Add(mute);
            Grid.SetColumn(_volumeSlider, 1);
            _volumeRow.Children.Add(_volumeSlider);
            Grid.SetColumn(_volumeValue, 2);
            _volumeRow.Children.Add(_volumeValue);
            Grid.SetRow(_volumeRow, 2);
            body.Children.Add(_volumeRow);

            // A light wash on hover, under the content.
            _surface = new Grid { Background = new SolidColorBrush(Colors.Transparent) };
            _surface.Children.Add(body);
            _surface.PointerEntered += (_, _) =>
            {
                _surface.Background = new SolidColorBrush(
                    _owner.IsDark ? ColorHelper.FromArgb(0x24, 0xFF, 0xFF, 0xFF) : ColorHelper.FromArgb(0x18, 0x00, 0x00, 0x00));
                _owner.OnWindowEntered(Window);
            };
            _surface.PointerExited += (_, _) =>
            {
                _surface.Background = new SolidColorBrush(Colors.Transparent);
                _owner.OnCardExited();
            };
            _surface.Tapped += OnTapped;

            Content = _surface;
        }

        /// <summary>The card's content, put in a rounded box by the window.</summary>
        internal UIElement Content { get; }

        internal Grid Box { get; set; } = new();

        internal Border Area { get; }

        internal TextBlock Title { get; }

        internal nint Window { get; set; }

        internal nint Picture { get; set; }

        internal void Bind(TaskWindow window, string appName, ImageSource? icon, double width, double height, double pictureHeight)
        {
            Window = window.Handle;
            _app.Text = appName;
            Title.Text = window.Title;
            Title.Visibility = string.Equals(window.Title, appName, StringComparison.Ordinal) || window.Title.Length == 0
                ? Visibility.Collapsed
                : Visibility.Visible;
            _icon.Source = icon;
            Area.Height = pictureHeight;
            Box.Width = width;
            Box.Height = height;
            _surface.Background = new SolidColorBrush(Colors.Transparent);
            AutomationProperties.SetName(_surface, appName + ", " + window.Title);

            _processId = window.ProcessId;
            if (AppAudio.TryGetVolume(window.ProcessId, out float level, out bool muted))
            {
                _updating = true;
                _volumeSlider.Value = Math.Round(level * 100);
                _updating = false;
                _volumeValue.Text = ((int)Math.Round(level * 100)).ToString(CultureInfo.InvariantCulture) + "%";
                _muted = muted;
                ShowMute();
                _volumeRow.Visibility = Visibility.Visible;
            }
            else
            {
                _volumeRow.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>The speaker shows muted or not, and the slider dims when muted.</summary>
        private void ShowMute()
        {
            _volumeIcon.Glyph = ((char)(_muted ? MutedGlyph : VolumeGlyph)).ToString();
            _volumeSlider.Opacity = _muted ? 0.5 : 1.0;
        }

        private void OnTapped(object sender, TappedRoutedEventArgs e)
        {
            // A tap on the volume row moves the slider, it does not switch to the window.
            if (Window == 0 || IsWithin(e.OriginalSource, _close) || IsWithin(e.OriginalSource, _volumeRow))
            {
                return;
            }

            _owner.SwitchTo(Window);
        }
    }

    /// <summary>One window's row in the list style: the app's icon, the window's title, a close button.</summary>
    private sealed class ListRow
    {
        private readonly PreviewWindow _owner;
        private readonly Grid _surface;
        private readonly Image _icon;
        private readonly TextBlock _title;
        private readonly Button _close;
        private string _appName = string.Empty;

        internal ListRow(PreviewWindow owner)
        {
            _owner = owner;
            _icon = new Image { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
            _title = new TextBlock
            {
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            _close = new Button
            {
                Content = MakeGlyph(CloseGlyph, 10),
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(Radii.Small),
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(_close, Strings.CloseWindow);
            ToolTipService.SetToolTip(_close, Strings.CloseWindow);
            _close.Click += (_, _) =>
            {
                if (Window != 0)
                {
                    // Closing what is being peeked at: nothing to put back.
                    _owner.EndPeek(putBack: _owner._peekWindow != Window);
                    User32.PostMessageW(Window, User32.WM_CLOSE, 0, 0);
                }
            };

            _surface = new Grid
            {
                Height = RowHeightDip,
                Padding = new Thickness(10, 0, 4, 0),
                ColumnSpacing = 10,
                CornerRadius = new CornerRadius(Radii.Small),
                Background = new SolidColorBrush(Colors.Transparent),
                Visibility = Visibility.Collapsed,
            };
            _surface.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            _surface.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _surface.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _surface.Children.Add(_icon);
            Grid.SetColumn(_title, 1);
            _surface.Children.Add(_title);
            Grid.SetColumn(_close, 2);
            _surface.Children.Add(_close);

            _surface.PointerEntered += (_, _) =>
            {
                _surface.Background = new SolidColorBrush(
                    _owner.IsDark ? ColorHelper.FromArgb(0x24, 0xFF, 0xFF, 0xFF) : ColorHelper.FromArgb(0x18, 0x00, 0x00, 0x00));
                _owner.OnWindowEntered(Window);
            };
            _surface.PointerExited += (_, _) =>
            {
                _surface.Background = new SolidColorBrush(Colors.Transparent);
                _owner.OnCardExited();
            };
            _surface.Tapped += (_, e) =>
            {
                if (Window != 0 && !IsWithin(e.OriginalSource, _close))
                {
                    _owner.SwitchTo(Window);
                }
            };
        }

        internal UIElement Content => _surface;

        internal nint Window { get; private set; }

        internal void Bind(TaskWindow window, string appName, ImageSource? icon)
        {
            Window = window.Handle;
            _appName = appName;
            _icon.Source = icon;
            SetTitle(window);
            _surface.Background = new SolidColorBrush(Colors.Transparent);
            _surface.Visibility = Visibility.Visible;
        }

        internal void SetTitle(TaskWindow window)
        {
            string title = window.Title.Length > 0 ? window.Title : _appName;
            _title.Text = title;
            ToolTipService.SetToolTip(_surface, title);
            AutomationProperties.SetName(_surface, _appName + ", " + title);
        }

        internal void Clear()
        {
            Window = 0;
            _icon.Source = null;
            _surface.Visibility = Visibility.Collapsed;
        }
    }
}
