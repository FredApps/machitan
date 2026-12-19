using System;
using System.Globalization;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Machitan.Shell;

/// <summary>
/// A month calendar that pages horizontally: wheel, drag, or the arrows move
/// between months side by side, instead of Windows' CalendarView vertical scroll.
/// Monday first, today circled in the accent, neighbouring months dimmed.
/// </summary>
internal sealed class MonthCalendarView
{
    private readonly Func<Windows.UI.Color> _accent;
    private readonly TextBlock _title;
    private readonly Grid _days;
    private DateTime _month;
    private DateTime _selected;
    private double _dragStartX;
    private bool _dragging;

    internal MonthCalendarView(Func<Windows.UI.Color> accent)
    {
        _accent = accent;
        _month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        _selected = DateTime.Today;

        _title = new TextBlock
        {
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Button prev = Arrow(0xE76B, () => Move(-1));
        Button next = Arrow(0xE76C, () => Move(1));
        var today = new Button
        {
            Content = Strings.CalToday,
            Height = 28,
            Padding = new Thickness(10, 0, 10, 0),
            CornerRadius = new CornerRadius(6),
            FontSize = 12,
        };
        today.Click += (_, _) =>
        {
            _selected = DateTime.Today;
            _month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            Rebuild();
            DayPicked?.Invoke(_selected);
        };
        var header = new Grid { ColumnSpacing = 4 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(_title);
        Grid.SetColumn(today, 1);
        header.Children.Add(today);
        Grid.SetColumn(prev, 2);
        header.Children.Add(prev);
        Grid.SetColumn(next, 3);
        header.Children.Add(next);

        var weekdays = new Grid();
        for (int i = 0; i < 7; i++)
        {
            weekdays.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            DateTime day = new DateTime(2024, 1, 1).AddDays(i); // a Monday
            var label = new TextBlock
            {
                Text = day.ToString("ddd", CultureInfo.CurrentCulture),
                FontSize = 11,
                Opacity = 0.65,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            Grid.SetColumn(label, i);
            weekdays.Children.Add(label);
        }

        _days = new Grid { RowSpacing = 2, ColumnSpacing = 2 };
        for (int i = 0; i < 7; i++)
        {
            _days.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (int i = 0; i < 6; i++)
        {
            _days.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }

        Root = new Grid { RowSpacing = 6, Width = 336, Height = 320 };
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Root.Children.Add(header);
        Grid.SetRow(weekdays, 1);
        Root.Children.Add(weekdays);
        Grid.SetRow(_days, 2);
        Root.Children.Add(_days);
        AutomationProperties.SetName(Root, Strings.CalCalendar);

        Root.PointerWheelChanged += (_, e) =>
        {
            int delta = e.GetCurrentPoint(Root).Properties.MouseWheelDelta;
            if (delta != 0)
            {
                Move(delta < 0 ? 1 : -1);
                e.Handled = true;
            }
        };
        Root.PointerPressed += (_, e) =>
        {
            _dragStartX = e.GetCurrentPoint(Root).Position.X;
            _dragging = true;
        };
        Root.PointerReleased += (_, e) =>
        {
            if (!_dragging)
            {
                return;
            }

            _dragging = false;
            double dx = e.GetCurrentPoint(Root).Position.X - _dragStartX;
            if (Math.Abs(dx) > 48)
            {
                Move(dx < 0 ? 1 : -1);
            }
        };

        Rebuild();
    }

    internal Grid Root { get; }

    internal event Action<DateTime>? DayPicked;

    internal void SetDisplayDate(DateTimeOffset date)
    {
        _selected = date.Date;
        _month = new DateTime(date.Year, date.Month, 1);
        Rebuild();
    }

    private void Move(int months)
    {
        _month = _month.AddMonths(months);
        Rebuild();
    }

    private static Button Arrow(int glyph, Action run)
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = char.ConvertFromUtf32(glyph), FontSize = 12 },
            Width = 32,
            Height = 28,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(6),
        };
        button.Click += (_, _) => run();
        return button;
    }

    private void Rebuild()
    {
        _title.Text = _month.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
        _days.Children.Clear();
        DateTime today = DateTime.Today;
        int sinceMonday = ((int)_month.DayOfWeek + 6) % 7;
        DateTime first = _month.AddDays(-sinceMonday);
        Windows.UI.Color accent = _accent();
        for (int i = 0; i < 42; i++)
        {
            DateTime day = first.AddDays(i);
            bool inMonth = day.Month == _month.Month;
            bool isToday = day == today;
            bool isSelected = day == _selected;
            var number = new TextBlock
            {
                Text = day.Day.ToString(CultureInfo.CurrentCulture),
                FontSize = 13,
                FontWeight = isToday ? FontWeights.SemiBold : FontWeights.Normal,
                Opacity = inMonth ? 1 : 0.4,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var circle = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(18),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = isToday
                    ? new SolidColorBrush(ColorHelper.FromArgb(0x59, accent.R, accent.G, accent.B))
                    : new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(isSelected && !isToday ? 1.5 : 0),
                BorderBrush = new SolidColorBrush(accent),
                Child = number,
            };
            var button = new Button
            {
                Content = circle,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
            };
            AutomationProperties.SetName(button, day.ToString("D", CultureInfo.CurrentCulture));
            DateTime picked = day;
            button.Click += (_, _) =>
            {
                _selected = picked;
                if (picked.Month != _month.Month || picked.Year != _month.Year)
                {
                    _month = new DateTime(picked.Year, picked.Month, 1);
                }

                Rebuild();
                DayPicked?.Invoke(picked);
            };
            Grid.SetColumn(button, i % 7);
            Grid.SetRow(button, i / 7);
            _days.Children.Add(button);
        }
    }
}
