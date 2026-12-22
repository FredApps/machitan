using System;
using System.Collections.Generic;
using Machitan.Bar;
using Machitan.Config;
using Machitan.Core;
using Machitan.Interop;
using Machitan.Widgets;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Machitan.Shell;

internal sealed partial class ShellHost
{
    private readonly Dictionary<string, DisplayCopy> _displayCopies = new(StringComparer.Ordinal);
    private bool _displayCopiesQueued;
    private BarWindow? _popupBar;

    private sealed class DisplayCopy
    {
        internal BarWindow? Bar;
        internal bool BarCreatedWhileSaverOn;
        internal DynalandWindow? Island;
        internal InfoLineWindow? Info;
        internal DuoRingWindow? Ring;
    }

    internal RECT PopupBarRect => (_popupBar ?? _bar)?.BarScreenRect ?? default;
    internal nint PopupBarHandle => (_popupBar ?? _bar)?.Handle ?? 0;

    internal void UsePopupBar(BarWindow? bar) => _popupBar = bar;
    internal bool IsPopupBar(BarWindow bar) => ReferenceEquals(bar, _popupBar ?? _bar);

    internal void ForgetPopupBar(BarWindow bar)
    {
        if (ReferenceEquals(_preview?.AnchorBar, bar))
        {
            _preview?.HoverEnd();
            HidePreview();
        }

        if (ReferenceEquals(bar, _popupBar ?? _bar))
        {
            StartMenu?.HideMenu();
            HideSearchResults();
            _trayBox?.HideFlyout();
            _popupBar = null;
        }
    }

    internal BarWindow? BarOnDisplay(RECT monitor)
    {
        if (monitor.Width <= 0)
        {
            return null;
        }

        if (_bar is { } bar && bar.MonitorBounds.SameAs(monitor))
        {
            return bar;
        }

        foreach (DisplayCopy copy in _displayCopies.Values)
        {
            if (copy.Bar is { } extra && !extra.IsClosing && extra.MonitorBounds.SameAs(monitor))
            {
                return extra;
            }
        }

        return null;
    }

    internal bool FullScreenOnDisplay(RECT monitor) => BarOnDisplay(monitor)?.IsFullScreenApp
        ?? (monitor.Width > 0 && BarWindow.IsFrontWindowFullScreen(monitor, out _));

    private DynalandWindow? DynalandOnDisplay(RECT monitor)
    {
        if (monitor.Width <= 0)
        {
            return null;
        }

        if (_dynaland is { } island && island.PlacementMonitor.SameAs(monitor))
        {
            return island;
        }

        foreach (DisplayCopy copy in _displayCopies.Values)
        {
            if (copy.Island is { } extra && extra.PlacementMonitor.SameAs(monitor))
            {
                return extra;
            }
        }

        return null;
    }

    private IEnumerable<CornerWidgetWindow?> IndicatorPair(string? fixedDisplay)
    {
        if (fixedDisplay is null)
        {
            yield return _infoLine;
            yield return _duoRing;
        }
        else if (_displayCopies.TryGetValue(fixedDisplay, out DisplayCopy? copy))
        {
            yield return copy.Info;
            yield return copy.Ring;
        }
    }

    private IEnumerable<CornerWidgetWindow?> IndicatorsOnBarDisplay()
    {
        string choice = Settings.Current.IndicatorDisplay;
        if (choice == ShellSettings.AllDisplays && MonitorSpike is null
            && _bar?.PlacedDisplayName is string name && _displayCopies.ContainsKey(name))
        {
            return IndicatorPair(name);
        }

        return IsOnBarDisplay(choice == ShellSettings.AllDisplays ? "primary" : choice)
            ? IndicatorPair(null) : Array.Empty<CornerWidgetWindow>();
    }

