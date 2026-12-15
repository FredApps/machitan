using System;
using System.IO;
using System.Threading;
using Machitan.Core;
using Microsoft.Win32;

namespace Machitan.Shell;

internal static class NightLightSpike
{
    internal const string Argument = "--night-light-spike";

    private const string NightLightStateKey =
        @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\" +
        @"default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";

    // shortcut: recognize only the observed CompactBinary v1 state layout; revisit if Windows changes it.
    private static ReadOnlySpan<byte> EnvelopePrefix => [0x43, 0x42, 0x01, 0x00, 0x0A, 0x02, 0x01, 0x00, 0x2A, 0x06];
    private static ReadOnlySpan<byte> PayloadList => [0x2A, 0x2B, 0x0E];
    private static ReadOnlySpan<byte> BondHeader => [0x43, 0x42, 0x01, 0x00];
    private static ReadOnlySpan<byte> ActiveField => [0x10, 0x00];
    private static ReadOnlySpan<byte> TransitionCauseField => [0xD0, 0x0A];
    private static ReadOnlySpan<byte> TransitionTimeField => [0xC6, 0x14];
    private static ReadOnlySpan<byte> UsableField => [0xC2, 0x1E];
    private static ReadOnlySpan<byte> EnvelopeEnd => [0, 0, 0];

