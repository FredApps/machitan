using System;
using System.Globalization;
using Machitan.Config;
using Machitan.Core;
using Machitan.Interop;
using Machitan.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Machitan.Bar;

/// <summary>
/// The corner indicators on the bar itself, for when their corner widget is off: the duo
/// ring's wifi + volume + battery as one segment (Settings > Widgets > Status ring off),
/// and the info line's date + time in two lines with the weather after it (info line off).
/// They sit after the tray bubble, in that order; the Show Desktop strip overlays the last
/// segment. A click on the ring segment sends Win+A, like the ring; a click on the clock
/// opens the calendar. Everything is torn down and rebuilt with the layout (BuildLayout),
/// so nothing polls while its segment is not on the bar.
/// </summary>
public sealed partial class BarWindow
{
    private DispatcherQueueTimer? _indicatorTimer;
    private NetworkMonitor? _barNetwork;
    private VolumeService? _barVolume;
    private NetworkState _barNet;
    private FontIcon? _barNetIcon;
    private FontIcon? _barVolumeIcon;
    private FontIcon? _barBatteryIcon;
    private TextBlock? _barBatteryText;
    private TextBlock? _barClockTime;
    private TextBlock? _barClockDate;
    private TextBlock? _barWeatherSymbol;
    private TextBlock? _barWeatherText;
    private bool _barWeatherWanted;

    /// <summary>Stops the indicator polling and lets the weather go. Called on every rebuild.</summary>
    private void StopIndicators()
    {
        _indicatorTimer?.Stop();
        _indicatorTimer = null;
        if (_barNetwork is not null)
        {
            _barNetwork.Changed -= OnBarNetworkChanged;
            _barNetwork.Dispose();
            _barNetwork = null;
        }

        _barVolume = null;
        _barNetIcon = null;
        _barVolumeIcon = null;
        _barBatteryIcon = null;
        _barBatteryText = null;
        _barClockTime = null;
        _barClockDate = null;
        _barWeatherSymbol = null;
        _barWeatherText = null;
        if (_barWeatherWanted)
        {
            _barWeatherWanted = false;
            _host.Weather.Changed -= OnBarWeatherChanged;
            _host.Weather.SetWanted(this, false);
        }
    }

    private void StartIndicatorTimer()
    {
        if (_indicatorTimer is not null)
        {
            return;
        }

        _indicatorTimer = DispatcherQueue.CreateTimer();
        _indicatorTimer.Interval = TimeSpan.FromSeconds(1);
        _indicatorTimer.Tick += (_, _) =>
        {
            UpdateRingIndicator();
            UpdateClockIndicator();
        };
        _indicatorTimer.Start();
    }

