using System;
using System.Collections.Generic;
using Machitan.Shell;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Machitan.Widgets;

/// <summary>
/// The to-do list widget (v0.9.4): tasks the user adds, each with a tick box and an X.
/// The tasks live in the widget's Data (key "Tasks", one per line, "[x] " done, "[ ] " not
/// done), so they are still there after a restart. Nothing is made up: an empty list says so.
/// </summary>
internal sealed class TodoListWidget : WidgetView
{
    private const string TasksKey = "Tasks";

    private StackPanel? _list;
    private TextBlock? _empty;
    private TextBox? _box;
    private TextBlock? _full;

    internal TodoListWidget(ShellHost host, WidgetItem item)
        : base(host, item)
    {
    }

    internal override bool HasUserContent => Tasks().Count > 0;

    internal override FrameworkElement Build()
    {
        _list = new StackPanel { Spacing = 8 };
        _empty = new TextBlock
        {
            Text = Strings.WgTodoNone,
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _full = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
            Visibility = Visibility.Collapsed,
        };
        _box = new TextBox
        {
            PlaceholderText = Strings.WgTodoHint,
            MaxLength = WidgetStore.MaxValueLength,
            MinWidth = 0,
        };
        AutomationProperties.SetName(_box, Strings.WgTodoHint);
        _box.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                Add();
            }
        };
        var add = new Button { Content = Strings.WgTodoAdd };
        AutomationProperties.SetName(add, Strings.WgTodoAdd);
        add.Click += (_, _) => Add();
        var addRow = new Grid { ColumnSpacing = 8 };
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        addRow.Children.Add(_box);
        Grid.SetColumn(add, 1);
        addRow.Children.Add(add);

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(addRow);
        panel.Children.Add(_empty);
        panel.Children.Add(_full);
        panel.Children.Add(_list);
        Show();
        return panel;
    }

    internal override void FocusFirst()
    {
        TextBox? box = _box;
        if (box is null)
        {
            return;
        }

        if (box.IsLoaded)
        {
            box.Focus(FocusState.Programmatic);
            return;
        }

        // Just made: once it is on screen.
        void OnLoaded(object sender, RoutedEventArgs e)
        {
            box.Loaded -= OnLoaded;
            box.Focus(FocusState.Programmatic);
        }

        box.Loaded += OnLoaded;
    }

    /// <summary>Adds the box's task, when it has one; the box keeps the keyboard for the next.</summary>
    private void Add()
    {
        if (_box is null || _full is null)
        {
            return;
        }

        string text = _box.Text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (text.Length == 0)
        {
            return;
        }

        List<(string Text, bool Done)> tasks = Tasks();
        tasks.Add((text, false));
        if (!SaveTasks(tasks))
        {
            // Not added (the list is at its length): the text stays in the box, and the widget says why.
            _full.Text = Fmt.F(Strings.WgListFull, WidgetStore.MaxValueLength);
            _full.Visibility = Visibility.Visible;
            return;
        }

        _full.Visibility = Visibility.Collapsed;
        _box.Text = string.Empty;
        Show();
        _box.Focus(FocusState.Programmatic);
    }

    /// <summary>One task's row: a tick box (done tasks are struck through) and an X.</summary>
    private Grid Row(string text, bool done, int index)
    {
        var label = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (done)
        {
            label.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
            label.Opacity = 0.7;
        }

        var check = new CheckBox
        {
            Content = label,
            IsChecked = done,
            MinWidth = 0,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(check, text);
        check.Checked += (_, _) => SetDone(index, true);
        check.Unchecked += (_, _) => SetDone(index, false);
        var remove = new Button
        {
            Content = new FontIcon { Glyph = "\uE711", FontSize = 11 },
            Padding = new Thickness(6, 4, 6, 4),
            MinWidth = 28,
            MinHeight = 24,
        };
        AutomationProperties.SetName(remove, Strings.WgTodoRemove);
        ToolTipService.SetToolTip(remove, Strings.WgTodoRemove);
        remove.Click += (_, _) => RemoveAt(index);
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(check);
        Grid.SetColumn(remove, 1);
        row.Children.Add(remove);
        return row;
    }

    private void SetDone(int index, bool done)
    {
        List<(string Text, bool Done)> tasks = Tasks();
        if (index < 0 || index >= tasks.Count)
        {
            return;
        }

        tasks[index] = (tasks[index].Text, done);
        SaveTasks(tasks);
        Show();
    }

    private void RemoveAt(int index)
    {
        List<(string Text, bool Done)> tasks = Tasks();
        if (index < 0 || index >= tasks.Count)
        {
            return;
        }

        tasks.RemoveAt(index);
        SaveTasks(tasks);
        Show();
    }

    private void Show()
    {
        if (_list is null || _empty is null)
        {
            return;
        }

        _list.Children.Clear();
        List<(string Text, bool Done)> tasks = Tasks();
        _empty.Visibility = tasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < tasks.Count; i++)
        {
            _list.Children.Add(Row(tasks[i].Text, tasks[i].Done, i));
        }
    }

    /// <summary>The tasks, in order (a line without a marker counts as not done).</summary>
    private List<(string Text, bool Done)> Tasks()
    {
        var tasks = new List<(string Text, bool Done)>();
        foreach (string line in Item.Get(TasksKey).Split('\n'))
        {
            string task = line.Trim();
            if (task.Length == 0)
            {
                continue;
            }

            if (task.StartsWith("[x] ", StringComparison.Ordinal))
            {
                tasks.Add((task[4..], true));
            }
            else if (task.StartsWith("[ ] ", StringComparison.Ordinal))
            {
                tasks.Add((task[4..], false));
            }
            else
            {
                tasks.Add((task, false));
            }
        }

        return tasks;
    }

    private bool SaveTasks(List<(string Text, bool Done)> tasks)
    {
        var lines = new List<string>();
        foreach ((string Text, bool Done) task in tasks)
        {
            lines.Add((task.Done ? "[x] " : "[ ] ") + task.Text);
        }

        return Host.WidgetItems.TrySetData(Item.Id, TasksKey, string.Join("\n", lines));
    }
}
