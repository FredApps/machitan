using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Threading.Tasks;
using Machitan.Core;
using Machitan.Shell;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Machitan.Widgets;

/// <summary>
/// The System usage widget (Widgets batch 2): the CPU load, the memory used and one drive's fill, from real counters (WMI for CPU and memory, DriveInfo for the disk), refreshed every 2 seconds while shown. The drive is its choice (Customize). Each row is its label and its numbers on one line, with its bar below them, running the full width of the row. The numbers sit after the percent (the CPU's speed, the memory's used and total, the drive's used and total). When Windows cannot be read, it says so instead of showing numbers. The bars are drawn, not a ProgressBar: the ProgressBar's track takes its width from the control's own Width, which was never set, so it stayed at its smallest size however wide its column was, and only a dot showed (Sam's screenshot, twice). Each bar here is a track Border that fills its row and a fill Border whose width is set from the track's measured width.
/// </summary>
internal sealed class SystemUsageWidget : WidgetView
{
    private const string DriveKey = "Drive";

    private readonly DispatcherQueueTimer _tick;
    private bool _busy;
    private TextBlock? _cpuValue;
    private TextBlock? _memoryValue;
    private TextBlock? _diskValue;
    private TextBlock? _none;
    private Border? _cpuTrack;
    private Border? _cpuFill;
    private Border? _memoryTrack;
    private Border? _memoryFill;
    private Border? _diskTrack;
    private Border? _diskFill;
    private double? _cpuPercent;
    private double? _memoryPercent;
    private double? _diskPercent;
    private StackPanel? _rows;

    internal SystemUsageWidget(ShellHost host, WidgetItem item)
        : base(host, item)
    {
        _tick = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _tick.Interval = TimeSpan.FromSeconds(2);
        _tick.IsRepeating = true;
        _tick.Tick += (_, _) => { _ = RefreshAsync(); };
    }

    internal override double DesktopHeightDip => 150;

    internal override bool HasOptions => true;

    internal override FrameworkElement Build()
    {
        (StackPanel cpuRow, _cpuValue, _cpuTrack, _cpuFill) = Row(Strings.WgSysCpu, () => _cpuPercent);
        (StackPanel memoryRow, _memoryValue, _memoryTrack, _memoryFill) = Row(Strings.WgSysMemory, () => _memoryPercent);
        (StackPanel diskRow, _diskValue, _diskTrack, _diskFill) = Row(Strings.WgSysDisk, () => _diskPercent);
        _rows = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        _rows.Children.Add(cpuRow);
        _rows.Children.Add(memoryRow);
        _rows.Children.Add(diskRow);
        _none = new TextBlock
        {
            Text = Strings.WgSysUnavailable,
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var panel = new Grid();
        panel.Children.Add(_rows);
        panel.Children.Add(_none);
        _ = RefreshAsync();
        return panel;
    }

    internal override void SetShown(bool shown)
    {
        if (shown)
        {
            _ = RefreshAsync();
            _tick.Start();
        }
        else
        {
            _tick.Stop();
        }
    }

    internal override FrameworkElement BuildOptions()
    {
        var drives = new List<(string Value, string Label)>();
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady)
            {
                continue;
            }

            string label = drive.Name;
            if (drive.VolumeLabel.Length > 0)
            {
                label += " (" + drive.VolumeLabel + ")";
            }

            drives.Add((drive.Name, label));
        }

        if (drives.Count == 0)
        {
            drives.Add((Drive(), Drive()));
        }

