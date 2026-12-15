using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Machitan.Core;
using Machitan.Interop;

namespace Machitan.Shell;

/// <summary>
/// Answers AppBar messages itself while Explorer's taskbar is gone (Settings > Desktop >
/// Replace Explorer, or Explorer simply not running): SHAppBarMessage delivers them to the
/// first "Shell_TrayWnd" window, which is Machitan's tray receiver, and with no Explorer to
/// relay them to somebody has to keep the work area. This keeps the list of registered app
/// bars, answers QUERYPOS/SETPOS/GETTASKBARPOS through the caller's shared answer block (made
/// for this process, so it locks directly - no relay copy), and writes the work area itself
/// with SPI_SETWORKAREA, the way WinRust's topbar does when it replaces Explorer.
///
/// Tray thread only (called from TrayIconService's WM_COPYDATA handler). When Explorer's
/// taskbar is back, messages go to AppBarRelay again and <see cref="Reset"/> drops this list;
/// the bars re-register with Explorer through the usual path.
/// </summary>
internal static unsafe class AppBarLocal
{
    // The 0x40-byte message shell32 builds (same layout AppBarRelay documents).
    private const int MessageSize = 0x40;
    private const int DataSize = 0x28;
    private const int OffCallback = 8;
    private const int OffEdge = 12;
    private const int OffRect = 16;
    private const int OffMessage = 0x28;
    private const int OffShared = 0x30;
    private const int OffProcess = 0x38;

    /// <summary>How close a strip's edge must sit to a monitor's edge to claim it (physical px).</summary>
    private const int EdgeSlack = 8;

    private sealed class Bar
    {
        internal uint Callback;
        internal uint Edge;
        internal RECT Rect;
    }

    private static readonly Dictionary<nint, Bar> s_bars = new();
    private static bool s_noted;

    /// <summary>Raised (on the tray thread) after the work area was rewritten; the shell re-fits windows on its UI thread.</summary>
    internal static event Action? WorkAreaChanged;

    /// <summary>
    /// Handles one AppBar COPYDATA when there is no Explorer taskbar to relay it to.
    /// Returns false for messages it does not understand (they fall through to the old path).
    /// </summary>
    internal static bool TryHandle(nint window, byte* bytes, int length, out nint result)
    {
        lock (s_bars)
        {
            return TryHandleCore(window, bytes, length, out result);
        }
    }

    private static bool TryHandleCore(nint window, byte* bytes, int length, out nint result)
    {
        result = 0;
        if (bytes == null || length != MessageSize)
        {
            return false;
        }

        uint message = ReadUInt(bytes, OffMessage);
        uint self = (uint)Environment.ProcessId;

        switch (message)
        {
            case Shell32.ABM_NEW:
                s_bars[window] = new Bar { Callback = ReadUInt(bytes, OffCallback) };
                Note("AppBar: " + Name(message) + " for window " + Hex(window) + " kept here; Explorer's taskbar is gone.");
                result = 1;
                return true;

            case Shell32.ABM_REMOVE:
                if (s_bars.Remove(window))
                {
                    ApplyWorkAreas();
                    NotifyOthers(window, 0);
                }

                result = 1;
                return true;

            case Shell32.ABM_QUERYPOS:
            case Shell32.ABM_SETPOS:
            case Shell32.ABM_GETTASKBARPOS:
                return Answer(window, bytes, message, self, out result);

            case Shell32.ABM_GETSTATE:
                result = 0; // no auto-hide state of our own to report
                return true;

            case Shell32.ABM_ACTIVATE:
            case Shell32.ABM_SETSTATE:
            case Shell32.ABM_GETAUTOHIDEBAH:
            case Shell32.ABM_SETAUTOHIDEBAH:
            case Shell32.ABM_WINDOWPOSCHANGED:
            case Shell32.ABM_GETAUTOHIDEBAR:
            case Shell32.ABM_SETAUTOHIDEBAR:
                if (message == Shell32.ABM_WINDOWPOSCHANGED && s_bars.TryGetValue(window, out Bar? movedBar))
                {
                    // The strip is what the message claims; an empty rect means "look at the window"
                    // (TopStrip sends it that way, and its window is exactly the strip).
                    RECT claimed = ReadRect(bytes, OffRect);
                    movedBar.Rect = claimed.Width > 0 && claimed.Height > 0
                        ? claimed
                        : User32.GetWindowRect(window, out RECT got) ? got : movedBar.Rect;
                    ApplyWorkAreas();
                    NotifyOthers(window, movedBar.Edge);
                }

                result = 1;
                return true;

            default:
                result = 1;
                return true;
        }
    }

    /// <summary>Explorer's taskbar is back (or Machitan is closing): this list is dropped.</summary>
    internal static void Reset()
    {
        lock (s_bars)
        {
            s_bars.Clear();
        }
    }

