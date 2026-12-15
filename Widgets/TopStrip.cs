using System;
using System.Runtime.InteropServices;
using Machitan.Core;
using Machitan.Interop;
using Machitan.Shell;

namespace Machitan.Widgets;

/// <summary>
/// Keeps a strip at the free edge of a screen (the edge without the bar: the top while
/// the bar is at the bottom, the bottom while it is at the top) for the corner widgets and
/// Dynaland there, through the Windows AppBar system, so maximised windows stay clear of them.
/// It is an AppBar of its own, owned by a window made here; the bar's own AppBar is never
/// touched. (Named for where it started: the top.) Use on the UI thread.
///
/// The window sits exactly on the strip, shown but fully see-through, click-through, behind
/// every other window and never active (Part 13). While Machitan's tray receiver runs, the
/// strip's AppBar messages reach Machitan's "Shell_TrayWnd" window first; AppBarRelay passes them
/// on to Explorer with an answer block Explorer can open (Part 15). The log's "Strip check" line
/// says whether Windows took the strip off.
/// </summary>
internal sealed class TopStrip : IDisposable
{
    private const uint CallbackMessage = User32.WM_APP + 0x52;
    private const uint AbmWindowPosChanged = 9;
    private const nint HwndBottom = 1;
    private const uint SwpShowWindow = 0x0040;

    private nint _hwnd;
    private WindowSubclass? _subclass;
    private bool _registered;
    private RECT _monitor;
    private int _thickness;
    private double _dip;
    private long _retryAfter;
    private bool _applying;
    private bool _top = true;
    private RECT _granted;
    private bool _windowFailed;

    /// <summary>Raised when Windows moved the strip (another top app bar came or went).</summary>
    internal event Action? Moved;

    /// <summary>Raised after the strip was (re)taken, so maximised windows can be checked.</summary>
    internal event Action? Applied;

    /// <summary>The strip Windows gave, or null when none is kept.</summary>
    internal RECT? Granted => _registered && _granted.Width > 0 ? _granted : null;
    internal nint Handle => _hwnd;
    internal double Scale { get; private set; } = 1;

    /// <summary>True when the strip is (or would be) at the top edge; false at the bottom.</summary>
    internal bool OnTop => _top;

    /// <summary>
    /// Keeps a strip <paramref name="dip"/> DIPs tall at the top (or bottom) of the
    /// monitor; 0 gives it back.
    /// </summary>
    internal void Set(RECT monitor, double dip, bool top)
    {
        if (dip <= 0)
        {
            Release();
            return;
        }

        if (_registered && (top != _top || !monitor.SameAs(_monitor)))
        {
            // Another edge or monitor: give this one back before taking the new one.
            Release();
        }

        if (!EnsureWindow() || Environment.TickCount64 < _retryAfter)
        {
            return;
        }

        if (!_registered)
        {
            int y = top ? monitor.Top : monitor.Bottom - 1;
            // The native strip HWND supplies the target's DPI even when there is no bar there.
            if (!User32.SetWindowPos(_hwnd, 0, monitor.Left, y, 1, 1, User32.SWP_NOACTIVATE | User32.SWP_NOZORDER)
                || !User32.TryGetMonitorRect(_hwnd, out RECT actual) || !actual.SameAs(monitor))
            {
                _retryAfter = Environment.TickCount64 + 500;
                Log.Warn("Top strip: its window could not move to the target monitor; no strip is kept.");
                return;
            }

            APPBARDATA registration = NewData();
            registration.uCallbackMessage = CallbackMessage;
            if (Shell32.SHAppBarMessage(Shell32.ABM_NEW, ref registration) == 0)
            {
                _retryAfter = Environment.TickCount64 + 500;
                Log.Warn("Strip: Windows refused the reservation; maximised windows can reach under the widgets at the free edge.");
                return;
            }

            _registered = true;
        }

        uint dpi = User32.GetDpiForWindow(_hwnd);
        Scale = (dpi == 0 ? 96 : dpi) / 96.0;
        int thickness = (int)Math.Round(dip * Scale);
        _dip = dip;
        _top = top;
        if (Granted is not null && thickness == _thickness && monitor.SameAs(_monitor))
        {
            return;
        }

        _monitor = monitor;
        _thickness = thickness;
        if (Apply())
        {
            Log.Info($"Strip: {thickness} px kept free at the {(_top ? "top" : "bottom")} of the display at {monitor.Left},{monitor.Top}.");
        }
    }

    /// <summary>
    /// Drops and re-takes the reservation: Explorer's appbar list is empty after it restarts,
    /// and while its taskbar is gone AppBarLocal keeps the strip instead.
    /// </summary>
    internal void Reregister()
    {
        if (!_registered)
        {
            return;
        }

        Release();
        Set(_monitor, _dip, _top);
    }