        return OptionsPanel(
            Choice(Strings.WgSysDrive, DriveKey, Drive(), drives.ToArray()),
            AlignChoice(withRight: false));
    }

    private protected override void ApplyOptions()
    {
        _ = RefreshAsync();
    }

    /// <summary>The drive it watches (the one Windows is on, unless another was picked).</summary>
    private string Drive()
    {
        string drive = Option(DriveKey, string.Empty);
        if (drive.Length > 0)
        {
            return drive;
        }

        return Path.GetPathRoot(Environment.SystemDirectory) ?? string.Empty;
    }

    /// <summary>One row: its label and its numbers on one line, with its bar below them, running the full width of the row.</summary>
    private (StackPanel Row, TextBlock Value, Border Track, Border Fill) Row(string label, Func<double?> getPercent)
    {
        var name = new TextBlock
        {
            Text = label,
            FontSize = 13,
            Width = 52,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var value = new TextBlock
        {
            FontSize = 13,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var head = new Grid { ColumnSpacing = 8 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.Children.Add(name);
        Grid.SetColumn(value, 1);
        head.Children.Add(value);

        Windows.UI.Color accent = AccentColor();
        var track = new Border
        {
            Height = 8,
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(ColorHelper.FromArgb(0x40, accent.R, accent.G, accent.B)),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(track, label);
        var fill = new Border
        {
            Height = 8,
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(accent),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Width = 0,
        };
        var bar = new Grid();
        bar.Children.Add(track);
        bar.Children.Add(fill);
        track.SizeChanged += (_, _) => SizeFill(track, fill, getPercent());

        var row = new StackPanel { Spacing = 2 };
        row.Children.Add(head);
        row.Children.Add(bar);
        return (row, value, track, fill);
    }

    /// <summary>The fill's width from the track's measured width and the percent (0 when there is none); only set when it changes, so a refresh does not lay the row out again.</summary>
    private static void SizeFill(Border track, Border fill, double? percent)
    {
        double width = percent is double p ? Math.Max(0, track.ActualWidth * Math.Clamp(p, 0, 100) / 100) : 0;
        if (fill.Width != width)
        {
            fill.Width = width;
        }
    }

    /// <summary>The accent colour (Windows' current one), for the bars.</summary>
    private static Windows.UI.Color AccentColor()
    {
        return Application.Current.Resources.TryGetValue("SystemAccentColor", out object? value) && value is Windows.UI.Color color
            ? color
            : ColorHelper.FromArgb(0xFF, 0x00, 0x78, 0xD4);
    }

    private async Task RefreshAsync()
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        try
        {
            string drive = Drive();
            (double? Cpu, double? Memory, double? Disk, string CpuDetail, string MemoryDetail, string DiskDetail) reading =
                await Task.Run(() => Read(drive));
            Show(reading);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>The counters, read off the UI thread (WMI can be slow); nulls when a counter cannot be read. The details are the numbers behind the percents (speed, used and total).</summary>
    private static (double? Cpu, double? Memory, double? Disk, string CpuDetail, string MemoryDetail, string DiskDetail) Read(string driveRoot)
    {
        double? cpu = null;
        string cpuDetail = string.Empty;
        try
        {
            using (var searcher = new ManagementObjectSearcher("SELECT LoadPercentage, CurrentClockSpeed, MaxClockSpeed FROM Win32_Processor"))
            using (ManagementObjectCollection results = searcher.Get())
            {
                double total = 0;
                double currentTotal = 0;
                double max = 0;
                int count = 0;
                foreach (ManagementBaseObject item in results)
                {
                    using (item)
                    {
                        if (Number(item, "LoadPercentage") is double load)
                        {
                            total += load;
                            count++;
                        }

                        if (Number(item, "CurrentClockSpeed") is double current)
                        {
                            currentTotal += current;
                        }

                        if (Number(item, "MaxClockSpeed") is double top && top > max)
                        {
                            max = top;
                        }
                    }
                }

                if (count > 0)
                {
                    cpu = total / count;
                    if (currentTotal > 0 && max > 0)
                    {
                        cpuDetail = Ghz(currentTotal / count) + "/" + Ghz(max) + " GHz";
                    }
                }
            }
        }
        catch (Exception)
        {
            // WMI could not read the processor: the CPU row says so; memory and disk are read below.
            cpu = null;
            cpuDetail = string.Empty;
        }

        double? memory = null;
        string memoryDetail = string.Empty;
        try
        {
            using (var searcher = new ManagementObjectSearcher("SELECT FreePhysicalMemory, TotalVisibleMemorySize FROM Win32_OperatingSystem"))
            using (ManagementObjectCollection results = searcher.Get())
            {
                foreach (ManagementBaseObject item in results)
                {
                    using (item)
                    {
                        if (Number(item, "FreePhysicalMemory") is double free
                            && Number(item, "TotalVisibleMemorySize") is double total
                            && total > 0)
                        {
                            memory = 100 * (1 - (free / total));
                            memoryDetail = Gb((total - free) / 1024 / 1024, oneDecimal: true) + "/" + Gb(total / 1024 / 1024, oneDecimal: true) + " GB";
                        }
                    }
                }
            }
        }
        catch (Exception)
        {
            memory = null;
            memoryDetail = string.Empty;
        }

        try
        {
            double? disk = null;
            string diskDetail = string.Empty;
            if (driveRoot.Length > 0)
            {
                try
                {
                    var drive = new DriveInfo(driveRoot);
                    if (drive.IsReady && drive.TotalSize > 0)
                    {
                        disk = 100 * (1 - ((double)drive.TotalFreeSpace / drive.TotalSize));
                        diskDetail = Gb((drive.TotalSize - drive.TotalFreeSpace) / 1073741824.0, oneDecimal: false) + "/" + Gb(drive.TotalSize / 1073741824.0, oneDecimal: false) + " GB";
                    }
                }
                catch (Exception)
                {
                    // A drive that went away: the row says so.
                }
            }

            return (cpu, memory, disk, cpuDetail, memoryDetail, diskDetail);
        }
        catch (Exception)
        {
            return (cpu, memory, null, cpuDetail, memoryDetail, string.Empty);
        }
    }

    /// <summary>A WMI number, whatever integer type Windows gives it; null when it is missing or not a number.</summary>
    private static double? Number(ManagementBaseObject item, string name)
    {
        object? value = item[name];
        if (value is null)
        {
            return null;
        }

        try
        {
            return Convert.ToDouble(value, CultureInfo.InvariantCulture);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>MHz as GHz with one decimal ("0.4", "5.0").</summary>
    private static string Ghz(double mhz)
    {
        return (mhz / 1000).ToString("0.0", CultureInfo.CurrentCulture);
    }

    /// <summary>GB with one decimal when asked ("13.6"), else whole ("312").</summary>
    private static string Gb(double gb, bool oneDecimal)
    {
        return gb.ToString(oneDecimal ? "0.0" : "0", CultureInfo.CurrentCulture);
    }

    private void Show((double? Cpu, double? Memory, double? Disk, string CpuDetail, string MemoryDetail, string DiskDetail) reading)
    {
        if (_rows is null || _none is null || _cpuValue is null || _memoryValue is null || _diskValue is null
            || _cpuTrack is null || _cpuFill is null || _memoryTrack is null || _memoryFill is null
            || _diskTrack is null || _diskFill is null)
        {
            return;
        }

        bool any = reading.Cpu is not null || reading.Memory is not null || reading.Disk is not null;
        _rows.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        _none.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        if (!any)
        {
            return;
        }

        _cpuPercent = reading.Cpu;
        _memoryPercent = reading.Memory;
        _diskPercent = reading.Disk;
        Set(_cpuTrack, _cpuFill, _cpuValue, reading.Cpu, reading.CpuDetail);
        Set(_memoryTrack, _memoryFill, _memoryValue, reading.Memory, reading.MemoryDetail);
        Set(_diskTrack, _diskFill, _diskValue, reading.Disk, reading.DiskDetail);
        HorizontalAlignment across = Across;
        _rows.HorizontalAlignment = across;
        _none.HorizontalAlignment = across;
    }

    private static void Set(Border track, Border fill, TextBlock value, double? percent, string detail)
    {
        string text = percent is double p ? Math.Round(p).ToString("0", CultureInfo.CurrentCulture) + "%" : "n/a";
        if (detail.Length > 0)
        {
            text += " " + detail;
        }

        if (value.Text != text)
        {
            value.Text = text;
        }

        SizeFill(track, fill, percent);
    }
}
