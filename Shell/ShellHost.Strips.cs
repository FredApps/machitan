using System;
using System.Collections.Generic;
using Machitan.Config;
using Machitan.Core;
using Machitan.Interop;
using Machitan.Visuals;
using Machitan.Widgets;

namespace Machitan.Shell;

internal sealed partial class ShellHost
{
    private readonly Dictionary<RECT, EdgeStrip> _edgeStrips = new();

    private sealed class EdgeStrip
    {
        internal readonly TopStrip Reservation = new();
        internal TopStripCoverWindow? Cover;
        internal bool CoverFailed;
    }

    /// <summary>The reserved strip on this monitor and edge, in physical pixels.</summary>
    internal RECT? StripOn(RECT monitor, bool top) =>
        _edgeStrips.TryGetValue(monitor, out EdgeStrip? edge) && edge.Reservation.OnTop == top
            ? edge.Reservation.Granted : null;

    private Dictionary<RECT, double> PlanEdgeStrips(IReadOnlyList<User32.SpikeDisplay> displays, bool top)
    {
        var wanted = new Dictionary<RECT, double>();
        ShellSettings settings = Settings.Current;
        RECT barMonitor = BarMonitorBounds;

        Add(Resolve(settings.IndicatorDisplay), IndicatorStripDip(IndicatorPair(null), top));
        bool islandOnEdge = DynalandOnTop() == top;
        if (islandOnEdge && _dynaland is { WantsSpace: true } island)
        {
            Add(Resolve(settings.DynalandDisplay), island.StripNeedDip);
        }

        foreach (User32.SpikeDisplay display in displays)
        {
            string name = ShellSettings.NormalizeDisplay(ScreenPlacementSpike.ShortName(display.Name));
            if (display.Primary || !_displayCopies.TryGetValue(name, out DisplayCopy? copy))
            {
                continue;
            }

            if (settings.IndicatorDisplay == ShellSettings.AllDisplays)
            {
                Add(display.Bounds, IndicatorStripDip(IndicatorPair(name), top));
            }

            if (settings.DynalandDisplay == ShellSettings.AllDisplays && islandOnEdge
                && copy.Island is { WantsSpace: true } extra)
            {
                Add(display.Bounds, extra.StripNeedDip);
            }
        }

        return wanted;

        RECT Resolve(string choice)
        {
            if (choice.Length == 0)
            {
                return barMonitor;
            }

            return ScreenPlacementSpike.SelectDisplay(displays, choice == ShellSettings.AllDisplays ? "primary" : choice, out _)?.Bounds
                ?? barMonitor;
        }

        void Add(RECT monitor, double dip)
        {
            // Keep the experimental shell's existing single-strip behavior.
            if (dip > 0 && monitor.Width > 0 && (!ReplaceExplorerActive || monitor.SameAs(barMonitor)))
            {
                wanted[monitor] = Math.Max(wanted.GetValueOrDefault(monitor), dip);
            }
        }
    }

    private static double IndicatorStripDip(IEnumerable<CornerWidgetWindow?> widgets, bool top)
    {
        double dip = 0;
        foreach (CornerWidgetWindow? widget in widgets)
        {
            if (widget is { WantsSpace: true } && top == (widget.Corner is ScreenCorner.TopLeft or ScreenCorner.TopRight))
            {
                dip = Math.Max(dip, (2 * CornerWidgetWindow.EdgeMarginDip) + widget.LineHeightNowDip);
            }
        }

        return dip;
    }

