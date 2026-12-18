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
/// Win+N (and a click on the info line): a header with the time (seconds in the accent
/// colour when chosen in Settings) over today's date, the current week as a strip with
/// today circled, then "Up next" with an Expand button that reveals the month calendar
/// (Windows' own CalendarView). Next to the info line while it is shown, else lined up
/// with the bar like Start. The expanded state is remembered in settings. Machitan reads
/// no calendar yet, so Up next says so instead of inventing events, and there is no
/// notification list: Machitan keeps no notification history and shows none.
/// </summary>
public sealed partial class CalendarFlyout : FlyoutWindow
{
    private const double InnerPadDip = 16;
    /// <summary>Wide enough for three-letter day names (48 DIP a column).</summary>
    private const double CalendarWidthDip = 336;
    private const double HeaderHeightDip = 104;
    private const double WeekHeightDip = 64;
    private const double AgendaHeightDip = 300;
    private const double BoxGapDip = 8;

    private const int FoldGlyph = 0xE70D;
    private const int UnfoldGlyph = 0xE70E;

    private readonly TextBlock _time;
    private readonly TextBlock _date;
    private readonly TextBlock _weather;
    private readonly TextBlock _weatherDetail;
    private readonly Grid _weekStrip;
    private readonly TextBlock _monthYear;
    private readonly TextBlock _expandText;
    private readonly FontIcon _expandIcon;
    private readonly Button _expand;
    private readonly CalendarView _calendar;
    private readonly DispatcherQueueTimer _clock;
    private bool _collapsed;
    private DateTime _selectedDay = DateTime.Today;
    private DateTime _weekShownFor = DateTime.MinValue;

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
            FontSize = 40,
            FontWeight = FontWeights.SemiLight,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        _date = new TextBlock
        {
            FontSize = 14,
            Opacity = 0.85,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var headerText = new StackPanel
        {
            Padding = new Thickness(InnerPadDip, 12, InnerPadDip, 12),
            VerticalAlignment = VerticalAlignment.Center,
        };
        headerText.Children.Add(_time);
        headerText.Children.Add(_date);

        // Weather on the right of the clock pane, when a fresh reading exists.
        _weather = new TextBlock
        {
            FontSize = 28,
            FontWeight = FontWeights.SemiLight,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        _weatherDetail = new TextBlock
        {
            FontSize = 12,
            Opacity = 0.85,
            HorizontalAlignment = HorizontalAlignment.Right,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var weatherText = new StackPanel
        {
            Padding = new Thickness(0, 12, InnerPadDip, 12),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        weatherText.Children.Add(_weather);
        weatherText.Children.Add(_weatherDetail);
        var headerRow = new Grid();
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerRow.Children.Add(headerText);
        Grid.SetColumn(weatherText, 1);
        headerRow.Children.Add(weatherText);

        // A soft accent gradient over the header box, like the reference's photo band
        // but in Machitan's own colour.
        var headerTint = new Border
        {
            CornerRadius = new CornerRadius(BoxRadius),
            IsHitTestVisible = false,
        };
        _headerTint = headerTint;
        var header = new Grid { Height = HeaderHeightDip };
        header.Children.Add(headerTint);
        header.Children.Add(headerRow);

        _weekStrip = new Grid
        {
            Height = WeekHeightDip,
            Padding = new Thickness(8, 6, 8, 6),
        };
        for (int i = 0; i < 7; i++)
        {
            _weekStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        _expandText = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        _expandIcon = MakeGlyph(UnfoldGlyph, 11);
        var expandContent = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
        };
        expandContent.Children.Add(_expandIcon);
        expandContent.Children.Add(_expandText);
        _expand = new Button
        {
            Content = expandContent,
            Height = 32,
            Padding = new Thickness(12, 0, 12, 0),
            CornerRadius = new CornerRadius(SmallRadius),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _expand.Click += (_, _) => SetCollapsed(!_collapsed, save: true);

        var upNext = new TextBlock
        {
            Text = Strings.CalUpNext,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var agendaHeader = new Grid { ColumnSpacing = 8 };
        agendaHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        agendaHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        agendaHeader.Children.Add(upNext);
        Grid.SetColumn(_expand, 1);
        agendaHeader.Children.Add(_expand);

        var agendaView = new AgendaView(() => _selectedDay);

        _calendar = new CalendarView
        {
            Width = CalendarWidthDip,
            DayOfWeekFormat = CalendarDayNames.Format,
            FirstDayOfWeek = Windows.Globalization.DayOfWeek.Monday,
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

        var agenda = new StackPanel
        {
            Padding = new Thickness(InnerPadDip, 12, InnerPadDip, 12),
            Spacing = 10,
        };
        _monthYear = new TextBlock
        {
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
        };
        agenda.Children.Add(agendaHeader);
        agenda.Children.Add(agendaView.Root);
        agenda.Children.Add(_monthYear);
        agenda.Children.Add(_weekStrip);
        agenda.Children.Add(_calendar);

        var body = new StackPanel { Spacing = BoxGapDip };
        body.Children.Add(MakeBox(header, BoxRadius));
        body.Children.Add(MakeBox(agenda, BoxRadius));
        Root.Children.Add(body);

        _clock = DispatcherQueue.CreateTimer();
        _clock.Interval = TimeSpan.FromSeconds(1);
        _clock.IsRepeating = true;
        _clock.Tick += (_, _) => UpdateClock();

        SetCollapsed(Host.Settings.Current.CalendarCollapsed, save: false);
    }

    private readonly Border _headerTint;

    private static double ContentWidthDip => CalendarWidthDip + (2 * InnerPadDip);

    private double ContentHeightDip => HeaderHeightDip + AgendaHeightDip + BoxGapDip
        + (_collapsed ? WeekHeightDip + 40 : _calendarHeightDip + 10);

    /// <summary>Win+N: open, or close when already open.</summary>
    internal void Toggle()
    {
        if (IsOpen)
        {
            HideFlyout();
            return;
        }

        _selectedDay = DateTime.Today;
        Host.Weather.Changed += UpdateWeather;
        Host.Weather.SetWanted(this, true);
        UpdateClock();
        UpdateWeather();
        BuildWeekStrip();
        ShowToday();
        _clock.Start();
        Present(ContentWidthDip, ContentHeightDip, FlyoutPlacement.BesideBar);
        DispatcherQueue.TryEnqueue(() => _expand.Focus(FocusState.Programmatic));
    }

    private protected override void OnHiding()
    {
        Host.Weather.Changed -= UpdateWeather;
        Host.Weather.SetWanted(this, false);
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
        // The week row is the calendar collapsed; expanding swaps it for the month.
        _calendar.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        _weekStrip.Visibility = collapsed ? Visibility.Visible : Visibility.Collapsed;
        _monthYear.Visibility = collapsed ? Visibility.Visible : Visibility.Collapsed;
        _expandIcon.Glyph = ((char)(collapsed ? UnfoldGlyph : FoldGlyph)).ToString();
        _expandText.Text = collapsed ? Strings.CalExpand : Strings.CalCollapse;

        string name = collapsed ? Strings.CalShow : Strings.CalHide;
        AutomationProperties.SetName(_expand, name);
        ToolTipService.SetToolTip(_expand, name);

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

    /// <summary>The weather at the header's right; nothing without a fresh reading.</summary>
    private void UpdateWeather()
    {
        WeatherReading? reading = Host.Weather.Current;
        if (reading is null || !reading.IsFresh)
        {
            _weather.Text = string.Empty;
            _weatherDetail.Text = string.Empty;
            return;
        }

        _weather.Text = reading.Symbol + " " + Math.Round(reading.TemperatureC).ToString(CultureInfo.CurrentCulture) + " \u00B0C";
        _weatherDetail.Text = reading.TodayMaxC is double max && reading.TodayMinC is double min
            ? reading.Description + "  " + Math.Round(min).ToString(CultureInfo.CurrentCulture)
                + "\u00B0 / " + Math.Round(max).ToString(CultureInfo.CurrentCulture) + "\u00B0"
            : reading.Description;
    }

    private void ShowToday()
    {
        _calendar.SetDisplayDate(DateTimeOffset.Now);
    }

    /// <summary>The current week, Monday first; today circled in the accent, the picked day ringed.</summary>
    private void BuildWeekStrip()
    {
        DateTime today = DateTime.Today;
        _monthYear.Text = today.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
        _weekShownFor = today;
        int sinceMonday = ((int)today.DayOfWeek + 6) % 7;
        DateTime monday = today.AddDays(-sinceMonday);
        Windows.UI.Color accent = Host.Accent.Current;

        _weekStrip.Children.Clear();
        for (int i = 0; i < 7; i++)
        {
            DateTime day = monday.AddDays(i);
            bool isToday = day == today;
            bool isSelected = day == _selectedDay;

            var letter = new TextBlock
            {
                Text = day.ToString("ddd", CultureInfo.CurrentCulture).Substring(0, 1),
                FontSize = 11,
                Opacity = 0.65,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var number = new TextBlock
            {
                Text = day.Day.ToString(CultureInfo.CurrentCulture),
                FontSize = 15,
                FontWeight = isToday ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var circle = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(18),
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = isToday
                    ? new SolidColorBrush(ColorHelper.FromArgb(0x59, accent.R, accent.G, accent.B))
                    : new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(isSelected && !isToday ? 1.5 : 0),
                BorderBrush = new SolidColorBrush(accent),
                Child = number,
            };
            var cell = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center };
            cell.Children.Add(letter);
            cell.Children.Add(circle);

            var button = new Button
            {
                Content = cell,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(button, day.ToString("D", CultureInfo.CurrentCulture));
            DateTime picked = day;
            button.Click += (_, _) =>
            {
                _selectedDay = picked;
                _calendar.SetDisplayDate(new DateTimeOffset(picked));
                BuildWeekStrip();
            };
            Grid.SetColumn(button, i);
            _weekStrip.Children.Add(button);
        }
    }

    /// <summary>
    /// The time and date in the user's own format. Seconds sit beside the time in the
    /// accent colour when chosen in Settings, like the reference's orange seconds.
    /// </summary>
    private void UpdateClock()
    {
        DateTime now = DateTime.Now;
        _time.Text = now.ToString(Host.Settings.Current.CalendarShowSeconds ? "T" : "t", CultureInfo.CurrentCulture);
        _date.Text = now.ToString("D", CultureInfo.CurrentCulture);

        Windows.UI.Color accent = Host.Accent.Current;
        _headerTint.Background = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1),
            GradientStops =
            {
                new GradientStop
                {
                    Offset = 0,
                    Color = ColorHelper.FromArgb(0x40, accent.R, accent.G, accent.B),
                },
                new GradientStop
                {
                    Offset = 1,
                    Color = ColorHelper.FromArgb(0x0D, accent.R, accent.G, accent.B),
                },
            },
        };

        if (IsOpen && _weekShownFor != DateTime.Today)
        {
            BuildWeekStrip();
        }
    }
}
