using System;
using System.Threading.Tasks;
using Machitan.Core;
using Microsoft.UI.Dispatching;

namespace Machitan.Shell;

internal sealed partial class ShellHost
{
    private async Task StartEnergySaverWatchAsync(DispatcherQueue queue)
    {
        var first = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool gaveUp = false;
        try
        {
            bool registered = EnergySaverSpike.StartWatching(on => queue.TryEnqueue(() =>
            {
                try
                {
                    if (gaveUp && _startupEnergySaverOn is null)
                    {
                        NoteLateStartupReport(on);
                    }

                    OnEnergySaverChanged(on);
                }
                catch (Exception ex)
                {
                    Log.Warn("Acrylic: could not apply the Energy saver report.", ex);
                }
                finally
                {
                    first.TrySetResult(on);
                }
            }));

            if (!registered)
            {
                return;
            }

            // Wait for the first report even when settings already say plain: the
            // saved state may be plain because the previous run ended with Energy
            // saver on, and the Start menu needs that startup value to recover.
            bool saverOn = await first.Task.WaitAsync(TimeSpan.FromMilliseconds(350));
            _startupEnergySaverOn = saverOn;
            Log.Info(Settings.Current.EnableAcrylic
                ? $"Acrylic startup: saver={saverOn}; acrylic={Settings.Current.EnableAcrylic} before first window."
                : $"Acrylic startup: already plain; restore pending={Settings.Current.AcrylicRestorePending} saver={saverOn} before first window.");
        }
        catch (TimeoutException)
        {
            gaveUp = true;
            Log.Warn("Acrylic startup: no initial Energy saver report; continuing with saved settings and live watch.");
        }
        catch (Exception ex)
        {
            Log.Warn("Acrylic startup: Energy saver watch unavailable; continuing with saved settings.", ex);
        }
    }

    /// <summary>The first report came after startup stopped waiting: it is still the startup value.</summary>
    private void NoteLateStartupReport(bool on)
    {
        _startupEnergySaverOn = on;
        _barCreatedWhileSaverOn = on && _bar is not null;
        _startMenuCreatedWhileSaverOn = on && StartMenu is not null;
        foreach (DisplayCopy copy in _displayCopies.Values)
        {
            copy.BarCreatedWhileSaverOn = on && copy.Bar is not null;
        }

        Log.Info($"Acrylic startup: late Energy saver report, saver={on}.");
    }
}
