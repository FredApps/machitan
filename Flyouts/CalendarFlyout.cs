using System;
using System.Globalization;
using Machitan.Config;
using Machitan.Core;
using Machitan.Shell;
using Machitan.Widgets;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Machitan.Flyouts;

/// <summary>
/// Win+N (and a click on the info line): the time, today's date and a month calendar
/// (Windows' own CalendarView), next to the info line while it is shown (below it, in a top
/// corner), else lined up with the bar like Start. The calendar folds away with the arrow
/// button (remembered in settings), and the clock can show seconds (Settings, off by default).
/// There is no notification list: Machitan keeps no notification history and shows none.
/// </summary>
public sealed partial class CalendarFlyout : FlyoutWindow
{
    private const double InnerPadDip = 16;
    /// <summary>Wide enough for three-letter day names (48 DIP a column).</summary>
    private const double CalendarWidthDip = 336;
    private const double HeaderHeightDip = 60;
    private const double SpacingDip = 12;

    private const int FoldGlyph = 0xE70D;
    private const int UnfoldGlyph = 0xE70E;

    private readonly TextBlock _time;
    private readonly TextBlock _date;
    private readonly Button _today;
    private readonly Button _fold;
    private readonly FontIcon _foldIcon;
    private readonly CalendarView _calendar;
    private readonly DispatcherQueueTimer _clock;
    private bool _collapsed;

    /// <summary>
    /// The calendar's own height for six weeks; a first guess until it has laid itself out
    /// once, then what it really needs (so no half row shows and none is cut off).
    /// </summary>
    private double _calendarHeightDip = 330;

    internal CalendarFlyout(ShellHost host)
        : base(host, "Calendar")
    {
        _time = new TextBlock
        {
            FontSize = 28,
            FontWeight = FontWeights.SemiLight,
        };
        _date = new TextBlock
        {
            FontSize = 14,
            Opacity = 0.8,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var clockText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        clockText.Children.Add(_time);
        clockText.Children.Add(_date);

        _today = MakeTextButton(Strings.CalToday, ShowToday);

        _foldIcon = MakeGlyph(FoldGlyph, 12);
        _fold = new Button
        {
            Content = _foldIcon,
            Width = 36,
            Height = 30,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(SmallRadius),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _fold.Click += (_, _) => SetCollapsed(!_collapsed, save: true);

        var header = new Grid { Height = HeaderHeightDip, ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(clockText);
        Grid.SetColumn(_today, 1);
        header.Children.Add(_today);
        Grid.SetColumn(_fold, 2);
        header.Children.Add(_fold);

        _calendar = new CalendarView
        {
            Width = CalendarWidthDip,
            DayOfWeekFormat = CalendarDayNames.Format,
            SelectionMode = CalendarViewSelectionMode.None,
            IsTodayHighlighted = true,
            IsOutOfScopeEnabled = true,
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetName(_calendar, Strings.CalCalendar);

        // Its day names stay on one line ("Mon", not "Mo / n").
        CalendarDayNames.Fit(_calendar, "Calendar");
        _calendar.SizeChanged += (_, e) => OnCalendarSized(e.NewSize.Height);

        var body = new StackPanel
        {
            Padding = new Thickness(InnerPadDip),
            Spacing = SpacingDip,
        };
        body.Children.Add(header);
        body.Children.Add(_calendar);

        Root.Children.Add(MakeBox(body, BoxRadius));

        _clock = DispatcherQueue.CreateTimer();
        _clock.Interval = TimeSpan.FromSeconds(1);
        _clock.IsRepeating = true;
        _clock.Tick += (_, _) => UpdateClock();

        SetCollapsed(Host.Settings.Current.CalendarCollapsed, save: false);
    }

    private static double ContentWidthDip => CalendarWidthDip + (2 * InnerPadDip);

    private double ContentHeightDip => _collapsed
        ? HeaderHeightDip + (2 * InnerPadDip)
        : HeaderHeightDip + SpacingDip + _calendarHeightDip + (2 * InnerPadDip);

    /// <summary>Win+N: open, or close when already open.</summary>
    internal void Toggle()
    {
        if (IsOpen)
        {
            HideFlyout();
            return;
        }

        UpdateClock();
        ShowToday();
        _clock.Start();
        Present(ContentWidthDip, ContentHeightDip, FlyoutPlacement.BesideBar);
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_collapsed)
            {
                _fold.Focus(FocusState.Programmatic);
            }
            else
            {
                _calendar.Focus(FocusState.Programmatic);
            }
        });
    }

    private protected override void OnHiding()
    {
        _clock.Stop();
        Anchor = null;
    }

    /// <summary>The info line that opened this calendar (Win+N uses the main one).</summary>
    internal InfoLineWindow? Anchor { get; set; }
    private protected override Machitan.Interop.RECT? WidgetAnchor => Anchor?.ShapeScreenRect();
    private protected override nint WidgetAnchorHandle => Anchor?.Handle ?? 0;

    /// <summary>Follows the seconds and fold settings, also when settings.json is edited by hand.</summary>
    private protected override void OnSettingsApplied(ShellSettings settings)
    {
        if (settings.CalendarCollapsed != _collapsed)
        {
            SetCollapsed(settings.CalendarCollapsed, save: false);
        }

        UpdateClock();
    }

    private void SetCollapsed(bool collapsed, bool save)
    {
        _collapsed = collapsed;
        _calendar.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        _today.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        _foldIcon.Glyph = ((char)(collapsed ? UnfoldGlyph : FoldGlyph)).ToString();

        string name = collapsed ? Strings.CalShow : Strings.CalHide;
        AutomationProperties.SetName(_fold, name);
        ToolTipService.SetToolTip(_fold, name);

        if (IsOpen)
        {
            // Resize in place; the edge next to the bar stays where it is.
            Present(ContentWidthDip, ContentHeightDip, FlyoutPlacement.BesideBar);
        }

        if (save)
        {
            Host.Settings.Update(s => s.CalendarCollapsed = collapsed, "the calendar");
        }
    }

    /// <summary>The calendar laid itself out: size the flyout to it (once; the size is then kept).</summary>
    private void OnCalendarSized(double height)
    {
        if (height < 100 || Math.Abs(height - _calendarHeightDip) < 0.5)
        {
            return;
        }

        _calendarHeightDip = height;
        if (IsOpen && !_collapsed)
        {
            Present(ContentWidthDip, ContentHeightDip, FlyoutPlacement.BesideBar);
        }
    }

    private void ShowToday()
    {
        _calendar.SetDisplayDate(DateTimeOffset.Now);
    }

    /// <summary>The time and date in the user's own format; seconds when chosen in Settings.</summary>
    private void UpdateClock()
    {
        DateTime now = DateTime.Now;
        string timeFormat = Host.Settings.Current.CalendarShowSeconds ? "T" : "t";
        _time.Text = now.ToString(timeFormat, CultureInfo.CurrentCulture);
        _date.Text = now.ToString("D", CultureInfo.CurrentCulture);
    }
}