    internal static void Run(string[] args)
    {
        bool toggle = args.Length == 2 && string.Equals(args[1], "toggle", StringComparison.OrdinalIgnoreCase);
        if (args.Length != 1 && !toggle)
        {
            Log.Warn($"Night light spike: expected {Argument} or {Argument} toggle. No change attempted.");
            return;
        }

        Log.Info($"Night light spike: Windows {Environment.OSVersion.Version}; mode={(toggle ? "toggle" : "read")}.");
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100))
        {
            Log.Warn("Night light spike: this probe requires Windows 11 24H2 or newer.");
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
            using RegistryKey? readKey = Registry.CurrentUser.OpenSubKey(NightLightStateKey, writable: false);
            byte[]? original = ReadNightLightData(readKey);
            if (original is null || !TryReadNightLightState(original, out NightLightRecord current))
            {
                if (diagnostic)
                {
                    Log.Warn("Night light: state is missing or its format is not recognized. No change attempted.");
                }

                return SwitchState.Unavailable;
            }

            if (current.UsableFlag == false)
            {
                return SwitchState.Unavailable;
            }

            if (diagnostic)
            {
                Log.Info($"Night light: before={(current.IsOn ? "On" : "Off")}.");
            }

            if ((!toggle && !requested.HasValue) || requested == current.IsOn)
            {
                return current.IsOn ? SwitchState.On : SwitchState.Off;
            }

            byte[] updated = BuildNightLightToggle(current, DateTimeOffset.UtcNow);
            using RegistryKey? writeKey = Registry.CurrentUser.OpenSubKey(NightLightStateKey, writable: true);
            if (writeKey is null || ReadNightLightData(writeKey) is not byte[] latest || !latest.AsSpan().SequenceEqual(original))
            {
                Log.Warn("Night light spike: state disappeared or changed before the write. No change attempted.");
                return SwitchState.Unavailable;
            }

            writeKey.SetValue("Data", updated, RegistryValueKind.Binary);
            Log.Info($"Night light spike: requested={(current.IsOn ? "Off" : "On")}.");
            Thread.Sleep(1000);

            if (ReadNightLightData(readKey) is byte[] saved && TryReadNightLightState(saved, out NightLightRecord after)
                && after.UsableFlag != false && after.IsOn != current.IsOn)
            {
                Log.Info($"Night light spike: registry readback={(after.IsOn ? "On" : "Off")}; check the Windows switch and screen tint.");
                return after.IsOn ? SwitchState.On : SwitchState.Off;
            }
            else
            {
                Log.Warn("Night light spike: requested state not present on readback. No retry.");
            }
        }
        catch (Exception ex)
        {
            if (diagnostic)
            {
                Log.Warn($"Night light: operation stopped: {ex.GetType().Name} (0x{ex.HResult:X8}). No retry.");
            }
        }

        return SwitchState.Unavailable;
    }

    private static byte[]? ReadNightLightData(RegistryKey? key)
    {
        return key?.GetValue("Data") is byte[] { Length: > 0 and <= 128 } data
            && key.GetValueKind("Data") == RegistryValueKind.Binary ? data : null;
    }

    private static bool TryReadNightLightState(byte[] data, out NightLightRecord state)
    {
        state = default;
        using var stream = new MemoryStream(data, writable: false);
        using var reader = new BinaryReader(stream);
        try
        {
            if (!TakeNightLightBytes(reader, EnvelopePrefix))
            {
                return false;
            }

            long modified = reader.Read7BitEncodedInt64();
            if (modified <= 0 || modified > long.MaxValue - 2 || !TakeNightLightBytes(reader, PayloadList))
            {
                return false;
            }

            int payloadLength = reader.Read7BitEncodedInt();
            if (payloadLength < BondHeader.Length + 1 || (long)payloadLength + EnvelopeEnd.Length != stream.Length - stream.Position
                || !TakeNightLightBytes(reader, BondHeader))
            {
                return false;
            }

            bool isOn = TakeNightLightBytes(reader, ActiveField);
            if ((TakeNightLightBytes(reader, TransitionCauseField) && reader.Read7BitEncodedInt() is not (0 or 2))
                || (TakeNightLightBytes(reader, TransitionTimeField) && reader.Read7BitEncodedInt64() < 0))
            {
                return false;
            }

            bool? usableFlag = null;
            if (TakeNightLightBytes(reader, UsableField))
            {
                byte flag = reader.ReadByte();
                if (flag > 1)
                {
                    return false;
                }

                usableFlag = flag == 1;
            }

            if (reader.ReadByte() != 0 || !TakeNightLightBytes(reader, EnvelopeEnd) || stream.Position != stream.Length)
            {
                return false;
            }

            state = new NightLightRecord(modified, isOn, usableFlag);
            return true;
        }
        catch (Exception ex) when (ex is EndOfStreamException or FormatException)
        {
            return false;
        }
    }

    private static bool TakeNightLightBytes(BinaryReader reader, ReadOnlySpan<byte> expected)
    {
        long start = reader.BaseStream.Position;
        foreach (byte expectedByte in expected)
        {
            if (reader.BaseStream.ReadByte() != expectedByte)
            {
                reader.BaseStream.Position = start;
                return false;
            }
        }

        return true;
    }

    private static byte[] BuildNightLightToggle(NightLightRecord current, DateTimeOffset now)
    {
        using var payloadStream = new MemoryStream();
        using var payload = new BinaryWriter(payloadStream);
        payload.Write(BondHeader);
        if (!current.IsOn)
        {
            payload.Write(ActiveField);
        }

        payload.Write(TransitionCauseField);
        payload.Write7BitEncodedInt(2); // Bond's signed value 1 (manual), zigzag encoded.
        payload.Write(TransitionTimeField);
        payload.Write7BitEncodedInt64(now.UtcDateTime.ToFileTimeUtc());
        if (current.UsableFlag.HasValue)
        {
            payload.Write(UsableField);
            payload.Write(current.UsableFlag.Value);
        }

        payload.Write((byte)0);
        byte[] payloadBytes = payloadStream.ToArray();

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(EnvelopePrefix);
        // Advance the stored Unix timestamp the way Windows does for a manual change.
        writer.Write7BitEncodedInt64(Math.Max(current.Modified + 2, now.ToUnixTimeSeconds()));
        writer.Write(PayloadList);
        writer.Write7BitEncodedInt(payloadBytes.Length);
        writer.Write(payloadBytes);
        writer.Write(EnvelopeEnd);
        return stream.ToArray();
    }

    private readonly record struct NightLightRecord(long Modified, bool IsOn, bool? UsableFlag);
}
