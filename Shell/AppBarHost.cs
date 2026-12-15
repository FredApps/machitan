using System;
using System.Runtime.InteropServices;
using Machitan.Core;
using Machitan.Interop;

namespace Machitan.Shell;

/// <summary>
/// Reserves a strip of the screen for the bar through the Windows AppBar system
/// (SHAppBarMessage), so maximised windows stop above it. Used only when auto-hide is off;
/// an auto-hiding bar reserves nothing. While Machitan's tray receiver runs, the messages reach
/// its "Shell_TrayWnd" window first and AppBarRelay passes them on to Explorer.
/// </summary>
internal sealed class AppBarHost
{
    private readonly nint _hwnd;
    private readonly uint _callbackMessage;

    private bool _registered;
    private uint _edge;
    private RECT _monitor;
    private int _thickness;
    private RECT? _granted;
    private long _lastSetTick;
    private long _retryAfter;

    internal AppBarHost(nint hwnd, uint callbackMessage)
    {
        _hwnd = hwnd;
        _callbackMessage = callbackMessage;
    }

    internal bool IsRegistered => _registered;

    /// <summary>True for a short moment after we changed the reservation ourselves.</summary>
    internal bool ChangedJustNow => Environment.TickCount64 - _lastSetTick < 500;

    /// <summary>
    /// Reserves a strip of <paramref name="thickness"/> pixels on the given edge of the monitor.
    /// Returns the strip Windows granted (it can be shifted by other app bars), or null when
    /// registration was refused.
    /// </summary>
    internal RECT? Reserve(uint edge, RECT monitor, int thickness, bool force, bool checkMonitor)
    {
        if (!force && _registered && _granted.HasValue
            && edge == _edge && thickness == _thickness && monitor.SameAs(_monitor))
        {
            return _granted;
        }

        // ABM_REMOVE can synchronously queue another placement. Let it settle, then let
        // the existing heal timer retry instead of caching a failed grant indefinitely.
        if (!_registered && edge == _edge && thickness == _thickness && monitor.SameAs(_monitor)
            && Environment.TickCount64 < _retryAfter)
        {
            return null;
        }

        if (!_registered)
        {
            APPBARDATA registration = NewData();
            registration.uCallbackMessage = _callbackMessage;
            if (Shell32.SHAppBarMessage(Shell32.ABM_NEW, ref registration) == 0)
            {
                Log.Warn("AppBar registration was refused by Windows; no screen space is reserved.");
                return null;
            }

            _registered = true;
            Log.Info("AppBar registered.");
        }

        APPBARDATA data = NewData();
        data.uEdge = edge;
        data.rc = monitor;
        if (edge == Shell32.ABE_TOP)
        {
            data.rc.Bottom = monitor.Top + thickness;
        }
        else
        {
            data.rc.Top = monitor.Bottom - thickness;
        }

        // Windows may move the rectangle to make room for other app bars...
        Shell32.SHAppBarMessage(Shell32.ABM_QUERYPOS, ref data);

        // ...so set our thickness again from the edge it settled on.
        if (edge == Shell32.ABE_TOP)
        {
            data.rc.Bottom = data.rc.Top + thickness;
        }
        else
        {
            data.rc.Top = data.rc.Bottom - thickness;
        }

        RECT? granted = null;
        if (!checkMonitor || IsOnMonitor(data.rc, monitor))
        {
            Shell32.SHAppBarMessage(Shell32.ABM_SETPOS, ref data);
            if (!checkMonitor || IsOnMonitor(data.rc, monitor))
            {
                granted = data.rc;
            }
        }

        if (granted is null)
        {
            Release();
            Log.Warn("Monitor placement: Explorer did not grant a bar strip on the requested display; the bar is placed without a reservation.");
        }

        _edge = edge;
        _monitor = monitor;
        _thickness = thickness;
        _granted = granted;
        _lastSetTick = Environment.TickCount64;
        _retryAfter = granted.HasValue ? 0 : _lastSetTick + 500;
        return _granted;
    }

    /// <summary>
    /// Drops the registration so the next <see cref="Reserve"/> registers again: Explorer's
    /// appbar list is empty after it restarts, and while its taskbar is gone the strip is
    /// kept by AppBarLocal instead. Safe when nothing is registered.
    /// </summary>
    internal void Reregister()
    {
        if (!_registered)
        {
            return;
        }

        APPBARDATA data = NewData();
        Shell32.SHAppBarMessage(Shell32.ABM_REMOVE, ref data);
        _registered = false;
        _lastSetTick = Environment.TickCount64;
    }

    /// <summary>Gives the reserved strip back. Safe to call when nothing is reserved.</summary>
    internal void Release()
    {
        _monitor = default;
        _granted = null;
        _retryAfter = 0;
        if (!_registered)
        {
            return;
        }

        APPBARDATA data = NewData();
        Shell32.SHAppBarMessage(Shell32.ABM_REMOVE, ref data);
        _registered = false;
        _lastSetTick = Environment.TickCount64;
        Log.Info("AppBar released.");
    }

    internal static bool IsOnMonitor(RECT strip, RECT monitor)
    {
        return strip.Width > 0 && strip.Height > 0
            && strip.Left >= monitor.Left && strip.Right <= monitor.Right
            && strip.Top >= monitor.Top && strip.Bottom <= monitor.Bottom;
    }

    private APPBARDATA NewData()
    {
        return new APPBARDATA
        {
            cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
            hWnd = _hwnd,
        };
    }
}
