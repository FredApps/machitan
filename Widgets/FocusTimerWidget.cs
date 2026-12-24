using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Machitan.Core;
using Machitan.Shell;
using Machitan.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Pickers;

namespace Machitan.Widgets;

/// <summary>
/// The Focus timer widget (Widgets batch 2, Pomodoro): a countdown for a work phase and a break phase, with start, pause and reset, a bar of how far the phase is, and how many work sessions are done. The state lives in a FocusTimerViewModel (the first real ViewModel); this view only shows it and calls its commands. Its choices (Customize): the work length and the break length, typed in minutes (1..180), whether a chime plays when a phase ends, and which sound it is (the bundled chime, or a sound file you pick; played with MediaPlayer from the file next to the exe). The countdown pauses while the widget is hidden, as the clock stops ticking then.
/// </summary>
internal sealed class FocusTimerWidget : WidgetView
{
    private const string WorkKey = "WorkMinutes";
    private const string BreakKey = "BreakMinutes";
    private const string SoundKey = "PlaySound";
    private const string SoundFileKey = "SoundFile";

    /// <summary>The audio files the sound picker offers.</summary>
    private static readonly string[] SoundExtensions = { ".wav", ".mp3", ".m4a", ".wma", ".flac", ".aac", ".ogg" };

    private readonly FocusTimerViewModel _model;
    private readonly DispatcherQueueTimer _tick;
    private MediaPlayer? _player;
    private TextBlock? _time;
    private TextBlock? _phase;
    private ProgressBar? _bar;
    private Button? _startPause;
    private TextBlock? _sessions;

    internal FocusTimerWidget(ShellHost host, WidgetItem item)
        : base(host, item)
    {
        _model = new FocusTimerViewModel(WorkMinutes(), BreakMinutes());
        _model.PropertyChanged += (_, _) => Show();
        _model.PhaseEnded += (_, _) =>
        {
            if (OptionOn(SoundKey, true))
            {
                PlayChime();
            }
        };
        _tick = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _tick.Interval = TimeSpan.FromSeconds(1);
        _tick.IsRepeating = true;
        _tick.Tick += (_, _) => _model.Tick();
    }

    internal override double DesktopHeightDip => 170;

    internal override bool HasOptions => true;

    internal override FrameworkElement Build()
    {
        _time = new TextBlock
        {
            FontSize = 40,
            FontWeight = FontWeights.SemiLight,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _phase = new TextBlock
        {
            FontSize = 14,
            Opacity = 0.8,
        };
        _bar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 1,
        };
        AutomationProperties.SetName(_bar, Strings.WgFocusTimer);
        _startPause = new Button { MinWidth = 76 };
        _startPause.Click += (_, _) =>
        {
            if (_model.IsRunning)
            {
                _model.PauseCommand.Execute(null);
            }
            else
            {
                _model.StartCommand.Execute(null);
            }
        };
        var reset = new Button { Content = Strings.WgFocusReset };
        AutomationProperties.SetName(reset, Strings.WgFocusReset);
        reset.Click += (_, _) => _model.ResetCommand.Execute(null);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_startPause);
        buttons.Children.Add(reset);
        _sessions = new TextBlock
        {
            FontSize = 12,
            Opacity = 0.8,
        };

