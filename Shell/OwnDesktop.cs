using System;
using System.Collections.Generic;
using System.Linq;
using Machitan.Core;
using Machitan.Interop;
using Machitan.Widgets;
using Microsoft.UI.Dispatching;

namespace Machitan.Shell;

/// <summary>
/// Machitan's own desktop (Settings > Desktop > Replace Explorer): one borderless window per
/// monitor at the bottom of the stacking order, under everything - where Explorer's Progman
/// sits. Created while the setting is on, whether or not Explorer has gone yet (hidden under
/// Progman until it does, so there is no black gap). A slow timer also watches for Explorer
/// coming back on its own: the windows then hide for the rest of the run rather than fight it.
/// </summary>
internal sealed class OwnDesktop
{
    /// <summary>How often the Explorer-came-back check runs (ms).</summary>
    private const int WatchMs = 10_000;

    /// <summary>How often minimised windows are parked off-screen (ms); see <see cref="SweepMinimized"/>.</summary>
    private const int SweepMs = 700;

    private readonly ShellHost _host;
    private readonly DispatcherQueue _queue;
    private readonly List<DesktopWindow> _windows = new();
    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private DispatcherQueueTimer? _watch;
    private DispatcherQueueTimer? _sweep;
    private bool _closed;

    internal OwnDesktop(ShellHost host, DispatcherQueue queue)
    {
        _host = host;
        _queue = queue;
    }

    /// <summary>The primary monitor's desktop window handle, or 0 (peek falls back to Progman).</summary>
    internal nint PrimaryHandle =>
        _windows.FirstOrDefault(window => window.IsPrimary)?.Handle ?? _windows.FirstOrDefault()?.Handle ?? 0;

    /// <summary>The desktop window under a screen point (physical pixels), or null.</summary>
    internal DesktopWindow? WindowAt(int x, int y)
    {
        foreach (DesktopWindow window in _windows)
        {
            RECT bounds = window.MonitorBounds;
            if (x >= bounds.Left && x < bounds.Right && y >= bounds.Top && y < bounds.Bottom)
            {
                return window;
            }
        }

        return null;
    }

    /// <summary>Called from ShellHost.Start once the queue exists; settings may already say on.</summary>
    internal void Start()
    {
        _host.Settings.Changed += OnSettingsChanged;
        Sync();

        _watch = _queue.CreateTimer();
        _watch.Interval = TimeSpan.FromMilliseconds(WatchMs);
        _watch.IsRepeating = true;
        _watch.Tick += (_, _) => OnWatchTick();
        _watch.Start();

        _sweep = _queue.CreateTimer();
        _sweep.Interval = TimeSpan.FromMilliseconds(SweepMs);
        _sweep.IsRepeating = true;
        _sweep.Tick += (_, _) => SweepMinimized();
        _sweep.Start();
    }

    /// <summary>Matches the windows to the setting and the monitors; safe to call any time.</summary>
    internal bool Sync()
    {
        if (_closed)
        {
            return false;
        }

        if (!_host.ReplaceExplorerActive || ExplorerShell.StoodDown)
        {
            CloseAll();
            return false;
        }

        if (ExplorerShell.Replaced && ExplorerShell.ExplorerCameBack())
        {
            CloseAll();
            return false;
        }

        EnsureWindows();
        return _windows.Count > 0;
    }

    /// <summary>Debounced Sync for window messages (display change) that can arrive in bursts.</summary>
    private bool _syncQueued;

    internal void SyncSoon()
    {
        if (_closed || _syncQueued)
        {
            return;
        }

        _syncQueued = true;
        _queue.TryEnqueue(() =>
        {
            _syncQueued = false;
            Sync();
        });
    }

    private void OnSettingsChanged() => Sync();

    private void OnWatchTick()
    {
        if (_closed)
        {
            return;
        }

        if (!_host.ReplaceExplorerActive || ExplorerShell.StoodDown)
        {
            CloseAll();
            if (ExplorerShell.RestorePending)
            {
                // Off the UI thread: the restore asks Windows (UAC), which must not freeze the watch.
                _ = System.Threading.Tasks.Task.Run(() => ExplorerShell.Restore());
            }

            return;
        }

        if (ExplorerShell.Replaced && ExplorerShell.ExplorerCameBack())
        {
            CloseAll();
        }
    }

    /// <summary>
    /// With no taskbar to park them behind, Windows leaves minimised windows as small visible
    /// strips along the bottom edge. Park each one at -32000 like a normal minimise does; the
    /// window's restore rectangle is kept by Windows, so restoring brings it back whole.
    /// </summary>
    private void SweepMinimized()
    {
        if (_closed || _windows.Count == 0)
        {
            return;
        }

        try
        {
            foreach (nint hwnd in WindowInfo.EnumerateTopLevel())
            {
                if (!WindowFilter.IsTaskWindow(hwnd, out _) || !User32.IsIconic(hwnd))
                {
                    continue;
                }

                User32.GetWindowThreadProcessId(hwnd, out uint processId);
                if (processId == _ownPid || WindowInfo.IsCloaked(hwnd))
                {
                    continue;
                }

                if (User32.GetWindowRect(hwnd, out RECT rect)
                    && (rect.Left > -32000 || rect.Top > -32000))
                {
                    User32.SetWindowPos(hwnd, 0, -32000, -32000, rect.Width, rect.Height,
                        User32.SWP_NOACTIVATE | User32.SWP_NOZORDER);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Desktop: minimised windows could not be swept.", ex);
        }
    }

    /// <summary>Creates windows for monitors that have none, closes ones whose monitor is gone.</summary>
    private void EnsureWindows()
    {
        List<DisplayMonitor> monitors;
        try
        {
            monitors = User32.AllMonitors();
        }
        catch (Exception ex)
        {
            Log.Error("Desktop: the monitors could not be listed.", ex);
            return;
        }

        if (monitors.Count == 0)
        {
            return;
        }

        for (int i = _windows.Count - 1; i >= 0; i--)
        {
            DesktopWindow window = _windows[i];
            int at = monitors.FindIndex(monitor =>
                string.Equals(monitor.Device, window.Device, StringComparison.OrdinalIgnoreCase));
            if (at < 0)
            {
                _windows.RemoveAt(i);
                window.PrepareClose();
                window.Close();
            }
            else
            {
                window.SyncBounds(monitors[at]);
            }
        }

        foreach (DisplayMonitor monitor in monitors)
        {
            if (!_windows.Any(window => string.Equals(window.Device, monitor.Device, StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    _windows.Add(new DesktopWindow(_host, monitor));
                }
                catch (Exception ex)
                {
                    Log.Error("Desktop: the window for " + monitor.Device + " could not be created.", ex);
                }
            }
        }
    }

    private void CloseAll()
    {
        foreach (DesktopWindow window in _windows)
        {
            try
            {
                window.PrepareClose();
                window.Close();
            }
            catch (Exception ex)
            {
                Log.Warn("Desktop: a window could not be closed.", ex);
            }
        }

        _windows.Clear();
    }

    /// <summary>Closes every window and stops watching; called on shutdown before Explorer is owed back.</summary>
    internal void Stop()
    {
        _closed = true;
        _watch?.Stop();
        _watch = null;
        _sweep?.Stop();
        _sweep = null;
        _host.Settings.Changed -= OnSettingsChanged;
        CloseAll();
    }
}
