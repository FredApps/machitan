using System;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Machitan.Visuals;

/// <summary>
/// Scrollbars that stay out of the way: hidden at rest, shown while scrolling and
/// while the pointer is near the right edge, hidden again shortly after.
/// </summary>
internal static class ScrollbarAutoHide
{
    private const double NearEdgeDip = 28;

    internal static void Attach(ScrollViewer viewer)
    {
        if (viewer.Tag is ScrollbarState)
        {
            return;
        }

        var state = new ScrollbarState(viewer);
        viewer.Tag = state;
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        viewer.ViewChanged += (_, _) => state.Show();
        viewer.PointerWheelChanged += (_, _) => state.Show();
        viewer.PointerMoved += (_, e) =>
        {
            double x = e.GetCurrentPoint(viewer).Position.X;
            state.NearEdge = x >= viewer.ActualWidth - NearEdgeDip;
            if (state.NearEdge)
            {
                state.Show();
            }
        };
        viewer.PointerExited += (_, _) =>
        {
            state.NearEdge = false;
            state.ScheduleHide();
        };
    }

    /// <summary>A list's own scroller, once the list has loaded.</summary>
    internal static void Attach(ListView list)
    {
        list.Loaded += (_, _) =>
        {
            if (FindScroller(list) is ScrollViewer viewer)
            {
                Attach(viewer);
            }
        };
    }

    /// <summary>Every scroller under a root (flyouts, widgets): lists and text boxes included.</summary>
    internal static void AttachAll(DependencyObject root)
    {
        if (root is ScrollViewer viewer)
        {
            Attach(viewer);
        }
        else if (root is ListView list)
        {
            Attach(list);
        }

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            AttachAll(VisualTreeHelper.GetChild(root, i));
        }
    }

    private static ScrollViewer? FindScroller(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer viewer)
            {
                return viewer;
            }

            if (FindScroller(child) is ScrollViewer found)
            {
                return found;
            }
        }

        return null;
    }

    private sealed class ScrollbarState
    {
        private readonly ScrollViewer _viewer;
        private readonly DispatcherQueueTimer _hide;

        internal ScrollbarState(ScrollViewer viewer)
        {
            _viewer = viewer;
            _hide = viewer.DispatcherQueue.CreateTimer();
            _hide.Interval = TimeSpan.FromMilliseconds(900);
            _hide.IsRepeating = false;
            _hide.Tick += (_, _) =>
            {
                if (!NearEdge)
                {
                    _viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
                }
            };
        }

        internal bool NearEdge { get; set; }

        internal void Show()
        {
            _viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            ScheduleHide();
        }

        internal void ScheduleHide()
        {
            _hide.Stop();
            _hide.Start();
        }
    }
}