        var panel = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(_time);
        panel.Children.Add(_phase);
        panel.Children.Add(_bar);
        panel.Children.Add(buttons);
        panel.Children.Add(_sessions);
        Show();
        return panel;
    }

    internal override void SetShown(bool shown)
    {
        if (shown)
        {
            Show();
            _tick.Start();
        }
        else
        {
            _tick.Stop();
        }
    }

    internal override FrameworkElement BuildOptions()
    {
        var work = new NumberBox
        {
            Header = Strings.WgFocusWorkLength,
            Minimum = 1,
            Maximum = 180,
            Value = WorkMinutes(),
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
        };
        AutomationProperties.SetName(work, Strings.WgFocusWorkLength);
        work.ValueChanged += (_, _) =>
        {
            int minutes = (int)Math.Clamp(work.Value, 1, 180);
            Host.WidgetItems.SetData(Item.Id, WorkKey, minutes.ToString(CultureInfo.InvariantCulture));
            ApplyOptions();
        };
        var brk = new NumberBox
        {
            Header = Strings.WgFocusBreakLength,
            Minimum = 1,
            Maximum = 180,
            Value = BreakMinutes(),
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
        };
        AutomationProperties.SetName(brk, Strings.WgFocusBreakLength);
        brk.ValueChanged += (_, _) =>
        {
            int minutes = (int)Math.Clamp(brk.Value, 1, 180);
            Host.WidgetItems.SetData(Item.Id, BreakKey, minutes.ToString(CultureInfo.InvariantCulture));
            ApplyOptions();
        };
        var soundState = new TextBlock
        {
            Text = SoundFile() is not null ? Strings.WgFocusCustomSound : Strings.WgFocusBundledSound,
            Opacity = 0.8,
        };
        var useBundled = new Button { Content = Strings.WgFocusUseBundled };
        AutomationProperties.SetName(useBundled, Strings.WgFocusUseBundled);
        useBundled.Visibility = SoundFile() is not null ? Visibility.Visible : Visibility.Collapsed;
        useBundled.Click += (_, _) =>
        {
            Host.WidgetItems.SetData(Item.Id, SoundFileKey, string.Empty);
            soundState.Text = Strings.WgFocusBundledSound;
            useBundled.Visibility = Visibility.Collapsed;
        };
        var chooseSound = new Button { Content = Strings.WgFocusChooseSound };
        AutomationProperties.SetName(chooseSound, Strings.WgFocusChooseSound);
        chooseSound.Click += (_, _) => { _ = ChooseSoundAsync(soundState, useBundled); };
        var soundRow = new StackPanel { Spacing = 8 };
        soundRow.Children.Add(soundState);
        soundRow.Children.Add(chooseSound);
        soundRow.Children.Add(useBundled);
        return OptionsPanel(
            work,
            brk,
            Switch(Strings.WgFocusSound, SoundKey, true),
            soundRow,
            AlignChoice(withRight: false));
    }

    /// <summary>The sound picker (one audio file), owned by the window the widget is in.</summary>
    private async Task ChooseSoundAsync(TextBlock state, Button useBundled)
    {
        if (OwnerHwnd == 0)
        {
            return;
        }

        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.MusicLibrary,
            ViewMode = PickerViewMode.List,
        };
        foreach (string extension in SoundExtensions)
        {
            picker.FileTypeFilter.Add(extension);
        }

        WinRT.Interop.InitializeWithWindow.Initialize(picker, OwnerHwnd);
        Windows.Storage.StorageFile? picked = await picker.PickSingleFileAsync();
        if (picked is null || picked.Path.Length == 0)
        {
            // Cancelled.
            return;
        }

        Host.WidgetItems.SetData(Item.Id, SoundFileKey, picked.Path);
        state.Text = Strings.WgFocusCustomSound;
        useBundled.Visibility = Visibility.Visible;
    }

    /// <summary>Plays the phase chime: the sound file picked in Customize when one is set and still there, else the bundled chime as a file next to the exe, else the app's own address for it. A failure only logs: the timer keeps working.</summary>
    private void PlayChime()
    {
        try
        {
            if (_player is null)
            {
                _player = new MediaPlayer();
                // A chime is not music: it must never answer the system's play/pause
                // (media keys, a touchpad gesture, a headset), and it must never show
                // up as the thing playing. Otherwise a play press with no music app
                // open replays the chime.
                _player.CommandManager.IsEnabled = false;
                _player.SystemMediaTransportControls.IsEnabled = false;
                _player.MediaFailed += (_, _) => Log.Warn("Focus timer: the phase chime did not play.");
                _player.MediaEnded += (_, _) => _player.Source = null;
            }

            string? picked = SoundFile();
            if (picked is not null)
            {
                _player.Source = MediaSource.CreateFromUri(LocalFileUri.Of(picked));
            }
            else if (File.Exists(BundledChimePath()))
            {
                _player.Source = MediaSource.CreateFromUri(LocalFileUri.Of(BundledChimePath()));
            }
            else
            {
                _player.Source = MediaSource.CreateFromUri(new Uri("ms-appx:///Assets/chime.wav"));
            }

            _player.Play();
        }
        catch (Exception)
        {
            // No exception details: they could carry the picked file's path.
            Log.Warn("Focus timer: could not play the phase chime.");
        }
    }

    /// <summary>The bundled chime as a file next to the exe (Content in the project, copied on build).</summary>
    private static string BundledChimePath()
    {
        return Path.Combine(AppContext.BaseDirectory, "Assets", "chime.wav");
    }

    /// <summary>The picked sound file, when one is picked and still there; null means the bundled chime.</summary>
    private string? SoundFile()
    {
        string picked = Option(SoundFileKey, string.Empty);
        return picked.Length > 0 && File.Exists(picked) ? picked : null;
    }

    private protected override void ApplyOptions()
    {
        // A changed length restarts the countdown at the work phase (the sessions done stay).
        _model.Configure(WorkMinutes(), BreakMinutes());
        Show();
    }

    private int WorkMinutes()
    {
        return int.TryParse(Option(WorkKey, "25"), out int minutes) ? minutes : 25;
    }

    private int BreakMinutes()
    {
        return int.TryParse(Option(BreakKey, "5"), out int minutes) ? minutes : 5;
    }

    private void Show()
    {
        if (_time is null || _phase is null || _bar is null || _startPause is null || _sessions is null)
        {
            return;
        }

        TimeSpan left = _model.Remaining;
        string time = ((int)left.TotalMinutes).ToString("00", CultureInfo.InvariantCulture) + ":"
            + left.Seconds.ToString("00", CultureInfo.InvariantCulture);
        if (_time.Text != time)
        {
            _time.Text = time;
            AutomationProperties.SetName(_time, time);
        }

        string phase = _model.Phase == "Break" ? Strings.WgFocusBreak : Strings.WgFocusWork;
        if (!_model.IsRunning && left < TimeSpan.FromSeconds(PhaseSeconds()))
        {
            phase += " - " + Strings.WgFocusPause;
        }

        if (_phase.Text != phase)
        {
            _phase.Text = phase;
        }

        _bar.Value = _model.Progress;
        string start = _model.IsRunning
            ? Strings.WgFocusPause
            : (left < TimeSpan.FromSeconds(PhaseSeconds()) ? Strings.WgFocusResume : Strings.WgFocusStart);
        if (!string.Equals(_startPause.Content as string, start, StringComparison.Ordinal))
        {
            _startPause.Content = start;
            AutomationProperties.SetName(_startPause, start);
        }

        string sessions = Fmt.F(Strings.WgFocusSessions, _model.SessionsCompleted);
        if (_sessions.Text != sessions)
        {
            _sessions.Text = sessions;
        }

        HorizontalAlignment across = Across;
        TextAlignment text = TextAcross;
        _time.HorizontalAlignment = across;
        _phase.HorizontalAlignment = across;
        _bar.HorizontalAlignment = across;
        _sessions.HorizontalAlignment = across;
        _time.TextAlignment = text;
        _phase.TextAlignment = text;
        _sessions.TextAlignment = text;
    }

    private int PhaseSeconds()
    {
        return _model.Phase == "Break" ? BreakMinutes() * 60 : WorkMinutes() * 60;
    }
}
