using System;
using Machitan.Core;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Machitan.Visuals;

/// <summary>
/// Desktop acrylic that stays on when its window is not the focused window, with a tint the
/// app controls. The stock <see cref="DesktopAcrylicBackdrop"/> follows window activation and
/// falls back to a solid colour when the window loses focus, and its dark tint is so dense it
/// reads as almost solid. A shell bar is almost never the focused window, so this backdrop
/// drives its own controller and reports the window as always input-active.
/// One instance serves one window or one element.
/// Everything it touches stays referenced until exit (see <see cref="BackdropKeeper"/>).
/// </summary>
public sealed partial class PersistentAcrylicBackdrop : SystemBackdrop
{
    private static string _lastStateLog = string.Empty;
    private static string _lastRecreateLog = string.Empty;
    private static Windows.UI.ViewManagement.UISettings? s_uiSettings;

    /// <summary>Raised when Windows' transparency policy should be back (Energy saver off, or
    /// the transparency-effects setting flipping on). A backdrop brush made while that policy
    /// was off renders black even though its controller reports Active, and re-attaching the
    /// same controller does not heal it (tried); live backdrops recreate their controller then.</summary>
    private static event Action? s_policyReturned;

    internal static void NotifyPolicyReturned() => s_policyReturned?.Invoke();

    private DesktopAcrylicController? _controller;
    private SystemBackdropConfiguration? _configuration;
    private ICompositionSupportsSystemBackdrop? _target;
    private Microsoft.UI.Dispatching.DispatcherQueue? _queue;
    private long _lastRecreateAt;
    private float _tintStrength = 0.3f;
    private bool _useDarkTint = true;

    /// <summary>
    /// How much the tint covers the blur: 0 = blur only, 1 = solid tint colour.
    /// Can be changed while the backdrop is live.
    /// </summary>
    public float TintStrength
    {
        get => _tintStrength;
        set
        {
            _tintStrength = Math.Clamp(value, 0f, 1f);
            ApplyTint();
        }
    }

    /// <summary>Dark tint (the default) or light tint. Can be changed while the backdrop is live.</summary>
    public bool UseDarkTint
    {
        get => _useDarkTint;
        set
        {
            _useDarkTint = value;
            ApplyTint();
        }
    }

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);

        if (_controller is not null)
        {
            // Already serving a window; a second target would share one controller.
            return;
        }

        BackdropKeeper.Hold(connectedTarget);

        _configuration = new SystemBackdropConfiguration
        {
            IsInputActive = true,
            Theme = _useDarkTint ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light,
        };
        BackdropKeeper.Hold(_configuration);

        _controller = new DesktopAcrylicController();
        BackdropKeeper.Hold(_controller);
        _target = connectedTarget;
        _controller.StateChanged += OnControllerStateChanged;
        _controller.SetSystemBackdropConfiguration(_configuration);
        _controller.AddSystemBackdropTarget(connectedTarget);
        ApplyTint();
        LogState("connect");

        // Watch for Windows' transparency policy coming back (Energy saver off): a
        // brush made while the policy was off renders black even though its controller
        // reports Active (the State flips Fallback->Active within a millisecond at
        // connect, proper or black alike, so it says nothing about rendering), and
        // re-attaching the same controller does not heal it (tried). On the signal,
        // recreate the controller so a fresh brush is made under the restored policy.
        _queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        EnsureEffectsWatch();
        s_policyReturned += OnPolicyReturned;
    }

    /// <summary>
    /// This backdrop keeps its own configuration (always input-active), so Windows' default
    /// one is not used. Not calling the base also avoids an "invalid parameter: target" error
    /// the base raises on every window activation.
    /// </summary>
    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
    {
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);

        if (_controller is null)
        {
            return;
        }

        s_policyReturned -= OnPolicyReturned;
        _queue = null;

        // On the UI thread, here and now; the objects themselves stay held (see BackdropKeeper).
        try
        {
            _controller.StateChanged -= OnControllerStateChanged;
            _controller.RemoveSystemBackdropTarget(disconnectedTarget);
            _controller.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn("An acrylic backdrop did not detach cleanly.", ex);
        }

        _controller = null;
        _configuration = null;
        _target = null;
    }

    private void OnControllerStateChanged(ISystemBackdropControllerWithTargets sender, object args)
    {
        LogState("state-changed");
    }

    /// <summary>One shared watch on Windows' transparency-effects setting, made on first connect.</summary>
    private static void EnsureEffectsWatch()
    {
        if (s_uiSettings is not null)
        {
            return;
        }

        try
        {
            s_uiSettings = new Windows.UI.ViewManagement.UISettings();
            s_uiSettings.AdvancedEffectsEnabledChanged += (_, _) => NotifyPolicyReturned();
        }
        catch (Exception ex)
        {
            Log.Warn("An acrylic backdrop could not watch Windows' transparency setting.", ex);
        }
    }

    private void OnPolicyReturned()
    {
        // Unconditional: State reports Active within a millisecond of connect, proper
        // or black alike, so it cannot tell a stuck brush from a healthy one.
        _queue?.TryEnqueue(() => RecreateController("policy-returned"));
    }

    private void RecreateController(string when)
    {
        if (_controller is null || _target is null || _configuration is null)
        {
            return;
        }

        long now = Environment.TickCount64;
        if (now - _lastRecreateAt < 1000)
        {
            return; // Policy flapping: at most one recreation a second.
        }

        _lastRecreateAt = now;
        SystemBackdropState was = _controller.State;
        try
        {
            _controller.StateChanged -= OnControllerStateChanged;
            _controller.RemoveSystemBackdropTarget(_target);
            _controller.Dispose();

            _controller = new DesktopAcrylicController();
            BackdropKeeper.Hold(_controller);
            _controller.StateChanged += OnControllerStateChanged;
            _controller.SetSystemBackdropConfiguration(_configuration);
            _controller.AddSystemBackdropTarget(_target);
            ApplyTint();

            string recreated = $"recreated (was {was}, at={when})";
            if (recreated != _lastRecreateLog)
            {
                _lastRecreateLog = recreated;
                Log.Info("Acrylic controller: " + recreated + ".");
            }
        }
        catch (Exception ex)
        {
            Log.Warn("An acrylic backdrop could not be recreated.", ex);
        }
    }

    private bool AdvancedEffectsOn()
    {
        try
        {
            return (s_uiSettings ?? new Windows.UI.ViewManagement.UISettings()).AdvancedEffectsEnabled;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void LogState(string when)
    {
        if (_controller is null)
        {
            return;
        }

        // Deduped on the state alone: dozens of backdrops connect in one burst, and
        // logging every one (with its `at=`) is UI-thread file churn for no information.
        string key = $"{_controller.State}|{AdvancedEffectsOn()}";
        if (key == _lastStateLog)
        {
            return;
        }

        _lastStateLog = key;
        Log.Info($"Acrylic controller: state={_controller.State} advancedEffects={AdvancedEffectsOn()} at={when}.");
    }

    private void ApplyTint()
    {
        if (_controller is null)
        {
            return;
        }

        if (_configuration is not null)
        {
            _configuration.Theme = _useDarkTint ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light;
        }

        Windows.UI.Color tint = _useDarkTint
            ? ColorHelper.FromArgb(255, 32, 32, 32)
            : ColorHelper.FromArgb(255, 243, 243, 243);

        _controller.TintColor = tint;
        _controller.FallbackColor = tint;
        _controller.TintOpacity = _tintStrength;
        _controller.LuminosityOpacity = _tintStrength;
    }
}
