using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Machitan.Config;
using Machitan.Core;
using Machitan.Interop;
using Machitan.Shell;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Pickers;
using WinRT.Interop;
using Color = Windows.UI.Color;

namespace Machitan.Widgets;

/// <summary>
/// Machitan's own desktop for one monitor (Settings > Desktop > Replace Explorer): the
/// wallpaper (a still in any format Windows decodes, a video, or a plain colour) with the
/// user's own icons on it. It is a plain popup window that never activates, never shows in
/// Alt+Tab or on the bar, and keeps itself at the bottom of the stacking order - where
/// Explorer's Progman was. Shown while the setting is on even before Explorer closes (it sits
/// hidden under Progman until then), so there is no black flash in between.
/// </summary>
public sealed class DesktopWindow : Window
{
    private const uint WmWindowPosChanging = 0x0046;
    private const nint HwndBottom = 1;

    private const double IconWidthDip = 96;
    private const double IconHeightDip = 104;
    private const double IconImageDip = 36;
    private const double DragSlopDip = 4;

    private static readonly string[] VideoExtensions =
    {
        ".mp4", ".mov", ".mkv", ".avi", ".wmv", ".webm", ".m4v", ".mpg", ".mpeg",
    };

    private readonly ShellHost _host;
    private DisplayMonitor _monitor;
    private double _scale;
    private readonly nint _hwnd;
    private readonly Grid _root;
    private readonly Grid _wallpaper;
    private readonly Canvas _icons;
    private readonly Grid _folderLayer;
    private readonly StackPanel _folderGrid; // was WrapGrid: it stowed-crashes this window's XAML
    private readonly TextBlock _folderTitle;
    private string _openFolderId = string.Empty;
    private readonly Dictionary<FrameworkElement, DesktopIcon> _iconElements = new();
    private readonly WindowSubclass _subclass;
    private readonly List<MediaPlayer> _players = new();
    private bool _closed;
    private int _iconVersion;

    /// <summary>The icon element being dragged, and where the drag started.</summary>
    private FrameworkElement? _dragElement;
    private DesktopIcon? _dragIcon;
    private Point _dragStart;
    private double _dragLeft;
    private double _dragTop;
    private bool _dragMoved;

