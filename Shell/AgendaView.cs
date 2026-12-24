using System;
using System.Globalization;
using Machitan.Core;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VirtualKey = Windows.System.VirtualKey;

namespace Machitan.Shell;

/// <summary>
/// The agenda list plus its add box, shared by the calendar flyout and the
/// Clock-and-calendar widget: the next events (today and tomorrow labelled),
/// each removable, and a box that adds one on Enter ("18:00 Title",
/// "18:00-19:00 Title", or a bare title for the picked day).
/// </summary>
internal sealed class AgendaView
{
    private readonly StackPanel _list = new() { Spacing = 6 };
    private readonly TextBox _add;
    private readonly Func<DateTime> _day;

    internal AgendaView(Func<DateTime> day)
    {
        _day = day;
        _add = new TextBox
        {
            PlaceholderText = Strings.CalAddEvent,
            CornerRadius = new CornerRadius(8),
        };
        AutomationProperties.SetName(_add, Strings.CalAddEvent);
        _add.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Enter)
            {
                return;
            }

            e.Handled = true;
            if (AgendaStore.TryParse(_add.Text, _day(), out string title, out DateTime start, out DateTime? end, out bool allDay))
            {
                AgendaStore.Add(title, start, end, allDay);
                _add.Text = string.Empty;
            }
        };

        Root = new StackPanel { Spacing = 8 };
        Root.Children.Add(_list);
        Root.Children.Add(_add);

        // Listens only while on screen: a card or flyout taken away must not stay subscribed (and alive) through the static event.
        Root.Loaded += (_, _) =>
        {
            AgendaStore.Changed -= Refresh;
            AgendaStore.Changed += Refresh;
            Refresh();
        };
        Root.Unloaded += (_, _) => AgendaStore.Changed -= Refresh;
        Refresh();
    }

    internal StackPanel Root { get; }

    internal void Refresh()
    {
        _list.Children.Clear();
        var upcoming = AgendaStore.Upcoming(5);
        if (upcoming.Count == 0)
        {
            _list.Children.Add(new TextBlock
            {
                Text = Strings.CalNoEvents,
                FontSize = 13,
                Opacity = 0.65,
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        DateTime today = DateTime.Today;
        DateTime? lastDay = null;
        foreach (AgendaEvent item in upcoming)
        {
            if (item.Start.Date != lastDay)
            {
                lastDay = item.Start.Date;
                string label = lastDay == today
                    ? Strings.CalToday
                    : lastDay == today.AddDays(1)
                        ? Strings.CalTomorrow
                        : item.Start.ToString("D", CultureInfo.CurrentCulture);
                _list.Children.Add(new TextBlock
                {
                    Text = label,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Opacity = 0.75,
                    Margin = new Thickness(0, _list.Children.Count == 0 ? 0 : 4, 0, 0),
                });
            }

            _list.Children.Add(Row(item));
        }
    }

    private static Grid Row(AgendaEvent item)
    {
        bool allDay = item.AllDay ?? (item.End is null && item.Start.TimeOfDay == TimeSpan.Zero);
        string when = item.End is DateTime end
            ? item.Start.ToString("t", CultureInfo.CurrentCulture) + " - " + end.ToString("t", CultureInfo.CurrentCulture)
            : allDay
                ? string.Empty
                : item.Start.ToString("t", CultureInfo.CurrentCulture);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = item.Title,
            FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        if (when.Length > 0)
        {
            text.Children.Add(new TextBlock
            {
                Text = when,
                FontSize = 11,
                Opacity = 0.65,
            });
        }

        var remove = new Button
        {
            Content = new FontIcon
            {
                Glyph = ((char)0xE711).ToString(),
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 10,
            },
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(remove, Strings.CalDeleteEvent + ": " + item.Title);
        ToolTipService.SetToolTip(remove, Strings.CalDeleteEvent);
        string id = item.Id;
        remove.Click += (_, _) => AgendaStore.Remove(id);

        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(text);
        Grid.SetColumn(remove, 1);
        row.Children.Add(remove);
        return row;
    }
}