    private static FontIcon IndicatorGlyph(int codePoint, double size)
    {
        return new FontIcon
        {
            Glyph = ((char)codePoint).ToString(),
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = size,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    private Button MakeIndicatorButton(UIElement content, string name)
    {
        Button button = MakeBarButton(content, name);
        button.Width = double.NaN;
        button.MinWidth = _host.Settings.Current.IconSize + 20;
        button.Padding = new Thickness(8, 0, 8, 0);
        return button;
    }

    /// <summary>Wifi, volume and battery in one segment, in place of the corner duo ring.</summary>
    private FrameworkElement BuildRingIndicator()
    {
        _barNetIcon = IndicatorGlyph(0xE701, 16);
        _barVolumeIcon = IndicatorGlyph(0xE767, 16);
        _barBatteryIcon = IndicatorGlyph(0xE850, 18);
        _barBatteryText = new TextBlock
        {
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
        };

        StackPanel row = Row(6, _barNetIcon, _barVolumeIcon, _barBatteryIcon, _barBatteryText);
        Button button = MakeIndicatorButton(row, Strings.RingName);
        button.Click += (_, _) =>
        {
            if (_host.Custom.IsOn)
            {
                return;
            }

            // Windows' own quick settings, as the corner ring sends it.
            if (!KeyChord.SendWin('A'))
            {
                Log.Warn("Bar status segment clicked, but Windows did not take the Win+A key press.");
            }
        };

        _barVolume = new VolumeService();
        _barVolume.Connect();
        _barNetwork = new NetworkMonitor(DispatcherQueue);
        _barNet = _barNetwork.Current;
        _barNetwork.Changed += OnBarNetworkChanged;
        _barNetwork.Start();
        UpdateRingIndicator();
        StartIndicatorTimer();
        return button;
    }

    private void OnBarNetworkChanged(NetworkState state)
    {
        _barNet = state;
        UpdateRingIndicator();
    }

    private void UpdateRingIndicator()
    {
        if (_barNetIcon is null || _barVolumeIcon is null || _barBatteryIcon is null || _barBatteryText is null)
        {
            return;
        }

        try
        {
            _barNetIcon.Glyph = ((char)(_barNet.Kind switch
            {
                NetworkKind.WifiOff => 0xE709,
                NetworkKind.Wired => 0xE839,
                _ => 0xE701,
            })).ToString();
            _barNetIcon.Opacity = _barNet.Kind is NetworkKind.WifiConnected or NetworkKind.Wired ? 1 : 0.55;

            float level = 0;
            bool muted = false;
            bool known = _barVolume is not null && _barVolume.TryRead(out level, out muted);
            int percent = known ? Math.Clamp((int)Math.Round(level * 100), 0, 100) : 0;
            _barVolumeIcon.Glyph = ((char)(!known || muted || percent == 0 ? 0xE74F
                : percent <= 33 ? 0xE993
                : percent <= 66 ? 0xE994
                : 0xE995)).ToString();
            _barVolumeIcon.Opacity = known ? 1 : 0.55;

            bool hasBattery = false;
            int battery = -1;
            bool charging = false;
            if (Kernel32.GetSystemPowerStatus(out SYSTEM_POWER_STATUS status)
                && status.BatteryFlag != Kernel32.BATTERY_FLAG_UNKNOWN
                && (status.BatteryFlag & Kernel32.BATTERY_FLAG_NO_BATTERY) == 0
                && status.BatteryLifePercent != Kernel32.BATTERY_PERCENT_UNKNOWN)
            {
                hasBattery = true;
                battery = Math.Clamp((int)status.BatteryLifePercent, 0, 100);
                charging = (status.BatteryFlag & Kernel32.BATTERY_FLAG_CHARGING) != 0;
            }

            // No battery (a desktop) or not readable: left out, nothing made up.
            Visibility batteryShown = hasBattery ? Visibility.Visible : Visibility.Collapsed;
            _barBatteryIcon.Visibility = batteryShown;
            _barBatteryText.Visibility = batteryShown;
            if (hasBattery)
            {
                int step = Math.Clamp(battery / 10, 0, 10);
                _barBatteryIcon.Glyph = ((char)((charging ? 0xE85B : 0xE850) + step)).ToString();
                string text = battery.ToString(CultureInfo.CurrentCulture) + "%";
                if (_barBatteryText.Text != text)
                {
                    _barBatteryText.Text = text;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Bar: the status segment could not be updated.", ex);
        }
    }

    /// <summary>
    /// The date and time in two lines (time over date) with the weather after them, in place
    /// of the corner info line. Null when date, time and weather are all off.
    /// </summary>
    private FrameworkElement? BuildClockIndicator()
    {
        ShellSettings settings = _host.Settings.Current;
        if (!settings.InfoLineShowDate && !settings.InfoLineShowTime && !settings.InfoLineShowWeather)
        {
            return null;
        }

        _barClockTime = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _barClockDate = new TextBlock
        {
            FontSize = 11,
            Opacity = 0.8,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var lines = new StackPanel
        {
            Orientation = Orientation.Vertical,
            VerticalAlignment = VerticalAlignment.Center,
        };
        lines.Children.Add(_barClockTime);
        lines.Children.Add(_barClockDate);

        _barWeatherSymbol = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Symbol"),
            FontSize = 14,
            IsColorFontEnabled = false,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _barWeatherText = new TextBlock
        {
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
        };

        StackPanel row = Row(6, lines, _barWeatherSymbol, _barWeatherText);
        Button button = MakeIndicatorButton(row, Strings.InfoLineName);
        button.Click += (_, _) =>
        {
            if (_host.Custom.IsOn)
            {
                return;
            }

            // The info line is off, so its anchor is empty and the calendar opens by the bar.
            _host.ToggleCalendarFromBar(this);
        };

        if (settings.InfoLineShowWeather)
        {
            _barWeatherWanted = true;
            _host.Weather.UsePlace(settings.WeatherUseManualPlace, settings.WeatherLatitude, settings.WeatherLongitude);
            _host.Weather.Changed += OnBarWeatherChanged;
            _host.Weather.SetWanted(this, true);
        }

        UpdateClockIndicator();
        StartIndicatorTimer();
        return button;
    }

    private void OnBarWeatherChanged()
    {
        UpdateClockIndicator();
    }

    private void UpdateClockIndicator()
    {
        if (_barClockTime is null || _barClockDate is null || _barWeatherSymbol is null || _barWeatherText is null)
        {
            return;
        }

        try
        {
            ShellSettings settings = _host.Settings.Current;
            DateTime now = DateTime.Now;

            _barClockTime.Visibility = settings.InfoLineShowTime ? Visibility.Visible : Visibility.Collapsed;
            if (settings.InfoLineShowTime)
            {
                string time = now.ToString(settings.InfoLineShowSeconds ? "T" : "t", CultureInfo.CurrentCulture);
                if (_barClockTime.Text != time)
                {
                    _barClockTime.Text = time;
                }
            }

            _barClockDate.Visibility = settings.InfoLineShowDate ? Visibility.Visible : Visibility.Collapsed;
            if (settings.InfoLineShowDate)
            {
                DateTimeFormatInfo format = CultureInfo.CurrentCulture.DateTimeFormat;
                string monthDay = format.MonthDayPattern.Replace("MMMM", "MMM", StringComparison.Ordinal);
                string date = now.ToString("ddd", CultureInfo.CurrentCulture) + ", "
                    + now.ToString(monthDay, CultureInfo.CurrentCulture);
                if (_barClockDate.Text != date)
                {
                    _barClockDate.Text = date;
                }
            }

            WeatherReading? reading = settings.InfoLineShowWeather
                && _host.Weather.Current is { IsFresh: true } fresh ? fresh : null;
            Visibility weatherShown = reading is not null ? Visibility.Visible : Visibility.Collapsed;
            _barWeatherSymbol.Visibility = weatherShown;
            _barWeatherText.Visibility = weatherShown;
            if (reading is not null)
            {
                _barWeatherSymbol.Text = reading.Symbol;
                string text = Math.Round(reading.TemperatureC).ToString("0", CultureInfo.CurrentCulture) + " \u00B0C";
                if (_barWeatherText.Text != text)
                {
                    _barWeatherText.Text = text;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Bar: the clock segment could not be updated.", ex);
        }
    }
}
