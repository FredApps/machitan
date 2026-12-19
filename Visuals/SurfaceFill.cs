using System;
using Machitan.Config;
using Machitan.Core;
using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace Machitan.Visuals;

/// <summary>
/// The fill behind a floating surface (Start menu boxes): acrylic when it is on and supported,
/// else a translucent colour at the Opacity setting. Used by the bar's segments and Start's boxes.
/// A fill that is replaced must be passed to <see cref="Release"/> first.
/// </summary>
internal static class SurfaceFill
{
    private static string _lastFillLog = string.Empty;

    internal static FrameworkElement Create(ShellSettings settings, bool dark, double radiusDip) =>
        Create(settings, dark, new CornerRadius(radiusDip));

    internal static FrameworkElement Create(ShellSettings settings, bool dark, CornerRadius radius)
    {
        bool acrylic = false;
        try
        {
            acrylic = settings.EnableAcrylic && DesktopAcrylicController.IsSupported();
        }
        catch (Exception ex)
        {
            Log.Warn("Could not ask Windows whether acrylic is supported; using a plain fill.", ex);
        }

        string fillLog = $"acrylic={acrylic} setting={settings.EnableAcrylic} opacity={settings.Opacity}";
        if (fillLog != _lastFillLog)
        {
            _lastFillLog = fillLog;
            Log.Info("Surface fill: " + fillLog + ".");
        }

        FrameworkElement fill;
        if (acrylic)
        {
            // One backdrop instance per element: each drives its own controller.
            fill = new SystemBackdropElement
            {
                CornerRadius = radius,
                SystemBackdrop = new PersistentAcrylicBackdrop
                {
                    UseDarkTint = dark,
                    TintStrength = (float)settings.Opacity,
                },
            };
        }
        else
        {
            byte alpha = (byte)Math.Round(settings.Opacity * 255);
            fill = new Border
            {
                CornerRadius = radius,
                Background = new SolidColorBrush(dark
                    ? ColorHelper.FromArgb(alpha, 32, 32, 32)
                    : ColorHelper.FromArgb(alpha, 243, 243, 243)),
            };
        }

        // A slight border and drop shadow on every floating surface, so segments
        // and boxes lift off the wallpaper instead of blending into it.
        var border = new Border
        {
            CornerRadius = radius,
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(dark
                ? ColorHelper.FromArgb(0x2E, 255, 255, 255)
                : ColorHelper.FromArgb(0x1F, 0, 0, 0)),
            IsHitTestVisible = false,
        };
        fill.Loaded += (_, _) =>
        {
            try
            {
                if (ElementCompositionPreview.GetElementVisual(fill) is not SpriteVisual visual)
                {
                    return;
                }

                DropShadow shadow = visual.Compositor.CreateDropShadow();
                shadow.BlurRadius = 12f;
                shadow.Offset = new Vector3(0f, 4f, 0f);
                shadow.Opacity = 0.28f;
                shadow.Color = Colors.Black;
                visual.Shadow = shadow;
            }
            catch (Exception ex)
            {
                Log.Warn("A surface shadow could not be added.", ex);
            }
        };

        var wrap = new Grid { IsHitTestVisible = false };
        wrap.Children.Add(fill);
        wrap.Children.Add(border);
        return wrap;
    }

    /// <summary>
    /// Detaches an acrylic fill's backdrop now, on the UI thread, before the fill is thrown
    /// away, so its controller is closed here rather than left for .NET to clean up later.
    /// Does nothing for a plain fill.
    /// </summary>
    internal static void Release(FrameworkElement? fill)
    {
        if (fill is Grid wrap && wrap.Children.Count > 0)
        {
            fill = wrap.Children[0] as FrameworkElement;
        }

        if (fill is not SystemBackdropElement element)
        {
            return;
        }

        try
        {
            if (element.SystemBackdrop is not null)
            {
                element.SystemBackdrop = null;
            }
        }
        catch (Exception ex)
        {
            Log.Warn("An acrylic fill could not be detached.", ex);
        }
    }
}