    private void UpdateTopStrips()
    {
        ShellSettings settings = Settings.Current;
        if (_shuttingDown || MonitorSpike is not null || !settings.ReserveTopStrip)
        {
            ReleaseTopStrips();
            return;
        }

        bool top = settings.DockEdge != DockEdge.Top;
        Dictionary<RECT, double> wanted = PlanEdgeStrips(
            HasMonitorPlacement ? User32.EnumerateSpikeDisplays() : Array.Empty<User32.SpikeDisplay>(), top);

        foreach (RECT monitor in new List<RECT>(_edgeStrips.Keys))
        {
            if (!wanted.ContainsKey(monitor))
            {
                RemoveTopStrip(monitor);
            }
        }

        bool anyGranted = false;
        foreach ((RECT monitor, double dip) in wanted)
        {
            if (!_edgeStrips.TryGetValue(monitor, out EdgeStrip? edge))
            {
                edge = new EdgeStrip();
                edge.Reservation.Moved += QueueCornerLayout;
                edge.Reservation.Applied += FitMaximizedSoon;
                _edgeStrips.Add(monitor, edge);
            }

            RECT? before = edge.Reservation.Granted;
            edge.Reservation.Set(monitor, dip, top);
            RECT? after = edge.Reservation.Granted;
            anyGranted |= after.HasValue;
            if (!Nullable.Equals(before, after))
            {
                BarOnDisplay(monitor)?.RequestPlacement();
            }
        }

        if (!anyGranted)
        {
            StopWindowWatch();
            _fitTimer?.Stop();
        }
    }

    private void RemoveTopStrip(RECT monitor)
    {
        EdgeStrip edge = _edgeStrips[monitor];
        _edgeStrips.Remove(monitor);
        edge.Reservation.Dispose();
        if (edge.Cover is { } cover)
        {
            bool wasShown = cover.IsShown;
            CloseCopy(cover, window => window.Close());
            if (wasShown)
            {
                CoverChanged?.Invoke();
            }
        }
        BarOnDisplay(monitor)?.RequestPlacement();
    }

    private void ReleaseTopStrips()
    {
        foreach (RECT monitor in new List<RECT>(_edgeStrips.Keys))
        {
            RemoveTopStrip(monitor);
        }

        StopWindowWatch();
        _fitTimer?.Stop();
    }

    /// <summary>Raised when a strip cover appears, goes, moves, or changes colour.</summary>
    internal event Action? CoverChanged;

    internal CoverTint? CoverOver(RECT region)
    {
        foreach (EdgeStrip edge in _edgeStrips.Values)
        {
            if (edge.Cover is { IsShown: true } cover && edge.Reservation.Granted is RECT strip
                && region.Left < strip.Right && region.Right > strip.Left
                && region.Top < strip.Bottom && region.Bottom > strip.Top)
            {
                return cover.Tint;
            }
        }

        return null;
    }

    private void UpdateCovers()
    {
        bool changed = false;
        ShellSettings settings = Settings.Current;
        foreach ((RECT monitor, EdgeStrip edge) in _edgeStrips)
        {
            CoverTint? before = edge.Cover is { IsShown: true } cover ? cover.Tint : null;
            if (!settings.TopStripCover || _shuttingDown || edge.CoverFailed
                || edge.Reservation.Granted is not RECT strip || FullScreenOnDisplay(monitor))
            {
                edge.Cover?.HideCover();
                changed |= before.HasValue;
                continue;
            }

            try
            {
                edge.Cover ??= new TopStripCoverWindow();
                edge.Cover.AccentColour = Accent.Current;
                changed |= edge.Cover.ShowOver(strip, settings, edge.Reservation.Scale) || before != edge.Cover.Tint;
            }
            catch (Exception ex)
            {
                edge.CoverFailed = true;
                edge.Cover?.HideCover();
                changed |= before.HasValue;
                Log.Error("The top strip cover could not be shown on one display; it stays off there this run.", ex);
            }
        }

        if (changed)
        {
            _dynaland?.KeepOnTop();
            _infoLine?.KeepOnTop();
            _duoRing?.KeepOnTop();
            _sidebar?.KeepOnTop();
            foreach (DisplayCopy copy in _displayCopies.Values)
            {
                copy.Island?.KeepOnTop();
                copy.Info?.KeepOnTop();
                copy.Ring?.KeepOnTop();
            }
            CoverChanged?.Invoke();
        }
    }
}