    private static bool Answer(nint window, byte* bytes, uint message, uint self, out nint result)
    {
        result = 0;
        long block = *(long*)(bytes + OffShared);
        if (block == 0 || *(uint*)(bytes + OffProcess) != self)
        {
            // No answer block this process can open. SETPOS still counts (its strip is kept);
            // QUERYPOS and GETTASKBARPOS have nothing to write back to, so they fall through.
            if (message == Shell32.ABM_SETPOS)
            {
                RegisterQuietly(window, bytes);
                result = 1;
                return true;
            }

            return false;
        }

        if (!s_bars.TryGetValue(window, out Bar? bar))
        {
            bar = new Bar { Callback = ReadUInt(bytes, OffCallback) };
            s_bars[window] = bar;
        }

        uint edge = ReadUInt(bytes, OffEdge);
        RECT rc = ReadRect(bytes, OffRect);

        if (message == Shell32.ABM_QUERYPOS)
        {
            rc = AdjustForOthers(window, rc, edge);
        }
        else if (message == Shell32.ABM_SETPOS)
        {
            bar.Edge = edge;
            bar.Rect = rc;
            bar.Callback = ReadUInt(bytes, OffCallback);
        }
        else // ABM_GETTASKBARPOS
        {
            rc = TaskbarRect();
        }

        void* view = Shlwapi.SHLockShared((nint)block, self);
        if (view == null)
        {
            return false;
        }

        try
        {
            byte* answer = (byte*)view;
            WriteRect(answer, OffRect, rc);
        }
        finally
        {
            Shlwapi.SHUnlockShared(view);
        }

        if (message == Shell32.ABM_SETPOS)
        {
            ApplyWorkAreas();
            NotifyOthers(window, edge);
        }

        result = 1;
        return true;
    }

    /// <summary>SETPOS for a bar this list never saw NEW for: keep it so its strip still counts.</summary>
    private static void RegisterQuietly(nint window, byte* bytes)
    {
        s_bars[window] = new Bar
        {
            Callback = ReadUInt(bytes, OffCallback),
            Edge = ReadUInt(bytes, OffEdge),
            Rect = ReadRect(bytes, OffRect),
        };
        ApplyWorkAreas();
    }

    /// <summary>Another app bar's strip on the same edge pushes this proposal inward (they stack). The asking bar's own strip does not count.</summary>
    private static RECT AdjustForOthers(nint window, RECT rc, uint edge)
    {
        int shift = 0;
        foreach (KeyValuePair<nint, Bar> pair in s_bars)
        {
            Bar other = pair.Value;
            if (pair.Key == window || other.Edge != edge || !Crosses(other.Rect, rc, edge))
            {
                continue;
            }

            int thickness = edge is Shell32.ABE_TOP or Shell32.ABE_BOTTOM ? other.Rect.Height : other.Rect.Width;
            shift += thickness;
        }

        if (shift == 0)
        {
            return rc;
        }

        return edge switch
        {
            Shell32.ABE_TOP => new RECT { Left = rc.Left, Top = rc.Top + shift, Right = rc.Right, Bottom = rc.Bottom + shift },
            Shell32.ABE_BOTTOM => new RECT { Left = rc.Left, Top = rc.Top - shift, Right = rc.Right, Bottom = rc.Bottom - shift },
            Shell32.ABE_LEFT => new RECT { Left = rc.Left + shift, Top = rc.Top, Right = rc.Right + shift, Bottom = rc.Bottom },
            _ => new RECT { Left = rc.Left - shift, Top = rc.Top, Right = rc.Right - shift, Bottom = rc.Bottom },
        };
    }

    /// <summary>True when two strips on the same edge overlap across the edge's run (x for top/bottom, y for left/right).</summary>
    private static bool Crosses(RECT a, RECT b, uint edge)
    {
        return edge is Shell32.ABE_TOP or Shell32.ABE_BOTTOM
            ? a.Left < b.Right && a.Right > b.Left
            : a.Top < b.Bottom && a.Bottom > b.Top;
    }

