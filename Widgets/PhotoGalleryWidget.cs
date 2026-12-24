using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Machitan.Core;
using Machitan.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Pickers;

namespace Machitan.Widgets;

/// <summary>
/// The Photo gallery widget (Widgets batch 2): the pictures in a folder Sam picks (Pictures by default), or pictures he picks one by one, one at a time, with previous and next (wrapping round) and how many there are. The folder is its choice (Customize): pick it, or type its path; picked pictures win over the folder while any are kept. A folder that is gone, or has no pictures, says so; nothing is made up. The list is read off the UI thread, and again each time the widget is shown.
/// </summary>
internal sealed class PhotoGalleryWidget : WidgetView
{
    private const string FolderKey = "Folder";

    /// <summary>Picked pictures (newline-joined paths), when the user chose images instead of a folder.</summary>
    private const string ImagesKey = "Images";

    private static readonly string[] PictureExtensions = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".tif", ".tiff" };

    private List<string> _files = new();
    private int _index;
    private string _shownFile = string.Empty;
    private bool _loading;
    private Image? _picture;
    private TextBlock? _name;
    private TextBlock? _count;
    private TextBlock? _empty;
    private Button? _previous;
    private Button? _next;
    private StackPanel? _viewer;

    internal PhotoGalleryWidget(ShellHost host, WidgetItem item)
        : base(host, item)
    {
    }

    internal override double DesktopHeightDip => 240;

    internal override bool HasOptions => true;

    internal override FrameworkElement Build()
    {
        _picture = new Image
        {
            Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform,
            MaxHeight = 200,
        };
        AutomationProperties.SetName(_picture, Strings.WgPhotoGallery);
        _name = new TextBlock
        {
            FontSize = 12,
            Opacity = 0.8,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _count = new TextBlock
        {
            FontSize = 12,
            Opacity = 0.8,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _previous = new Button { Content = new FontIcon { Glyph = "\uE76B" } };
        AutomationProperties.SetName(_previous, Strings.WgPhotoPrevious);
        _previous.Click += (_, _) => Step(-1);
        _next = new Button { Content = new FontIcon { Glyph = "\uE76C" } };
        AutomationProperties.SetName(_next, Strings.WgPhotoNext);
        _next.Click += (_, _) => Step(1);
        var nav = new Grid { ColumnSpacing = 8 };
        nav.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nav.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        nav.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nav.Children.Add(_previous);
        Grid.SetColumn(_count, 1);
        nav.Children.Add(_count);
        Grid.SetColumn(_next, 2);
        nav.Children.Add(_next);
        _viewer = new StackPanel { Spacing = 4 };
        _viewer.Children.Add(_picture);
        _viewer.Children.Add(_name);
        _viewer.Children.Add(nav);
        _empty = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var panel = new Grid();
        panel.Children.Add(_viewer);
        panel.Children.Add(_empty);
        _ = LoadAsync();
        return panel;
    }

    internal override void SetShown(bool shown)
    {
        if (shown)
        {
            _ = LoadAsync();
        }
    }

    internal override FrameworkElement BuildOptions()
    {
        var folder = new TextBox
        {
            Header = Strings.WgPhotoFolder,
            Text = Folder(),
            PlaceholderText = DefaultFolder(),
        };
        AutomationProperties.SetName(folder, Strings.WgPhotoFolder);
        folder.LostFocus += (_, _) => SetFolder(folder.Text);
        var choose = new Button { Content = Strings.WgPhotoChoose };
        AutomationProperties.SetName(choose, Strings.WgPhotoChoose);
        choose.Click += async (_, _) => await ChooseFolderAsync(folder);
        var chosen = new TextBlock
        {
            FontSize = 12,
            Opacity = 0.8,
            TextWrapping = TextWrapping.Wrap,
        };
        var chooseImages = new Button { Content = Strings.WgPhotoChooseImages };
        AutomationProperties.SetName(chooseImages, Strings.WgPhotoChooseImages);
        chooseImages.Click += async (_, _) =>
        {
            bool refused = await ChooseImagesAsync();
            chosen.Text = refused ? Fmt.F(Strings.WgListFull, WidgetStore.MaxValueLength) : ChosenText();
        };
        var clearImages = new Button { Content = Strings.WgPhotoClearImages };
        AutomationProperties.SetName(clearImages, Strings.WgPhotoClearImages);
        clearImages.Click += (_, _) =>
        {
            ClearImages();
            chosen.Text = ChosenText();
        };
        chosen.Text = ChosenText();
        return OptionsPanel(folder, choose, chooseImages, clearImages, chosen, AlignChoice(withRight: false));
    }

    private protected override void ApplyOptions()
    {
        _ = LoadAsync();
    }

    /// <summary>The folder it shows (Pictures, unless another was picked).</summary>
    private string Folder()
    {
        return Option(FolderKey, DefaultFolder());
    }

    private static string DefaultFolder()
    {
        return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    }

    private void SetFolder(string path)
    {
        string folder = path.Trim();
        if (folder.Length == 0)
        {
            folder = DefaultFolder();
        }

        if (string.Equals(folder, Folder(), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Host.WidgetItems.SetData(Item.Id, FolderKey, folder);
        _ = LoadAsync();
    }

    /// <summary>The picked pictures, in the order they were picked.</summary>
    private List<string> Images()
    {
        var paths = new List<string>();
        foreach (string line in Option(ImagesKey, string.Empty).Split('\n'))
        {
            string path = line.Trim();
            if (path.Length > 0)
            {
                paths.Add(path);
            }
        }

        return paths;
    }

    private string ChosenText()
    {
        return Fmt.F(Strings.WgPhotoChosen, Images().Count);
    }

    private void ClearImages()
    {
        if (Images().Count == 0)
        {
            return;
        }

        Host.WidgetItems.SetData(Item.Id, ImagesKey, string.Empty);
        _ = LoadAsync();
    }

    /// <summary>The picture picker (several at once), owned by the window the widget is in. True when the picks were too many to keep (nothing changed).</summary>
    private async Task<bool> ChooseImagesAsync()
    {
        if (OwnerHwnd == 0)
        {
            return false;
        }

        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.PicturesLibrary,
            ViewMode = PickerViewMode.Thumbnail,
        };
        foreach (string extension in PictureExtensions)
        {
            picker.FileTypeFilter.Add(extension);
        }

        WinRT.Interop.InitializeWithWindow.Initialize(picker, OwnerHwnd);
        IReadOnlyList<Windows.Storage.StorageFile> picked = await picker.PickMultipleFilesAsync();
        if (picked.Count == 0)
        {
            // Cancelled.
            return false;
        }

        var paths = new List<string>();
        foreach (Windows.Storage.StorageFile file in picked)
        {
            if (file.Path.Length > 0)
            {
                paths.Add(file.Path);
            }
        }

        if (!Host.WidgetItems.TrySetData(Item.Id, ImagesKey, string.Join("\n", paths)))
        {
            Log.Warn("Photo gallery: the picked pictures are too many to keep; nothing changed.");
            return true;
        }

        _ = LoadAsync();
        return false;
    }

    /// <summary>The folder picker, owned by the window the widget is in (an unpackaged app's picker needs one).</summary>
    private async Task ChooseFolderAsync(TextBox folder)
    {
        if (OwnerHwnd == 0)
        {
            return;
        }

        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.PicturesLibrary,
        };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, OwnerHwnd);
        Windows.Storage.StorageFolder? picked = await picker.PickSingleFolderAsync();
        if (picked is null || string.IsNullOrEmpty(picked.Path))
        {
            // Cancelled (or not a folder on this PC).
            return;
        }

        folder.Text = picked.Path;
        SetFolder(picked.Path);
    }

    private void Step(int direction)
    {
        if (_files.Count == 0)
        {
            return;
        }

        _index = (_index + direction + _files.Count) % _files.Count;
        Show();
    }

    private async Task LoadAsync()
    {
        if (_loading)
        {
            return;
        }

        _loading = true;
        try
        {
            List<string> picked = Images();
            string? current = _files.Count > 0 && _index >= 0 && _index < _files.Count ? _files[_index] : null;
            List<string> files = picked.Count > 0
                ? await Task.Run(() => picked.Where(p => File.Exists(p)).ToList())
                : await Task.Run(() => ListPictures(Folder()));
            _files = files;
            _index = current is not null ? files.IndexOf(current) : 0;
            if (_index < 0)
            {
                _index = 0;
            }

            Show();
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>The folder's pictures, by name; an empty list when the folder is gone or cannot be read.</summary>
    private static List<string> ListPictures(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                return new List<string>();
            }

            var files = new List<string>();
            foreach (string file in Directory.EnumerateFiles(folder))
            {
                if (PictureExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                {
                    files.Add(file);
                }
            }

            files.Sort(StringComparer.OrdinalIgnoreCase);
            return files;
        }
        catch (Exception)
        {
            return new List<string>();
        }
    }

    private void Show()
    {
        if (_picture is null || _empty is null || _viewer is null || _name is null || _count is null || _previous is null || _next is null)
        {
            return;
        }

        bool picked = Images().Count > 0;
        bool gone = !picked && !Directory.Exists(Folder());
        bool empty = !gone && _files.Count == 0;
        _viewer.Visibility = !gone && !empty ? Visibility.Visible : Visibility.Collapsed;
        _empty.Visibility = gone || empty ? Visibility.Visible : Visibility.Collapsed;
        if (gone)
        {
            _empty.Text = Strings.WgPhotoMissing;
            return;
        }

        if (empty)
        {
            _empty.Text = picked ? Strings.WgPhotoImagesGone : Strings.WgPhotoEmpty;
            return;
        }

        string file = _files[_index];
        if (!string.Equals(file, _shownFile, StringComparison.OrdinalIgnoreCase))
        {
            _shownFile = file;
            _picture.Source = new BitmapImage(new Uri(file)) { DecodePixelWidth = 800 };
        }

        _name.Text = Path.GetFileName(file);
        _count.Text = Fmt.F(Strings.WgPhotoCount, _index + 1, _files.Count);
        _previous.IsEnabled = _files.Count > 1;
        _next.IsEnabled = _files.Count > 1;
        HorizontalAlignment across = Across;
        TextAlignment text = TextAcross;
        _viewer.HorizontalAlignment = across;
        _name.TextAlignment = text;
        _count.TextAlignment = text;
    }
}