    internal DesktopWindow(ShellHost host, DisplayMonitor monitor)
    {
        _host = host;
        _monitor = monitor;
        Title = "Machitan Desktop";

        ExtendsContentIntoTitleBar = true;

        _root = new Grid { Background = new SolidColorBrush(DesktopColour()) };
        _wallpaper = new Grid();
        _icons = new Canvas();
        _root.Children.Add(_wallpaper);
        _root.Children.Add(_icons);

        // An opened folder is a panel on the desktop itself, not a second window: a second
        // Window stowed-crashes XAML while this never-activating window is in front.
        _folderGrid = new StackPanel();
        _folderTitle = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        // BISECT: Border+CornerRadius swapped for a plain Grid - a clip on this window may be the crash.
        var folderPanel = new Grid
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x20, 0x20, 0x20)),
            Padding = new Thickness(16),
            MaxWidth = 520,
        };
        folderPanel.Children.Add(new StackPanel
        {
            Children = { _folderTitle, _folderGrid },
        });
        var dim = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)) };
        folderPanel.HorizontalAlignment = HorizontalAlignment.Center;
        folderPanel.VerticalAlignment = VerticalAlignment.Center;
        folderPanel.Tapped += (_, e) => e.Handled = true; // taps inside stay; the dim area closes
        dim.Children.Add(folderPanel);
        dim.Tapped += (_, _) => CloseFolder();
        _folderLayer = new Grid { Visibility = Visibility.Collapsed }; // no Background: a full-screen transparent layer can force an alpha pass this window's composition cannot do
        _folderLayer.Children.Add(dim);
        _root.Children.Add(_folderLayer);

        _root.RightTapped += OnDesktopRightTapped;
        // Drag tracking lives on the root: without pointer capture a fast move leaves the
        // icon's bounds, and only the root sees every move and release.
        _root.PointerMoved += (_, e) => OnIconMoved(e);
        _root.PointerReleased += (_, e) => OnIconReleased(e);
        _root.PointerCanceled += (_, e) => OnIconReleased(e);
        Content = _root;

        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        ConfigureWindow(_hwnd);
        _subclass = new WindowSubclass(_hwnd, OnWindowMessage);

        _host.Settings.Changed += OnSettingsChanged;
        _host.DesktopIcons.Changed += RebuildIcons;
        Closed += (_, _) =>
        {
            _closed = true;
            _host.Settings.Changed -= OnSettingsChanged;
            _host.DesktopIcons.Changed -= RebuildIcons;
            foreach (MediaPlayer player in _players)
            {
                try
                {
                    player.Dispose();
                }
                catch (Exception)
                {
                }
            }

            _players.Clear();
            _subclass.Dispose();
        };

        _scale = Scale();
        AppWindow.MoveAndResize(new RectInt32(_monitor.Bounds.Left, _monitor.Bounds.Top, _monitor.Bounds.Width, _monitor.Bounds.Height));
        AppWindow.Show(false);
        User32.SetWindowPos(_hwnd, HwndBottom, 0, 0, 0, 0,
            User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER);

        ApplyWallpaper();
        RebuildIcons();
    }

    /// <summary>
    /// Lets go of the wallpaper's video before the window closes: a playing MediaPlayerElement
    /// can keep the window's last frame on screen after Close (the "stuck wallpaper" seen when
    /// Explorer came back).
    /// </summary>
    internal void PrepareClose()
    {
        if (_closed)
        {
            return;
        }

        _wallpaper.Children.Clear();
        foreach (MediaPlayer player in _players)
        {
            try
            {
                player.Dispose();
            }
            catch (Exception)
            {
            }
        }

        _players.Clear();
    }

    /// <summary>The monitor's device path ("\\.\DISPLAY1"), what icons and per-monitor wallpapers key on.</summary>
    internal string Device => _monitor.Device;

    /// <summary>The monitor's bounds in screen pixels: where its icons' X/Y are measured from.</summary>
    internal RECT MonitorBounds => _monitor.Bounds;

    /// <summary>The window handle (for peek at the desktop).</summary>
    internal nint Handle => _hwnd;

    internal bool IsPrimary => _monitor.Primary;

    /// <summary>DIP per physical pixel on this monitor.</summary>
    private double Scale()
    {
        uint dpi = User32.GetDpiForWindow(Handle);
        return (dpi == 0 ? 96 : dpi) / 96.0;
    }

    /// <summary>Re-fits the window when its monitor's bounds changed (resolution, arrangement).</summary>
    internal void SyncBounds(DisplayMonitor monitor)
    {
        double scale = Scale();
        bool changed = !_monitor.Bounds.SameAs(monitor.Bounds) || _monitor.Primary != monitor.Primary
            || Math.Abs(scale - _scale) > 0.001;
        _monitor = monitor;
        try
        {
            Windows.Graphics.PointInt32 at = AppWindow.Position;
            Windows.Graphics.SizeInt32 size = AppWindow.Size;
            if (at.X != monitor.Bounds.Left || at.Y != monitor.Bounds.Top
                || size.Width != monitor.Bounds.Width || size.Height != monitor.Bounds.Height)
            {
                AppWindow.MoveAndResize(new RectInt32(monitor.Bounds.Left, monitor.Bounds.Top, monitor.Bounds.Width, monitor.Bounds.Height));
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Desktop: the window could not follow its monitor.", ex);
        }

        if (changed)
        {
            _scale = scale;
            ApplyWallpaper();
            RebuildIcons();
        }
    }

    private void ConfigureWindow(nint hwnd)
    {
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = false;
        }

        // Tool window + no-activate: no Alt+Tab entry, no taskbar button, clicks never take
        // the keyboard away from what is in front.
        long exStyle = User32.GetWindowLongPtrW(hwnd, User32.GWL_EXSTYLE);
        exStyle |= User32.WS_EX_TOOLWINDOW | User32.WS_EX_NOACTIVATE;
        exStyle &= ~User32.WS_EX_APPWINDOW;
        User32.SetWindowLongPtrW(hwnd, User32.GWL_EXSTYLE, (nint)exStyle);

        // A plain popup: no caption, no resize edge, no border.
        long style = User32.GetWindowLongPtrW(hwnd, User32.GWL_STYLE);
        style &= ~(User32.WS_BORDER | User32.WS_DLGFRAME | User32.WS_THICKFRAME
            | User32.WS_SYSMENU | User32.WS_MINIMIZEBOX | User32.WS_MAXIMIZEBOX);
        style |= User32.WS_POPUP;
        User32.SetWindowLongPtrW(hwnd, User32.GWL_STYLE, (nint)style);
        User32.SetWindowPos(
            hwnd, 0, 0, 0, 0, 0,
            User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOZORDER | User32.SWP_NOACTIVATE | User32.SWP_FRAMECHANGED);

        int none = Dwmapi.DWMWA_COLOR_NONE;
        Dwmapi.DwmSetWindowAttribute(hwnd, Dwmapi.DWMWA_BORDER_COLOR, ref none, sizeof(int));
        int square = Dwmapi.DWMWCP_DONOTROUND;
        Dwmapi.DwmSetWindowAttribute(hwnd, Dwmapi.DWMWA_WINDOW_CORNER_PREFERENCE, ref square, sizeof(int));
    }

    /// <summary>Whatever moves it in the stacking order, it stays at the bottom (where Progman was).</summary>
    private bool OnWindowMessage(uint message, nint wParam, nint lParam, out nint result)
    {
        result = 0;
        if (message == WmWindowPosChanging && lParam != 0)
        {
            // WINDOWPOS: hwnd, hwndInsertAfter, x, y, cx, cy, flags.
            int flagsAt = (2 * IntPtr.Size) + 16;
            uint flags = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(lParam, flagsAt);
            if ((flags & User32.SWP_NOZORDER) == 0)
            {
                System.Runtime.InteropServices.Marshal.WriteIntPtr(lParam, IntPtr.Size, HwndBottom);
            }
        }
        else if (message == User32.WM_DISPLAYCHANGE || message == User32.WM_DPICHANGED)
        {
            _host.OwnDesktop?.SyncSoon();
        }

        return false;
    }

    private void OnSettingsChanged()
    {
        if (_closed)
        {
            return;
        }

        ApplyWallpaper();
        RebuildIcons(); // the icon view (stacked / line / icon-only) is a setting too
    }

    // ------------------------------------------------------------------ wallpaper

    /// <summary>The wallpaper file for this monitor: its own when per-monitor is on, else the shared one.</summary>
    private string WallpaperPath()
    {
        ShellSettings s = _host.Settings.Current;
        if (s.DesktopWallpaperPerMonitor && s.DesktopWallpaperByMonitor.Length > 0)
        {
            try
            {
                if (JsonNode.Parse(s.DesktopWallpaperByMonitor) is JsonObject map
                    && map[_monitor.Device] is JsonValue value
                    && value.TryGetValue(out string? path)
                    && !string.IsNullOrWhiteSpace(path))
                {
                    return path;
                }
            }
            catch (Exception)
            {
                // A hand-edited value that is not JSON falls back to the shared wallpaper.
            }
        }

        return s.DesktopWallpaper;
    }

    private void ApplyWallpaper()
    {
        if (_closed)
        {
            return;
        }

        _wallpaper.Children.Clear();
        foreach (MediaPlayer player in _players)
        {
            try
            {
                player.Dispose();
            }
            catch (Exception)
            {
            }
        }

        _players.Clear();

        string path = WallpaperPath();
        if (path.Length == 0 || !File.Exists(path))
        {
            return;
        }

        ShellSettings s = _host.Settings.Current;
        string extension = Path.GetExtension(path);
        bool wantsVideo = s.DesktopWallpaperVideo && Array.IndexOf(VideoExtensions, extension.ToLowerInvariant()) >= 0;
        if (wantsVideo)
        {
            ShowVideo(path, s.DesktopWallpaperFit);
        }
        else
        {
            ShowImage(path, s.DesktopWallpaperFit);
        }
    }

    private void ShowImage(string path, DesktopWallpaperFit fit)
    {
        try
        {
            var bitmap = new BitmapImage { DecodePixelWidth = _monitor.Bounds.Width };
            bitmap.ImageOpened += (_, _) =>
            {
                if (_closed || fit != DesktopWallpaperFit.Tile)
                {
                    return;
                }

                SwapToTile(bitmap);
            };
            bitmap.UriSource = LocalFileUri.Of(path);

            if (fit == DesktopWallpaperFit.Tile)
            {
                // The tile swap happens in ImageOpened; show the plain image until then.
                _wallpaper.Children.Add(new Image
                {
                    Source = bitmap,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }
            else
            {
                _wallpaper.Children.Add(new Image
                {
                    Source = bitmap,
                    Stretch = StretchFor(fit),
                    HorizontalAlignment = fit == DesktopWallpaperFit.Center ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
                    VerticalAlignment = fit == DesktopWallpaperFit.Center ? VerticalAlignment.Center : VerticalAlignment.Stretch,
                });
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Desktop: the wallpaper could not be shown (" + ex.GetType().Name + ").");
        }
    }

    /// <summary>Tiles the already-decoded image at its own size (ImageBrush's standard tile).</summary>
    private void SwapToTile(BitmapImage bitmap)
    {
        int at = _wallpaper.Children.Count - 1;
        if (at < 0 || _wallpaper.Children[at] is not Image image || !ReferenceEquals(image.Source, bitmap))
        {
            return;
        }

        _wallpaper.Children.RemoveAt(at);
        // WinUI's ImageBrush cannot tile; the tile is a grid of images sharing one decode.
        var tile = new Canvas();
        double scale = Scale();
        // shortcut: pixel size as DIP (a wallpaper with odd DPI metadata tiles a little off), upgrade if it shows
        double imageWidth = Math.Max(1, bitmap.PixelWidth);
        double imageHeight = Math.Max(1, bitmap.PixelHeight);
        int across = (int)Math.Ceiling(_monitor.Bounds.Width / scale / Math.Max(1, imageWidth));
        int down = (int)Math.Ceiling(_monitor.Bounds.Height / scale / Math.Max(1, imageHeight));
        if (across * down > 600)
        {
            // A tiny image would need hundreds of tiles; fill instead (logged once is noise).
            _wallpaper.Children.Add(new Image
            {
                Source = bitmap,
                Stretch = Stretch.UniformToFill,
            });
            return;
        }

        for (int y = 0; y < down; y++)
        {
            for (int x = 0; x < across; x++)
            {
                var tileImage = new Image { Source = bitmap, Stretch = Stretch.None };
                Canvas.SetLeft(tileImage, x * imageWidth);
                Canvas.SetTop(tileImage, y * imageHeight);
                tile.Children.Add(tileImage);
            }
        }

        _wallpaper.Children.Add(tile);
    }

    private void ShowVideo(string path, DesktopWallpaperFit fit)
    {
        try
        {
            var player = new MediaPlayer
            {
                AutoPlay = true,
                IsLoopingEnabled = true,
                Volume = 0,
            };
            player.Source = MediaSource.CreateFromUri(LocalFileUri.Of(path));
            _players.Add(player);

            var element = new MediaPlayerElement
            {
                AreTransportControlsEnabled = false,
                Stretch = fit == DesktopWallpaperFit.Tile ? Stretch.UniformToFill : StretchFor(fit),
                HorizontalAlignment = fit == DesktopWallpaperFit.Center ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
                VerticalAlignment = fit == DesktopWallpaperFit.Center ? VerticalAlignment.Center : VerticalAlignment.Stretch,
            };
            element.SetMediaPlayer(player);
            _wallpaper.Children.Add(element);
        }
        catch (Exception ex)
        {
            Log.Warn("Desktop: the video wallpaper could not be played (" + ex.GetType().Name + ").");
            ShowImage(path, fit);
        }
    }

    private static Stretch StretchFor(DesktopWallpaperFit fit)
    {
        return fit switch
        {
            DesktopWallpaperFit.Fit => Stretch.Uniform,
            DesktopWallpaperFit.Stretch => Stretch.Fill,
            DesktopWallpaperFit.Center => Stretch.None,
            _ => Stretch.UniformToFill,
        };
    }

    /// <summary>The plain colour under everything: Windows' own background colour.</summary>
    private static Color DesktopColour()
    {
        try
        {
            return new Windows.UI.ViewManagement.UISettings()
                .GetColorValue(Windows.UI.ViewManagement.UIColorType.Background);
        }
        catch (Exception)
        {
            return Color.FromArgb(255, 32, 32, 32);
        }
    }

    // ------------------------------------------------------------------ icons

    private bool IconOnThisMonitor(DesktopIcon icon)
    {
        // Icons inside a folder live in its window, not on the desktop.
        if (icon.Folder.Length > 0)
        {
            return false;
        }

        if (icon.Monitor.Length == 0)
        {
            return _monitor.Primary;
        }

        return string.Equals(icon.Monitor, _monitor.Device, StringComparison.OrdinalIgnoreCase);
    }

    private void RebuildIcons()
    {
        if (_closed)
        {
            return;
        }

        _icons.Children.Clear();
        _iconElements.Clear();
        _iconVersion++;
        double scale = Scale();
        foreach (DesktopIcon icon in _host.DesktopIcons.Items)
        {
            if (!IconOnThisMonitor(icon))
            {
                continue;
            }

            FrameworkElement element = MakeIcon(icon, scale);
            Canvas.SetLeft(element, (icon.X ?? 24) / scale);
            Canvas.SetTop(element, (icon.Y ?? 24) / scale);
            _icons.Children.Add(element);
            _iconElements[element] = icon;
            _ = LoadIconAsync(icon, element, _iconVersion, scale);
        }

        RefreshFolderOverlay();
    }

    private FrameworkElement MakeIcon(DesktopIcon icon, double scale)
    {
        string name = IconName(icon);
        DesktopIconView view = _host.Settings.Current.DesktopIconView;
        if (icon.IsFolder)
        {
            view = DesktopIconView.Stacked;
        }

        var root = new Grid();
        FrameworkElement picture;
        TextBlock? label = null;

        if (view == DesktopIconView.Line)
        {
            // Picture and name on one row, like a list entry.
            root.Width = 200;
            root.Height = 34;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            picture = MakeIconPicture(icon, 26);
            label = new TextBlock
            {
                Text = name,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                Foreground = new SolidColorBrush(Colors.White),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            line.Children.Add(picture);
            line.Children.Add(label);
            root.Children.Add(line);
        }
        else if (view == DesktopIconView.IconOnly)
        {
            root.Width = 56;
            root.Height = 56;
            picture = MakeIconPicture(icon, 44);
            picture.HorizontalAlignment = HorizontalAlignment.Center;
            picture.VerticalAlignment = VerticalAlignment.Center;
            root.Children.Add(picture);
            ToolTipService.SetToolTip(root, name);
        }
        else
        {
            root.Width = IconWidthDip;
            root.Height = IconHeightDip;
            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            picture = MakeIconPicture(icon, IconImageDip);
            label = new TextBlock
            {
                Text = name,
                FontSize = 11,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = IconWidthDip - 8,
                Margin = new Thickness(0, 4, 0, 0),
                Foreground = new SolidColorBrush(Colors.White),
            };
            stack.Children.Add(picture);
            stack.Children.Add(label);
            root.Children.Add(stack);
        }

        AutomationProperties.SetName(root, name);
        root.Tag = picture.Tag; // the thumbnail's image + glyph, for LoadIconAsync
        root.PointerPressed += (sender, e) => OnIconPressed(root, icon, e);
        root.DoubleTapped += (_, _) => OpenIcon(icon);
        root.RightTapped += (_, e) =>
        {
            e.Handled = true;
            ShowIconMenu(root, icon);
        };
        return root;
    }

    /// <summary>The icon's picture: its thumbnail once loaded, a glyph until then (and for folders and shell: targets).</summary>
    private FrameworkElement MakeIconPicture(DesktopIcon icon, double size)
    {
        var picture = new Grid { Width = size, Height = size };
        var glyph = new FontIcon
        {
            Glyph = icon.IsFolder ? "\uE838" : "\uE8B7",
            FontSize = size * 0.72,
            Foreground = new SolidColorBrush(Colors.White),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Visible,
        };
        var image = new Image
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Visibility = Visibility.Collapsed,
        };
        picture.Children.Add(glyph);
        picture.Children.Add(image);
        picture.Tag = (image, glyph);
        return picture;
    }

    private async Task LoadIconAsync(DesktopIcon icon, FrameworkElement element, int version, double scale)
    {
        if (element.Tag is not (Image image, FontIcon glyph))
        {
            return;
        }

        try
        {
            if (icon.IsFolder || icon.Target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                return; // the glyph stays
            }

            double pixels = IconImageDip * scale;
            // Links have no content thumbnail; their icon comes from FileIcon only.
            string extension = Path.GetExtension(icon.Target);
            bool link = extension is ".lnk" or ".url" or ".website";
            string target = icon.Target;
            (IconPixels? Pixels, bool Exists, bool Folder) prepared = await Task.Run(() =>
            {
                IconPixels? found = FileIcon(target, pixels);
                if (found is not null || link)
                {
                    return (found, found is not null, false);
                }

                bool folder = Directory.Exists(target);
                return (null, folder || File.Exists(target), folder);
            });
            if (_closed || version != _iconVersion)
            {
                return;
            }

            ImageSource? source = prepared.Pixels is null ? null : ToBitmap(prepared.Pixels);
            if (source is null && !link && prepared.Exists)
            {
                source = await ThumbnailAsync(target, pixels, prepared.Folder);
            }

            if (source is null || _closed || version != _iconVersion)
            {
                return;
            }

            image.Source = source;
            glyph.Visibility = Visibility.Collapsed;
            image.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Machitan.Core.Log.Warn("Desktop: an icon thumbnail failed (" + ex.GetType().Name + ").");
        }
    }

    /// <summary>The icon a shortcut or program file carries (what Explorer shows for it), or null.</summary>
    private static IconPixels? FileIcon(string target, double pixels)
    {
        try
        {
            target = target.Replace('/', '\\');
            int size = IconService.PickSize((int)Math.Ceiling(pixels));
            string? path = target;
            int index = 0;
            string extension = Path.GetExtension(target);
            if (extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                ShortcutInfo? info = ShortcutReader.Read(target);
                if (info is null)
                {
                    Machitan.Core.Log.Info("Desktop icon: the shortcut could not be read.");
                    return null;
                }

                path = info.IconPath;
                index = info.IconIndex;
                if (string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(info.TargetPath))
                {
                    path = info.TargetPath;
                }
            }

            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

            string ext = Path.GetExtension(path);
            if (ext is not (".exe" or ".dll" or ".ico" or ".cpl" or ".scr" or ".msi"))
            {
                return null;
            }

            IconPixels? icon = IconReader.FromExecutable(path, size, index);
            if (icon is null)
            {
                Machitan.Core.Log.Info("Desktop icon: the target has no icon.");
            }

            return icon;
        }
        catch (Exception ex)
        {
            Machitan.Core.Log.Warn("Desktop icon: the icon could not be read (" + ex.GetType().Name + ").");
            return null;
        }
    }

    /// <summary>The file's content thumbnail (photos, videos), as Windows draws it; null when there is none.</summary>
    private static async Task<ImageSource?> ThumbnailAsync(string target, double pixels, bool folder)
    {
        // StorageFile insists on backslashes; a "/" path is refused as invalid.
        string path = target.Replace('/', '\\');
        uint size = (uint)Math.Ceiling(pixels);
        StorageItemThumbnail? thumbnail;
        if (folder)
        {
            StorageFolder item = await StorageFolder.GetFolderFromPathAsync(path);
            thumbnail = await item.GetThumbnailAsync(ThumbnailMode.SingleItem, size, ThumbnailOptions.ResizeThumbnail);
        }
        else
        {
            StorageFile item = await StorageFile.GetFileFromPathAsync(path);
            thumbnail = await item.GetThumbnailAsync(ThumbnailMode.SingleItem, size, ThumbnailOptions.ResizeThumbnail);
        }

        using (thumbnail)
        {
            if (thumbnail is null || thumbnail.Size == 0)
            {
                Machitan.Core.Log.Info("Desktop icon: no thumbnail" + (thumbnail is null ? "." : " (size " + thumbnail.Size + ")."));
                return null;
            }

            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(thumbnail);
            return bitmap;
        }
    }

    private static WriteableBitmap ToBitmap(IconPixels pixels)
    {
        var bitmap = new WriteableBitmap(pixels.Width, pixels.Height);
        using (Stream stream = bitmap.PixelBuffer.AsStream())
        {
            stream.Write(pixels.Bgra, 0, pixels.Bgra.Length);
        }

        bitmap.Invalidate();
        return bitmap;
    }

    private static string IconName(DesktopIcon icon)
    {
        if (icon.Name.Length > 0)
        {
            return icon.Name;
        }

        string target = icon.Target;
        if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            int slash = target.LastIndexOf('\\');
            return slash >= 0 ? target[(slash + 1)..] : target;
        }

        string name = Path.GetFileName(target);
        string extension = Path.GetExtension(name);
        if (extension is ".lnk" or ".exe" or ".url" or ".bat" or ".cmd" or ".ps1" or ".msi" or ".appref-ms")
        {
            name = Path.GetFileNameWithoutExtension(name);
        }

        return name.Length == 0 ? target : name;
    }

    private void OnIconPressed(FrameworkElement element, DesktopIcon icon, PointerRoutedEventArgs e)
    {
        if (!e.GetCurrentPoint(element).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _dragElement = element;
        _dragIcon = icon;
        _dragMoved = false;
        Point at = e.GetCurrentPoint(_icons).Position;
        _dragStart = at;
        _dragLeft = Canvas.GetLeft(element);
        _dragTop = Canvas.GetTop(element);
    }

    private void OnIconMoved(PointerRoutedEventArgs e)
    {
        if (_dragElement is null || _dragIcon is null)
        {
            return;
        }

        Point at = e.GetCurrentPoint(_icons).Position;
        double dx = at.X - _dragStart.X;
        double dy = at.Y - _dragStart.Y;
        if (!_dragMoved && Math.Abs(dx) + Math.Abs(dy) < DragSlopDip)
        {
            return;
        }

        if (!_dragMoved)
        {
            // Capture only once it is a drag: capturing on press swallows DoubleTapped.
            _dragElement.CapturePointer(e.Pointer);
        }

        _dragMoved = true;
        Canvas.SetLeft(_dragElement, Math.Max(0, _dragLeft + dx));
        Canvas.SetTop(_dragElement, Math.Max(0, _dragTop + dy));
    }

    private void OnIconReleased(PointerRoutedEventArgs e)
    {
        if (_dragElement is null)
        {
            return;
        }

        if (_dragMoved)
        {
            _dragElement.ReleasePointerCapture(e.Pointer);
        }

        FrameworkElement element = _dragElement;
        DesktopIcon icon = _dragIcon!;
        _dragElement = null;
        _dragIcon = null;

        if (_dragMoved)
        {
            Point at = e.GetCurrentPoint(_root).Position;
            DesktopIcon? droppedOn = IconAt(at, except: icon.Id);
            if (droppedOn is not null && TryDropOn(icon, droppedOn, at))
            {
                return; // foldered: the rebuild puts the icon away
            }

            double scale = Scale();
            _host.DesktopIcons.Move(icon.Id,
                (int)Math.Round(Canvas.GetLeft(element) * scale),
                (int)Math.Round(Canvas.GetTop(element) * scale));
        }

        _dragMoved = false;
    }

    /// <summary>The desktop icon under a point (its element's top-left area counts), or null.</summary>
    private DesktopIcon? IconAt(Point at, string except)
    {
        foreach (DependencyObject hit in VisualTreeHelper.FindElementsInHostCoordinates(at, _root))
        {
            // The hit can be a label or picture inside the icon: climb to the icon's root.
            for (DependencyObject? at2 = hit; at2 is not null; at2 = VisualTreeHelper.GetParent(at2))
            {
                if (at2 is FrameworkElement element
                    && _iconElements.TryGetValue(element, out DesktopIcon? icon))
                {
                    if (icon.Id != except)
                    {
                        return icon;
                    }

                    break;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// An icon let go on another one (Android's app folders): onto a folder it joins it, onto a
    /// plain icon a new folder holding both appears where it was dropped. False: just a move.
    /// </summary>
    private bool TryDropOn(DesktopIcon dragged, DesktopIcon target, Point at)
    {
        if (dragged.IsFolder)
        {
            return false; // folders do not nest
        }

        if (target.IsFolder)
        {
            _host.DesktopIcons.SetFolder(dragged.Id, target.Id);
            return true;
        }

        double scale = Scale();
        return _host.DesktopIcons.CreateFolder(Strings.DtFolderUntitled, _monitor.Device,
            (int)Math.Round(at.X * scale), (int)Math.Round(at.Y * scale),
            new[] { dragged.Id, target.Id }) is not null;
    }

    private void ShowIconMenu(FrameworkElement element, DesktopIcon icon)
    {
        var menu = new MenuFlyout();
        var open = new MenuFlyoutItem { Text = Strings.DtIconOpen };
        AutomationProperties.SetName(open, Strings.DtIconOpen);
        open.Click += (_, _) => OpenIcon(icon);
        menu.Items.Add(open);

        if (icon.IsFolder)
        {
            var rename = new MenuFlyoutItem { Text = Strings.StartRenameCategory };
            AutomationProperties.SetName(rename, Strings.StartRenameCategory);
            rename.Click += (_, _) => _ = RenameFolderAsync(icon);
            menu.Items.Add(rename);

            var remove = new MenuFlyoutItem { Text = Strings.DtFolderRemove };
            AutomationProperties.SetName(remove, Fmt.F(Strings.DtFolderRemoveName, IconName(icon)));
            remove.Click += (_, _) => _host.DesktopIcons.Remove(icon.Id);
            menu.Items.Add(remove);
        }
        else
        {
            var remove = new MenuFlyoutItem { Text = Strings.DtIconRemove };
            AutomationProperties.SetName(remove, Fmt.F(Strings.DtIconRemoveName, IconName(icon)));
            remove.Click += (_, _) => _host.DesktopIcons.Remove(icon.Id);
            menu.Items.Add(remove);
        }

        menu.ShowAt(element);
    }

    /// <summary>Asks for a folder's new name; empty keeps it unnamed.</summary>
    private async Task RenameFolderAsync(DesktopIcon folder)
    {
        var box = new TextBox { Text = folder.Name, MaxLength = 200 };
        var dialog = new ContentDialog
        {
            Title = Strings.StartRenameCategory,
            Content = box,
            PrimaryButtonText = Strings.DtSave,
            CloseButtonText = Strings.Cancel,
            XamlRoot = _root.XamlRoot,
        };
        AutomationProperties.SetName(box, Strings.DtFolderName);

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            _host.DesktopIcons.SetName(folder.Id, box.Text);
        }
    }

    private void OpenIcon(DesktopIcon icon)
    {
        if (icon.IsFolder)
        {
            OpenFolder(icon);
            return;
        }

        DesktopOpen.Open(icon);
    }

    /// <summary>Shows the folder's icons in a panel over the desktop; tapping the dim area closes it.</summary>
    private void OpenFolder(DesktopIcon folder)
    {
        _openFolderId = folder.Id;
        RefreshFolderOverlay();
        _folderLayer.Visibility = Visibility.Visible;
    }

    private void CloseFolder()
    {
        _openFolderId = string.Empty;
        _folderLayer.Visibility = Visibility.Collapsed;
    }

    /// <summary>Rebuilds the open folder's panel when the icon store changes; closes it if the folder is gone.</summary>
    private void RefreshFolderOverlay()
    {
        if (_openFolderId.Length == 0)
        {
            return;
        }

        DesktopIcon? folder = null;
        foreach (DesktopIcon icon in _host.DesktopIcons.Items)
        {
            if (icon.Id == _openFolderId)
            {
                folder = icon;
                break;
            }
        }

        if (folder is null)
        {
            CloseFolder();
            return;
        }

        _folderTitle.Text = IconName(folder);
        AutomationProperties.SetName(_folderLayer, _folderTitle.Text);
        _folderGrid.Children.Clear();
        double scale = Scale();
        foreach (DesktopIcon member in _host.DesktopIcons.FolderItems(_openFolderId))
        {
            _folderGrid.Children.Add(MakeFolderItem(member, scale));
        }
    }

    private FrameworkElement MakeFolderItem(DesktopIcon icon, double scale)
    {
        string name = IconName(icon);
        var root = new Grid { Width = 88, Height = 96 };
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        FrameworkElement picture = MakeIconPicture(icon, 36);
        var label = new TextBlock
        {
            Text = name,
            FontSize = 11,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 80,
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = new SolidColorBrush(Colors.White),
        };
        stack.Children.Add(picture);
        stack.Children.Add(label);
        root.Children.Add(stack);
        root.Tag = picture.Tag;

        AutomationProperties.SetName(root, name);
        root.DoubleTapped += (_, _) => DesktopOpen.Open(icon);
        root.RightTapped += (_, e) =>
        {
            e.Handled = true;
            var menu = new MenuFlyout();
            var back = new MenuFlyoutItem { Text = Strings.DtIconRemoveFromFolder };
            AutomationProperties.SetName(back, Fmt.F(Strings.DtIconRemoveName, name));
            back.Click += (_, _) => _host.DesktopIcons.SetFolder(icon.Id, null);
            menu.Items.Add(back);
            menu.ShowAt(root);
        };
        _ = LoadIconAsync(icon, root, _iconVersion, scale);
        return root;
    }

    // ------------------------------------------------------------------ desktop menu

    private void OnDesktopRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement source || IsInsideIcon(source))
        {
            return;
        }

        e.Handled = true;
        var menu = new MenuFlyout();

        var wallpaper = new MenuFlyoutItem { Text = Strings.DtChangeWallpaper };
        AutomationProperties.SetName(wallpaper, Strings.DtChangeWallpaper);
        wallpaper.Click += (_, _) => _host.OpenSettings(SettingsUi.SettingsPages.Desktop);
        menu.Items.Add(wallpaper);

        var addFile = new MenuFlyoutItem { Text = Strings.DtAddIcon };
        AutomationProperties.SetName(addFile, Strings.DtAddIcon);
        addFile.Click += (_, _) => _ = AddIconAsync(folder: false);
        menu.Items.Add(addFile);

        var addFolder = new MenuFlyoutItem { Text = Strings.DtAddFolderIcon };
        AutomationProperties.SetName(addFolder, Strings.DtAddFolderIcon);
        addFolder.Click += (_, _) => _ = AddIconAsync(folder: true);
        menu.Items.Add(addFolder);

        menu.Items.Add(new MenuFlyoutSeparator());

        var display = new MenuFlyoutItem { Text = Strings.DtDisplaySettings };
        AutomationProperties.SetName(display, Strings.DtDisplaySettings);
        display.Click += (_, _) =>
        {
            try
            {
                using Process? started = Process.Start(new ProcessStartInfo("ms-settings:display") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Error("Desktop: display settings could not be opened.", ex);
            }
        };
        menu.Items.Add(display);

        menu.ShowAt(_root, new FlyoutShowOptions { Position = e.GetPosition(_root) });
    }

    private bool IsInsideIcon(DependencyObject source)
    {
        for (DependencyObject? at = source; at is not null; at = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(at))
        {
            if (at is FrameworkElement element && _icons.Children.Contains(element))
            {
                return true;
            }
        }

        return false;
    }

    private async Task AddIconAsync(bool folder)
    {
        try
        {
            string? picked;
            if (folder)
            {
                var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.Desktop };
                picker.FileTypeFilter.Add("*");

                InitializeWithWindow.Initialize(picker, Handle);
                picked = (await picker.PickSingleFolderAsync())?.Path;
            }
            else
            {
                var picker = new FileOpenPicker
                {
                    ViewMode = PickerViewMode.List,
                    SuggestedStartLocation = PickerLocationId.Desktop,
                };
                foreach (string type in IconFileTypes)
                {
                    picker.FileTypeFilter.Add(type);
                }

                InitializeWithWindow.Initialize(picker, Handle);
                picked = (await picker.PickSingleFileAsync())?.Path;
            }

            if (!string.IsNullOrEmpty(picked))
            {
                _host.DesktopIcons.Add(picked, _monitor.Device);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Desktop: the icon picker failed.", ex);
        }
    }

    /// <summary>File types the desktop's icon picker offers (programs, links, documents, media).</summary>
    private static readonly string[] IconFileTypes =
    {
        ".lnk", ".exe", ".url", ".bat", ".cmd", ".ps1", ".msi", ".appref-ms", ".library-ms",
        ".txt", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".mp3", ".mp4", ".mkv", ".zip",
    };
}