    /// <summary>The strip apps should keep clear as "the taskbar": the bottom bar on the primary monitor, else the first bar.</summary>
    private static RECT TaskbarRect()
    {
        RECT fallback = default;
        bool have = false;
        foreach (Bar bar in s_bars.Values)
        {
            if (!have)
            {
                fallback = bar.Rect;
                have = true;
            }

            nint monitor = User32.MonitorFromRect(ref bar.Rect, User32.MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (bar.Edge == Shell32.ABE_BOTTOM
                && User32.GetMonitorInfo(monitor, ref info)
                && (info.dwFlags & User32.MONITORINFOF_PRIMARY) != 0)
            {
                return bar.Rect;
            }
        }

        return fallback;
    }

    /// <summary>Tells every other registered bar that the appbar layout changed (ABN_POSCHANGED).</summary>
    private static void NotifyOthers(nint except, uint edge)
    {
        foreach (KeyValuePair<nint, Bar> pair in s_bars)
        {
            if (pair.Key == except || pair.Value.Callback == 0)
            {
                continue;
            }

            User32.PostMessageW(pair.Key, pair.Value.Callback, (nint)Shell32.ABN_POSCHANGED, (nint)edge);
        }
    }

    /// <summary>
    /// Recomputes every monitor's work area as its bounds minus the registered strips flush on
    /// its edges, and writes the ones that differ (SPI_SETWORKAREA is per-monitor: the rect's
    /// monitor decides). One WM_SETTINGCHANGE broadcast when anything changed.
    /// </summary>
    private static void ApplyWorkAreas()
    {
        List<DisplayMonitor> monitors;
        try
        {
            monitors = User32.AllMonitors();
        }
        catch (Exception)
        {
            return;
        }

        bool changed = false;
        foreach (DisplayMonitor monitor in monitors)
        {
            RECT want = monitor.Bounds;
            foreach (Bar bar in s_bars.Values)
            {
                if (!Claims(bar.Rect, monitor.Bounds, bar.Edge))
                {
                    continue;
                }

                switch (bar.Edge)
                {
                    case Shell32.ABE_TOP:
                        want.Top = Math.Max(want.Top, Math.Min(bar.Rect.Bottom, monitor.Bounds.Bottom));
                        break;
                    case Shell32.ABE_BOTTOM:
                        want.Bottom = Math.Min(want.Bottom, Math.Max(bar.Rect.Top, monitor.Bounds.Top));
                        break;
                    case Shell32.ABE_LEFT:
                        want.Left = Math.Max(want.Left, Math.Min(bar.Rect.Right, monitor.Bounds.Right));
                        break;
                    default:
                        want.Right = Math.Min(want.Right, Math.Max(bar.Rect.Left, monitor.Bounds.Left));
                        break;
                }
            }

            if (want.SameAs(monitor.Work))
            {
                continue;
            }

            if (User32.SystemParametersInfoW(User32.SPI_SETWORKAREA_UiAction, 0, &want, 0))
            {
                changed = true;
            }
        }

        if (changed)
        {
            User32.PostMessageW(User32.HWND_BROADCAST, User32.WM_SETTINGCHANGE, (nint)User32.SPI_SETWORKAREA, 0);
            Note("AppBar: work area rewritten for the screen(s) without Explorer's taskbar.");
            try
            {
                WorkAreaChanged?.Invoke();
            }
            catch (Exception)
            {
            }
        }
    }

    /// <summary>True when a registered strip sits on this monitor's edge (within slack) and overlaps it.</summary>
    private static bool Claims(RECT strip, RECT monitor, uint edge)
    {
        return edge switch
        {
            Shell32.ABE_TOP => strip.Top <= monitor.Top + EdgeSlack && strip.Bottom > monitor.Top
                && strip.Left < monitor.Right && strip.Right > monitor.Left,
            Shell32.ABE_BOTTOM => strip.Bottom >= monitor.Bottom - EdgeSlack && strip.Top < monitor.Bottom
                && strip.Left < monitor.Right && strip.Right > monitor.Left,
            Shell32.ABE_LEFT => strip.Left <= monitor.Left + EdgeSlack && strip.Right > monitor.Left
                && strip.Top < monitor.Bottom && strip.Bottom > monitor.Top,
            _ => strip.Right >= monitor.Right - EdgeSlack && strip.Left < monitor.Right
                && strip.Top < monitor.Bottom && strip.Bottom > monitor.Top,
        };
    }

    private static uint ReadUInt(byte* bytes, int offset) => *(uint*)(bytes + offset);

    private static int ReadInt(byte* bytes, int offset) => *(int*)(bytes + offset);

    private static RECT ReadRect(byte* bytes, int offset) => new()
    {
        Left = ReadInt(bytes, offset),
        Top = ReadInt(bytes, offset + 4),
        Right = ReadInt(bytes, offset + 8),
        Bottom = ReadInt(bytes, offset + 12),
    };

    private static void WriteRect(byte* bytes, int offset, RECT rect)
    {
        *(int*)(bytes + offset) = rect.Left;
        *(int*)(bytes + offset + 4) = rect.Top;
        *(int*)(bytes + offset + 8) = rect.Right;
        *(int*)(bytes + offset + 12) = rect.Bottom;
    }

    private static string Name(uint message)
    {
        return message switch
        {
            Shell32.ABM_NEW => "ABM_NEW",
            Shell32.ABM_REMOVE => "ABM_REMOVE",
            Shell32.ABM_QUERYPOS => "ABM_QUERYPOS",
            Shell32.ABM_SETPOS => "ABM_SETPOS",
            Shell32.ABM_GETSTATE => "ABM_GETSTATE",
            Shell32.ABM_GETTASKBARPOS => "ABM_GETTASKBARPOS",
            Shell32.ABM_SETSTATE => "ABM_SETSTATE",
            _ => "AppBar message " + message.ToString(CultureInfo.InvariantCulture),
        };
    }

    private static string Hex(nint value) => "0x" + value.ToString("X", CultureInfo.InvariantCulture);

    private static void Note(string line)
    {
        if (s_noted)
        {
            return;
        }

        s_noted = true;
        Log.Info(line);
    }
}
