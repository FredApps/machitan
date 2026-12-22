using System;
using System.Collections.Generic;
using System.Diagnostics;
using Machitan.Core;
using Machitan.Shell;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace Machitan.Visuals;

/// <summary>Compare window lifetime with process lifetime. No shell, settings or policy recovery.</summary>
internal static class AcrylicProbeWindow
{
    private const string ControlVariable = "MACHITAN_ACRYLIC_CONTROL";
    private static readonly List<Window> WindowsOpen = new();
    private static bool? s_saverOn;
    private static bool s_startedOn;
    private static bool s_compared;

    internal static void Show(bool wholeWindow)
    {
        bool control = Environment.GetEnvironmentVariable(ControlVariable) == "1";
        string label = control ? "C" : "A";
        Log.Info($"Acrylic spike: {label}; Windows {Environment.OSVersion.Version}; dark tint RGB 32, opacity 0.3; magenta fallback.");
        if (!DesktopAcrylicController.IsSupported())
        {
            Log.Warn("Acrylic spike: DesktopAcrylicController is unavailable; no visual result.");
            Application.Current.Exit();
            return;
        }

        Open(label, wholeWindow);
        var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        try
        {
            if (!EnergySaverSpike.StartWatching(on => queue.TryEnqueue(() =>
            {
                if (s_saverOn is null)
                {
                    s_startedOn = on;
                }

                s_saverOn = on;
                Log.Info($"Acrylic spike: {label}; Energy saver={(on ? "On" : "Off")}.");
            })))
            {
                Log.Warn("Acrylic spike: no Energy saver watcher; comparison unavailable.");
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Acrylic spike: could not watch Energy saver.", ex);
        }
    }

    private static void Open(string label, bool wholeWindow)
    {
        string mode = wholeWindow ? "Window" : "SystemBackdropElement";
        var window = new Window { Title = $"Machitan {label} - {mode} - {Environment.ProcessId}" };
        var root = new Grid { Background = new SolidColorBrush(Colors.Transparent) };
        window.Content = root;
        var backdrop = new ProbeBackdrop { Label = label };
        if (wholeWindow)
        {
            window.SystemBackdrop = backdrop;
        }
        else
        {
            root.Children.Add(new SystemBackdropElement { SystemBackdrop = backdrop });
        }

        if (label == "A")
        {
            // Wait for Sam's click, not the first (possibly transient) Off broadcast.
            root.Tapped += (_, _) => Compare(wholeWindow);
        }

        window.AppWindow.Resize(new SizeInt32(440, 260));
        window.Closed += (_, _) =>
        {
            Log.Info($"Acrylic spike: {label} closed.");
            WindowsOpen.Remove(window);
            if (WindowsOpen.Count == 0)
            {
                Application.Current.Exit();
            }
        };
        window.Activate();
        WindowsOpen.Add(window);
        Log.Info($"Acrylic spike: opened {label}; {mode}.");
    }

    private static void Compare(bool wholeWindow)
    {
        if (s_compared)
        {
            return;
        }

        if (!s_startedOn || s_saverOn != false)
        {
            Log.Warn("Acrylic spike: start A with saver on, turn it off, then click inside A.");
            return;
        }

        s_compared = true;
        try
        {
            Open("B", wholeWindow);
        }
        catch (Exception ex)
        {
            Log.Warn("Acrylic spike: could not open B in the original process.", ex);
        }

        try
        {
            // Same executable, same target and tint, but a fresh WinUI process. C cannot launch another copy.
            if (Environment.ProcessPath is not string exe)
            {
                Log.Warn("Acrylic spike: no executable path for C.");
                return;
            }

            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            start.ArgumentList.Add("--acrylic-spike");
            if (wholeWindow)
            {
                start.ArgumentList.Add("window");
            }
            start.Environment[ControlVariable] = "1";
            using Process? child = Process.Start(start);
            if (child is null)
            {
                Log.Warn("Acrylic spike: C did not start.");
                return;
            }

            Log.Info($"Acrylic spike: C launched as process {child.Id}.");
        }
        catch (Exception ex)
        {
            Log.Warn("Acrylic spike: could not start C in a fresh process.", ex);
        }
    }
}

internal sealed partial class ProbeBackdrop : SystemBackdrop
{
    internal string Label { get; init; } = string.Empty;
    private DesktopAcrylicController? _controller;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        try
        {
            base.OnTargetConnected(connectedTarget, xamlRoot);
            // Keep the thread-affine link alive. There are no old targets or controllers to recycle.
            BackdropKeeper.Hold(connectedTarget);
            var configuration = new SystemBackdropConfiguration
            {
                IsInputActive = true,
                Theme = SystemBackdropTheme.Dark,
            };
            _controller = new DesktopAcrylicController();
            _controller.SetSystemBackdropConfiguration(configuration);
            if (!_controller.AddSystemBackdropTarget(connectedTarget))
            {
                Log.Warn($"Acrylic spike: {Label} target rejected; no visual result.");
                return;
            }

            _controller.TintColor = ColorHelper.FromArgb(255, 32, 32, 32);
            _controller.FallbackColor = ColorHelper.FromArgb(255, 255, 0, 255);
            _controller.TintOpacity = 0.3f;
            _controller.LuminosityOpacity = 0.3f;
            Log.Info($"Acrylic spike: {Label} target attached. Judge blur, black or magenta visually.");
        }
        catch (Exception ex)
        {
            Log.Warn($"Acrylic spike: {Label} target setup failed; no visual result.", ex);
        }
    }

    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
    {
        // As in Machitan, the test configuration stays input-active even while Windows Settings has focus.
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        try
        {
            _controller?.RemoveSystemBackdropTarget(disconnectedTarget);
        }
        catch (Exception ex)
        {
            Log.Warn("Acrylic spike: target removal failed.", ex);
        }

        try
        {
            _controller?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn("Acrylic spike: controller cleanup failed.", ex);
        }

        _controller = null;
        try
        {
            base.OnTargetDisconnected(disconnectedTarget);
        }
        catch (Exception ex)
        {
            Log.Warn("Acrylic spike: backdrop disconnect failed.", ex);
        }
    }
}