    internal void QueueDisplayCopies()
    {
        ShellSettings settings = Settings.Current;
        if (_shuttingDown || _displayCopiesQueued || _queue is null || MonitorSpike is not null
            || (_displayCopies.Count == 0 && settings.BarDisplay != ShellSettings.AllDisplays
                && settings.DynalandDisplay != ShellSettings.AllDisplays && settings.IndicatorDisplay != ShellSettings.AllDisplays))
        {
            return;
        }

        _displayCopiesQueued = _queue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            _displayCopiesQueued = false;
            if (!_shuttingDown)
            {
                try
                {
                    SyncDisplayCopies(User32.EnumerateSpikeDisplays());
                }
                catch (Exception ex)
                {
                    Log.Warn("Monitor placement: display copies could not be updated.", ex);
                }
            }
        });
    }

    private void SyncDisplayCopies(IReadOnlyList<User32.SpikeDisplay> displays)
    {
        ShellSettings settings = Settings.Current;
        bool bars = settings.BarDisplay == ShellSettings.AllDisplays && _bar is not null;
        bool islands = settings.DynalandDisplay == ShellSettings.AllDisplays && settings.EnableDynaland && _dynaland is not null;
        bool indicators = settings.IndicatorDisplay == ShellSettings.AllDisplays;
        bool info = indicators && settings.InfoLineEnabled && _infoLine is not null;
        bool rings = indicators && settings.ShowDuoRing && _duoRing is not null;
        var wanted = new HashSet<string>(StringComparer.Ordinal);
        if (bars || islands || info || rings)
        {
            if (displays.Count == 0)
            {
                return; // Wait for a usable topology before removing live windows.
            }

            foreach (User32.SpikeDisplay display in displays)
            {
                string name = ShellSettings.NormalizeDisplay(ScreenPlacementSpike.ShortName(display.Name));
                if (!display.Primary && name.Length > 0)
                {
                    wanted.Add(name);
                }
            }
        }

        foreach (string name in new List<string>(_displayCopies.Keys))
        {
            if (!wanted.Contains(name))
            {
                DisplayCopy old = _displayCopies[name];
                _displayCopies.Remove(name);
                CloseDisplayCopy(old);
            }
        }

        foreach (string name in wanted)
        {
            if (!_displayCopies.TryGetValue(name, out DisplayCopy? copy))
            {
                copy = new DisplayCopy();
                _displayCopies.Add(name, copy);
            }

            if (copy.Bar?.IsClosing == true)
            {
                copy.Bar = null;
                copy.BarCreatedWhileSaverOn = false;
            }

            bool hadBar = copy.Bar is not null;
            SyncCopy(ref copy.Bar, bars, () => new BarWindow(this, name), window => window.Start(), window => window.PrepareForExit());
            if (copy.Bar is null)
            {
                copy.BarCreatedWhileSaverOn = false;
            }
            else if (!hadBar)
            {
                copy.BarCreatedWhileSaverOn = _startupEnergySaverOn == true && _energySaverOn == true;
            }

            SyncCopy(ref copy.Island, islands, () => new DynalandWindow(this, name), window => window.Start(), window => window.Close());
            SyncCopy(ref copy.Info, info, () => new InfoLineWindow(this, name), window => window.Start(), CloseInfoCopy);
            SyncCopy(ref copy.Ring, rings, () => new DuoRingWindow(this, name), window => window.Start(), window => window.Close());
        }

        LayoutCorners();
    }

    private static void SyncCopy<T>(ref T? slot, bool wanted, Func<T> create, Action<T> start, Action<T> close) where T : Window
    {
        if (!wanted)
        {
            T? old = slot;
            slot = null;
            CloseCopy(old, close);
        }
        else if (slot is null)
        {
            try
            {
                T window = create();
                slot = window;
                start(window);
            }
            catch (Exception ex)
            {
                T? failed = slot;
                slot = null;
                CloseCopy(failed, close);
                Log.Warn("Monitor placement: a display copy could not be started.", ex);
            }
        }
    }

    private static void CloseCopy<T>(T? window, Action<T> close) where T : Window
    {
        if (window is not null)
        {
            try
            {
                close(window);
            }
            catch (Exception ex)
            {
                Log.Warn("Monitor placement: a display copy could not be closed.", ex);
            }
        }
    }

    private void CloseInfoCopy(InfoLineWindow window)
    {
        if (ReferenceEquals(_calendar?.Anchor, window))
        {
            _calendar?.HideFlyout();
        }

        window.Close();
    }

    private void CloseDisplayCopy(DisplayCopy copy)
    {
        CloseCopy(copy.Island, window => window.Close());
        CloseCopy(copy.Info, CloseInfoCopy);
        CloseCopy(copy.Ring, window => window.Close());
        CloseCopy(copy.Bar, window => window.PrepareForExit());
    }

    private void PlaceDisplayCopies()
    {
        foreach (DisplayCopy copy in _displayCopies.Values)
        {
            copy.Info?.Place();
            copy.Ring?.Place();
        }
    }

    private void ShowVolumeOnDisplays()
    {
        _dynaland?.ShowVolumeNow();
        foreach (DisplayCopy copy in _displayCopies.Values)
        {
            copy.Island?.ShowVolumeNow();
        }
    }
}
