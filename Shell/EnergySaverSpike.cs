using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Machitan.Core;

namespace Machitan.Shell;

internal static unsafe partial class EnergySaverSpike
{
    internal const string Argument = "--energy-saver-spike";

    private const uint DeviceNotifyCallback = 2;
    private const ulong EnergySaverOverride = 0x41C6013DA3BC3075; // WNF_PO_ENERGY_SAVER_OVERRIDE
    private static readonly Guid EnergySaverStatusGuid = new("550E8400-E29B-41D4-A716-446655440000");
    private static int _observedState = (int)EnergySaverState.Unknown;
    private static readonly Lock Gate = new();

    internal static void Run(string[] args)
    {
        bool toggle = args.Length == 2 && string.Equals(args[1], "toggle", StringComparison.OrdinalIgnoreCase);
        if (args.Length != 1 && !toggle)
        {
            Log.Warn($"Energy saver spike: expected {Argument} or {Argument} toggle. No change attempted.");
            return;
        }

        Log.Info($"Energy saver spike: Windows {Environment.OSVersion.Version}; mode={(toggle ? "toggle" : "read")}.");
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100))
        {
            Log.Warn("Energy saver spike: Windows 11 24H2 or newer is required. No change attempted.");
            return;
        }

        try
        {
            Sample(requested: null, toggle: toggle, diagnostic: true);
        }
        catch (Exception ex)
        {
            Log.Warn($"Energy saver spike: probe stopped: {ex.GetType().Name} (0x{ex.HResult:X8}).");
        }
    }

    internal static SwitchState ReadState() => Sample(null, false, false);

    private static Action<bool>? _watcher;
    private static nint _watchRegistration;
    private static bool? _watchedOn;

    /// <summary>
    /// Watches Energy saver for as long as Machitan runs: the callback gets the state now
    /// and on every change (on a Windows thread; marshal before touching UI). Registration
    /// also reports the current state. Returns true if this call registered the watcher.
    /// </summary>
    internal static bool StartWatching(Action<bool> onChanged)
    {
        lock (Gate)
        {
            if (_watcher is not null)
            {
                return false;
            }

            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100))
            {
                return false;
            }

            _watcher = onChanged;
            Guid setting = EnergySaverStatusGuid;
            var recipient = new NotificationRecipient { Callback = &OnWatchedStatus, Context = 0 };
            uint error;
            fixed (IntPtr* registrationPtr = &_watchRegistration)
            {
                error = PowerSettingRegisterNotification(&setting, DeviceNotifyCallback, &recipient, registrationPtr);
            }
            if (error != 0)
            {
                _watcher = null;
                Log.Warn($"Energy saver: watching failed (Win32 {error}); acrylic will not follow it.");
                return false;
            }

            return true;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static uint OnWatchedStatus(nint context, uint type, EnergySaverBroadcast* setting)
    {
        if (setting == null || setting->Setting != EnergySaverStatusGuid
            || setting->DataLength != sizeof(uint) || setting->Data > (uint)EnergySaverState.HighSavings)
        {
            return 87; // ERROR_INVALID_PARAMETER
        }

        bool on = setting->Data != (uint)EnergySaverState.Off;
        Action<bool>? watcher;
        lock (Gate)
        {
            if (_watchedOn == on)
            {
                return 0;
            }

            _watchedOn = on;
            watcher = _watcher;
        }

        watcher?.Invoke(on);
        return 0;
    }

    internal static bool Set(bool on) => Sample(on, false, true) == (on ? SwitchState.On : SwitchState.Off);

    private static SwitchState Sample(bool? requested, bool toggle, bool diagnostic)
    {
        lock (Gate)
        {
            return Probe(requested, toggle, diagnostic);
        }
    }

    private static SwitchState Probe(bool? requested, bool toggle, bool diagnostic)
    {
        Volatile.Write(ref _observedState, (int)EnergySaverState.Unknown);
        Guid setting = EnergySaverStatusGuid;
        var recipient = new NotificationRecipient { Callback = &OnEnergySaverStatus, Context = 0 };
        nint registration = 0;
        uint registerError = PowerSettingRegisterNotification(&setting, DeviceNotifyCallback, &recipient, &registration);
        if (registerError != 0)
        {
            if (diagnostic)
            {
                Log.Warn($"Energy saver: status registration failed (Win32 {registerError}). No change attempted.");
            }

            return SwitchState.Unavailable;
        }

        try
        {
            EnergySaverState before = WaitForState(expectedOn: null, timeoutMs: diagnostic ? 5000 : 350);
            if (before == EnergySaverState.Unknown)
            {
                if (diagnostic)
                {
                    Log.Warn("Energy saver: no valid initial status in 5 seconds. No change attempted.");
                }

                return SwitchState.Unavailable;
            }

            if (diagnostic)
            {
                Log.Info($"Energy saver: before={before}.");
            }

            bool wasOn = before != EnergySaverState.Off;
            bool requestOn = requested ?? !wasOn;
            if ((!toggle && !requested.HasValue) || requestOn == wasOn)
            {
                return wasOn ? SwitchState.On : SwitchState.Off;
            }

            // Request the manual override; the power policy can still decide the effective state.
            uint overrideValue = requestOn ? 1u : 2u;
            int result = RtlPublishWnfStateData(EnergySaverOverride, 0, &overrideValue, sizeof(uint), 0);
            Log.Info($"Energy saver spike: requested={(requestOn ? "On" : "Off")}; NTSTATUS=0x{result:X8}.");
            if (result < 0)
            {
                Log.Warn("Energy saver spike: Windows rejected the request. No retry.");
                return SwitchState.Unavailable;
            }

            EnergySaverState after = WaitForState(requestOn, timeoutMs: 5000);
            if (after != EnergySaverState.Unknown && (after != EnergySaverState.Off) == requestOn)
            {
                Log.Info($"Energy saver spike: after={after}; effective change observed.");
                return requestOn ? SwitchState.On : SwitchState.Off;
            }
            else
            {
                Log.Warn($"Energy saver spike: after={after}; requested effective change not confirmed in 5 seconds.");
            }

            return SwitchState.Unavailable;
        }
        finally
        {
            uint unregisterError = PowerSettingUnregisterNotification(registration);
            if (unregisterError != 0)
            {
                Log.Warn($"Energy saver spike: status unsubscribe failed (Win32 {unregisterError}).");
            }
        }
    }

    private static EnergySaverState WaitForState(bool? expectedOn, int timeoutMs)
    {
        var wait = Stopwatch.StartNew();
        while (true)
        {
            var state = (EnergySaverState)Volatile.Read(ref _observedState);
            if (wait.ElapsedMilliseconds >= timeoutMs
                || (state != EnergySaverState.Unknown
                    && (!expectedOn.HasValue || (state != EnergySaverState.Off) == expectedOn.Value)))
            {
                return state;
            }

            Thread.Sleep(50);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static uint OnEnergySaverStatus(nint context, uint type, EnergySaverBroadcast* setting)
    {
        if (setting == null || setting->Setting != EnergySaverStatusGuid
            || setting->DataLength != sizeof(uint) || setting->Data > (uint)EnergySaverState.HighSavings)
        {
            return 87; // ERROR_INVALID_PARAMETER
        }

        Volatile.Write(ref _observedState, (int)setting->Data);
        return 0;
    }

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSettingRegisterNotification(Guid* setting, uint flags, NotificationRecipient* recipient, nint* registration);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSettingUnregisterNotification(nint registration);

    [LibraryImport("ntdll.dll")]
    private static partial int RtlPublishWnfStateData(ulong stateName, nint typeId, uint* buffer, uint length, nint explicitScope);

    private enum EnergySaverState
    {
        Unknown = -1,
        Off = 0,
        Standard = 1,
        HighSavings = 2
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotificationRecipient
    {
        internal delegate* unmanaged[Stdcall]<nint, uint, EnergySaverBroadcast*, uint> Callback;
        internal nint Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EnergySaverBroadcast
    {
        internal Guid Setting;
        internal uint DataLength;
        internal uint Data;
    }
}
