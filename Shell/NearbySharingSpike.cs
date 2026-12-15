using System;
using System.Runtime.InteropServices;
using System.Threading;
using Machitan.Core;
using Microsoft.Win32;

namespace Machitan.Shell;

internal static unsafe partial class NearbySharingSpike
{
    internal const string Argument = "--nearby-sharing-spike";

    private const string CdpKey = @"Software\Microsoft\Windows\CurrentVersion\CDP";
    private const string NearShareValue = "NearShareChannelUserAuthzPolicy";
    private const string OtherChannelValue = "RomeSdkChannelUserAuthzPolicy";
    private const string SessionValue = "CdpSessionUserAuthzPolicy";
    private const ulong NearbyShareChange = 0x41960A2EA3BC5035; // WNF_CDP_USER_NEAR_SHARE_SETTING_CHANGE

    internal static void Run(string[] args)
    {
        bool toggle = args.Length == 2 && string.Equals(args[1], "toggle", StringComparison.OrdinalIgnoreCase);
        if (args.Length != 1 && !toggle)
        {
            Log.Warn($"Nearby sharing spike: expected {Argument} or {Argument} toggle. No change attempted.");
            return;
        }

        Log.Info($"Nearby sharing spike: Windows {Environment.OSVersion.Version}; mode={(toggle ? "toggle" : "read")}.");
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100))
        {
            Log.Warn("Nearby sharing spike: this probe requires Windows 11 24H2 or newer.");
            return;
        }

        _ = Apply(toggle, requested: null, diagnostic: true);
    }

    internal static SwitchState ReadState() => Apply(false, null, false);

    internal static bool Set(bool on) => Apply(false, on, true) == (on ? SwitchState.On : SwitchState.Off);

    private static SwitchState Apply(bool toggle, bool? requested, bool diagnostic)
    {
        try
        {
            int policyResult = CDPIsEnabled(out int permitted);
            if (policyResult < 0 || permitted != 1)
            {
                if (diagnostic)
                {
                    Log.Warn($"Nearby sharing: Windows did not permit CDP (HRESULT 0x{policyResult:X8}). No change attempted.");
                }

                return SwitchState.Unavailable;
            }

            using RegistryKey? readKey = Registry.CurrentUser.OpenSubKey(CdpKey, writable: false);
            NearbySharingValues before = ReadNearbySharingValues(readKey);
            int announced = ReadNearbySharingNotification(out int queryResult);
            if (diagnostic)
            {
                Log.Info($"Nearby sharing: stored={DescribeNearbySharingMode(before.Near)}; notified={DescribeNearbySharingMode(announced)}; query NTSTATUS=0x{queryResult:X8}.");
            }

            if (!toggle && !requested.HasValue && before.Near == announced && before.Near is 2 or 3)
            {
                return SwitchState.OnLocked;
            }

            if (announced != before.Near || !TryPlanNearbySharingToggle(before, out NearbySharingValues target) || !NearbyRadioFlagsClear(readKey))
            {
                if (diagnostic && (toggle || requested.HasValue))
                {
                    Log.Warn("Nearby sharing: only consistent Off and My devices only states with clear radio flags can be changed.");
                }

                return SwitchState.Unavailable;
            }

            if ((!toggle && !requested.HasValue) || requested == (before.Near == 1))
            {
                return before.Near == 1 ? SwitchState.On : SwitchState.Off;
            }

            using RegistryKey? writeKey = Registry.CurrentUser.OpenSubKey(CdpKey, writable: true);
            if (writeKey is null || ReadNearbySharingValues(writeKey) != before || !NearbyRadioFlagsClear(writeKey)
                || ReadNearbySharingNotification(out _) != before.Near)
            {
                Log.Warn("Nearby sharing spike: state changed or the key is unavailable. No change attempted.");
                return SwitchState.Unavailable;
            }

            if (!WriteNearbySharingChange(writeKey, before, target))
            {
                return SwitchState.Unavailable;
            }

            Thread.Sleep(1000);
            NearbySharingValues after = ReadNearbySharingValues(readKey);
            int afterNotification = ReadNearbySharingNotification(out _);
            if (after == target && afterNotification == target.Near)
            {
                Log.Info($"Nearby sharing spike: readback={DescribeNearbySharingMode(after.Near)}; verify Windows Settings and discovery.");
                return after.Near == 1 ? SwitchState.On : SwitchState.Off;
            }
            else
            {
                Log.Warn($"Nearby sharing spike: readback did not match; stored={DescribeNearbySharingMode(after.Near)}; notified={DescribeNearbySharingMode(afterNotification)}. No retry.");
            }
        }
        catch (Exception ex)
        {
            if (diagnostic)
            {
                Log.Warn($"Nearby sharing: operation stopped: {ex.GetType().Name} (0x{ex.HResult:X8}). No retry.");
            }
        }

        return SwitchState.Unavailable;
    }

    private static bool TryPlanNearbySharingToggle(NearbySharingValues before, out NearbySharingValues target)
    {
        target = default;
        if (before.Near is not (0 or 1) || before.Other is < 0 or > 3 || before.Session != Math.Max(before.Near, before.Other))
        {
            return false;
        }

        int desired = 1 - before.Near;
        // Windows derives the session value from both channels; leave the other channel untouched.
        target = before with { Near = desired, Session = Math.Max(desired, before.Other) };
        return true;
    }

    private static bool WriteNearbySharingChange(RegistryKey key, NearbySharingValues before, NearbySharingValues target)
    {
        bool wroteNear = false;
        bool wroteSession = false;
        bool accepted = false;
        try
        {
            key.SetValue(NearShareValue, target.Near, RegistryValueKind.DWord);
            wroteNear = true;
            if (target.Session != before.Session)
            {
                key.SetValue(SessionValue, target.Session, RegistryValueKind.DWord);
                wroteSession = true;
            }

            uint value = (uint)target.Near;
            int result = PublishNearbySharingState(NearbyShareChange, 0, &value, sizeof(uint), 0);
            Log.Info($"Nearby sharing spike: requested={DescribeNearbySharingMode(target.Near)}; publish NTSTATUS=0x{result:X8}.");
            accepted = result >= 0;
            return accepted;
        }
        finally
        {
            if (!accepted && (wroteNear || wroteSession))
            {
                NearbySharingValues expected = before with
                {
                    Near = wroteNear ? target.Near : before.Near,
                    Session = wroteSession ? target.Session : before.Session
                };
                if (ReadNearbySharingValues(key) != expected)
                {
                    Log.Warn("Nearby sharing spike: state changed during failure; left it alone. Check Windows Settings.");
                }
                else
                {
                    if (wroteNear)
                    {
                        key.SetValue(NearShareValue, before.Near, RegistryValueKind.DWord);
                    }

                    if (wroteSession)
                    {
                        key.SetValue(SessionValue, before.Session, RegistryValueKind.DWord);
                    }

                    Log.Warn("Nearby sharing spike: request did not complete. Previous registry values restored. No retry.");
                }
            }
        }
    }

    private static NearbySharingValues ReadNearbySharingValues(RegistryKey? key) => new(
        ReadNearbyDword(key, NearShareValue), ReadNearbyDword(key, SessionValue), ReadNearbyDword(key, OtherChannelValue, missing: 0));

    private static bool NearbyRadioFlagsClear(RegistryKey? key)
    {
        using RegistryKey? page = key?.OpenSubKey("SettingsPage");
        return key is not null && ReadNearbyDword(page, "BluetoothLastDisabledNearShare", missing: 0) == 0
            && ReadNearbyDword(page, "WifiLastDisabledNearShare", missing: 0) == 0;
    }

    private static int ReadNearbyDword(RegistryKey? key, string name, int missing = -1)
    {
        object? value = key?.GetValue(name);
        return value is null ? missing : value is int number && key!.GetValueKind(name) == RegistryValueKind.DWord ? number : -1;
    }

    private static int ReadNearbySharingNotification(out int status)
    {
        ulong stateName = NearbyShareChange;
        uint size = sizeof(uint);
        uint stamp = 0;
        uint value = 0;
        status = QueryNearbySharingState(&stateName, 0, 0, &stamp, &value, &size);
        return status >= 0 && size == sizeof(uint) && value <= 3 ? (int)value : -1;
    }

    private static string DescribeNearbySharingMode(int value) => value switch
    {
        0 => "Off",
        1 => "My devices only",
        2 => "Everyone nearby",
        3 => "Family devices",
        _ => "Unknown"
    };

    [LibraryImport("cdp.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int CDPIsEnabled(out int isEnabled);

    [LibraryImport("ntdll.dll", EntryPoint = "NtQueryWnfStateData")]
    private static partial int QueryNearbySharingState(ulong* stateName, nint typeId, nint scope, uint* changeStamp, uint* buffer, uint* size);

    [LibraryImport("ntdll.dll", EntryPoint = "RtlPublishWnfStateData")]
    private static partial int PublishNearbySharingState(ulong stateName, nint typeId, uint* buffer, uint length, nint scope);

    private readonly record struct NearbySharingValues(int Near, int Session, int Other);
}
