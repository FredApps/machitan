using Machitan.Visuals;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Machitan.Custom;

/// <summary>
/// Custom mode's black right-click menu (Settings / Remove), the same on the bar, Dynaland
/// and the corner widgets; and the look back to normal for menus used both ways.
/// </summary>
internal static class CustomMenus
{
    private static Style? _black;

    /// <summary>Black, white text, a faint white edge.</summary>
    internal static void MakeBlack(MenuFlyout menu)
    {
        if (_black is null)
        {
            var style = new Style(typeof(MenuFlyoutPresenter));
            style.Setters.Add(new Setter(FrameworkElement.RequestedThemeProperty, ElementTheme.Dark));
            style.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Colors.Black)));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, new SolidColorBrush(ColorHelper.FromArgb(60, 255, 255, 255))));
            style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(Radii.Medium)));
            _black = style;
        }

        menu.MenuFlyoutPresenterStyle = _black;
    }

    /// <summary>The menu's usual look (follows the theme).</summary>
    internal static void MakePlain(MenuFlyout menu)
    {
        menu.MenuFlyoutPresenterStyle = null;
    }

    /// <summary>
    /// Machitan's own menu look: the surfaces' fill (acrylic when on), slight border,
    /// medium radius, so a right-click menu matches the bar it came from.
    /// </summary>
    internal static void MakeThemed(MenuFlyout menu, Machitan.Config.ShellSettings settings, bool dark)
    {
        var style = new Style(typeof(MenuFlyoutPresenter));
        style.Setters.Add(new Setter(FrameworkElement.RequestedThemeProperty,
            dark ? ElementTheme.Dark : ElementTheme.Light));
        // Translucent like the surfaces. An AcrylicBrush here falls back to solid
        // black in a popup, which is not the same material at all.
        byte alpha = (byte)System.Math.Round(settings.Opacity * 255);
        Brush fill = new SolidColorBrush(dark
            ? ColorHelper.FromArgb(alpha, 32, 32, 32)
            : ColorHelper.FromArgb(alpha, 243, 243, 243));

        style.Setters.Add(new Setter(Control.BackgroundProperty, fill));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, new SolidColorBrush(dark
            ? ColorHelper.FromArgb(0x2E, 255, 255, 255)
            : ColorHelper.FromArgb(0x1F, 0, 0, 0))));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(Radii.Medium)));
        menu.MenuFlyoutPresenterStyle = style;
    }

    /// <summary>
    /// Fills <paramref name="menu"/> for custom mode: Settings and Remove for <paramref name="target"/>
    /// (when there is one), then Done.
    /// </summary>
    internal static void Fill(MenuFlyout menu, CustomMode mode, CustomTarget? target)
    {
        menu.Items.Clear();
        MakeBlack(menu);

        if (target is not null)
        {
            mode.Select(target);

            var settings = new MenuFlyoutItem { Text = Strings.BarSettings };
            settings.Click += (_, _) => mode.OpenPicker(CustomMode.PageOf(target.Piece));
            menu.Items.Add(settings);

            bool canRemove = mode.CanRemove(target);
            var remove = new MenuFlyoutItem
            {
                Text = target.Piece == CustomPiece.Group ? Strings.CmRemoveUngroup : Strings.CmRemove,
                IsEnabled = canRemove,
            };
            if (!canRemove)
            {
                ToolTipService.SetToolTip(remove, Strings.CmKeepOne);
            }

            remove.Click += (_, _) => mode.Remove(target);
            menu.Items.Add(remove);
            menu.Items.Add(new MenuFlyoutSeparator());
        }

        var done = new MenuFlyoutItem { Text = Strings.CmDoneCustomizing };
        done.Click += (_, _) => mode.Done();
        menu.Items.Add(done);
    }
}