    /// <summary>Gives the strip back. Safe to call when nothing is kept.</summary>
    internal void Release()
    {
        if (!_registered)
        {
            return;
        }

        APPBARDATA data = NewData();
        _registered = false;
        _granted = default;
        Shell32.SHAppBarMessage(Shell32.ABM_REMOVE, ref data);
        if (_hwnd != 0)
        {
            User32.ShowWindow(_hwnd, User32.SW_HIDE);
        }

        Log.Info("Strip: given back.");
    }

    public void Dispose()
    {
        Release();
        _subclass?.Dispose();
        _subclass = null;
        if (_hwnd != 0)
        {
            User32.DestroyWindow(_hwnd);
            _hwnd = 0;
        }
    }

    /// <summary>Asks Windows for the strip (it may shift it below other top app bars), then takes it.</summary>
    private bool Apply()
    {
        _applying = true;
        try
        {
            return ApplyPosition();
        }
        finally
        {
            _applying = false;
        }
    }

    private bool ApplyPosition()
    {
        APPBARDATA data = Proposed();
        Shell32.SHAppBarMessage(Shell32.ABM_QUERYPOS, ref data);
        if (_top)
        {
            data.rc.Bottom = data.rc.Top + _thickness;
        }
        else
        {
            data.rc.Top = data.rc.Bottom - _thickness;
        }

        if (!AppBarHost.IsOnMonitor(data.rc, _monitor)
            || Shell32.SHAppBarMessage(Shell32.ABM_SETPOS, ref data) == 0
            || !AppBarHost.IsOnMonitor(data.rc, _monitor))
        {
            _retryAfter = Environment.TickCount64 + 500;
            Release();
            Log.Warn($"Strip: Windows did not grant a strip on the display at {_monitor.Left},{_monitor.Top}.");
            return false;
        }
        _granted = data.rc;

        // The window goes where the strip is (see the class notes), then Windows is told it moved.
        if (!User32.SetWindowPos(_hwnd, HwndBottom, _granted.Left, _granted.Top, _granted.Width, _granted.Height,
            User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER | SwpShowWindow))
        {
            Log.Warn("Strip: its window could not be put on the strip (error " + Marshal.GetLastSystemError() + ").");
        }

        APPBARDATA moved = NewData();
        Shell32.SHAppBarMessage(AbmWindowPosChanged, ref moved);
        Applied?.Invoke();
        return true;
    }

    private APPBARDATA Proposed()
    {
        APPBARDATA data = NewData();
        data.uEdge = _top ? Shell32.ABE_TOP : Shell32.ABE_BOTTOM;
        data.rc = _monitor;
        if (_top)
        {
            data.rc.Bottom = _monitor.Top + _thickness;
        }
        else
        {
            data.rc.Top = _monitor.Bottom - _thickness;
        }

        return data;
    }

    /// <summary>The window that owns the AppBar and receives its notices: see-through and click-through.</summary>
    private bool EnsureWindow()
    {
        if (_hwnd != 0)
        {
            return true;
        }

        if (_windowFailed)
        {
            return false;
        }

        _hwnd = User32.CreateWindowEx(
            (uint)(User32.WS_EX_TOOLWINDOW | User32.WS_EX_NOACTIVATE | User32.WS_EX_LAYERED | User32.WS_EX_TRANSPARENT),
            "STATIC",
            "Machitan top strip",
            unchecked((uint)User32.WS_POPUP),
            0,
            0,
            0,
            0,
            0,
            0,
            Kernel32.GetModuleHandleW(null),
            0);
        if (_hwnd == 0)
        {
            _windowFailed = true;
            Log.Warn("Top strip: its window could not be made (error " + Marshal.GetLastPInvokeError() + "); no strip is kept.");
            return false;
        }

        // Fully see-through: shown on the strip, nothing of it is ever seen.
        User32.SetLayeredWindowAttributes(_hwnd, 0, 0, User32.LWA_ALPHA);
        _subclass = new WindowSubclass(_hwnd, OnMessage);
        return true;
    }

    private bool OnMessage(uint message, nint wParam, nint lParam, out nint result)
    {
        result = 0;
        if (message != CallbackMessage)
        {
            return false;
        }

        if ((uint)wParam == Shell32.ABN_POSCHANGED && Granted is not null && !_applying)
        {
            // Something else changed. Only act when Windows would now put the strip elsewhere,
            // so two app bars never keep answering each other.
            APPBARDATA data = Proposed();
            Shell32.SHAppBarMessage(Shell32.ABM_QUERYPOS, ref data);
            bool moved = (_top ? data.rc.Top != _granted.Top : data.rc.Bottom != _granted.Bottom)
                || data.rc.Left != _granted.Left || data.rc.Right != _granted.Right;
            if (moved)
            {
                Apply();
                Moved?.Invoke();
            }
        }

        return true;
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
