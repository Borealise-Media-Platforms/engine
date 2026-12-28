// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using System.Runtime.InteropServices;
using Silk.NET.GLFW;

namespace Borealise.Engine.Platform;

/// <summary>
/// Shakes gamepads on a desktop, which GLFW cannot: through XInput on Windows (Xbox gamepads and those that pass for one) and the
/// kernel's force feedback on Linux. One it cannot reach stays still.
/// </summary>
internal sealed partial class DesktopRumble(Glfw glfw) : IDisposable
{
    private const string XInput = "78696e707574"; // how GLFW's id of an XInput gamepad begins: "xinput"

    private readonly Dictionary<int, (string Id, Action<GamepadMotors>? Shake, IDisposable? Device)> _open = [];

    public void Tell(int slot, GamepadMotors motors)
    {
        var id = glfw.JoystickPresent(slot) ? glfw.GetJoystickGUID(slot) : "";
        if (!_open.TryGetValue(slot, out var pad) || pad.Id != id)
        {
            pad.Device?.Dispose();
            _open[slot] = pad = id.Length == 0 ? (id, null, null) : Open(slot, id);
        }

        pad.Shake?.Invoke(motors);
    }

    public void Dispose()
    {
        foreach (var pad in _open.Values)
        {
            pad.Device?.Dispose();
        }

        _open.Clear();
    }

    private (string Id, Action<GamepadMotors>? Shake, IDisposable? Device) Open(int slot, string id)
    {
        // Several of one kind have one id: they are taken in the order both sides list them in.
        var before = Enumerable.Range(0, slot).Count(s => glfw.JoystickPresent(s) && glfw.GetJoystickGUID(s) is { } other && (OperatingSystem.IsWindows() ? other.StartsWith(XInput, StringComparison.Ordinal) : other == id));
        try
        {
            if (OperatingSystem.IsWindows() && id.StartsWith(XInput, StringComparison.Ordinal))
            {
                var user = Enumerable.Range(0, 4).Where(u => XInputGetState((uint)u, out _) == 0).Skip(before).Cast<int?>().FirstOrDefault();
                return (id, user is { } found ? motors => _ = XInputSetState((uint)found, new XInputVibration { Low = Word(motors.Low), High = Word(motors.High) }) : null, null);
            }

            if (OperatingSystem.IsLinux() && LinuxRumble.Open(id, before) is { } device)
            {
                return (id, device.Shake, device);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // a system without it
        }

        return (id, null, null);
    }

    internal static ushort Word(float strength) => (ushort)MathF.Round(Math.Clamp(strength, 0f, 1f) * ushort.MaxValue);

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputVibration
    {
        public ushort Low;
        public ushort High;
    }

    /// <summary>XINPUT_STATE, of which only whether there is one matters.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 16)]
    private struct XInputState
    {
        public uint Packet;
    }

    [LibraryImport("xinput1_4")]
    private static partial uint XInputGetState(uint user, out XInputState state);

    [LibraryImport("xinput1_4")]
    private static partial uint XInputSetState(uint user, in XInputVibration vibration);
}

/// <summary>One gamepad's force feedback in the Linux kernel: an effect in it (<c>struct ff_effect</c>) that is changed, started and stopped.</summary>
internal sealed partial class LinuxRumble : IDisposable
{
    internal const int EffectSize = 48, EventSize = 24;
    private const int ReadWrite = 0x2, NonBlocking = 0x800, CloseOnExec = 0x80000;
    private const uint GetId = 0x80084502, GetEffects = 0x80104535, SendEffect = 0x40304580; // EVIOCGID, EVIOCGBIT(EV_FF, 16), EVIOCSFF
    private const ushort ForceFeedback = 0x15, RumbleEffect = 0x50;

    private readonly int _file;
    private short _effect = -1;

    private LinuxRumble(int file) => _file = file;

    /// <summary>The one GLFW calls <paramref name="id"/>, after as many like it as <paramref name="skip"/>; null when there is none that shakes, or it may not be opened.</summary>
    public static LinuxRumble? Open(string id, int skip)
    {
        var files = Directory.Exists("/dev/input") ? Directory.GetFiles("/dev/input", "event*") : [];
        foreach (var path in files.OrderBy(f => int.TryParse(Path.GetFileName(f).AsSpan(5), CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue))
        {
            var file = OpenFile(path, ReadWrite | NonBlocking | CloseOnExec);
            if (file < 0)
            {
                continue;
            }

            var ids = new ushort[4];
            var effects = new byte[16];
            if (Control(file, GetId, ref ids[0]) >= 0 && IsNamed(id, ids) && Control(file, GetEffects, ref effects[0]) >= 0 && (effects[RumbleEffect / 8] & (1 << (RumbleEffect % 8))) != 0 && skip-- == 0)
            {
                return new LinuxRumble(file);
            }

            _ = CloseFile(file);
        }

        return null;
    }

    public void Shake(GamepadMotors motors)
    {
        if (motors.Low > 0f || motors.High > 0f)
        {
            var effect = Effect(_effect, motors);
            if (Control(_file, SendEffect, ref effect[0]) >= 0)
            {
                _effect = BitConverter.ToInt16(effect, 2); // the kernel's number for it
                Play(1);
            }
        }
        else if (_effect >= 0)
        {
            Play(0);
        }
    }

    /// <summary>Closing the file takes its effects away, which stops them.</summary>
    public void Dispose() => _ = CloseFile(_file);

    /// <summary>GLFW's id begins with the bus, maker, product and version, each as two bytes with the lower first and two zeros after it.</summary>
    internal static bool IsNamed(string id, ReadOnlySpan<ushort> ids)
    {
        var name = "";
        foreach (var part in ids)
        {
            name += string.Create(CultureInfo.InvariantCulture, $"{part & 0xFF:x2}{part >> 8:x2}0000");
        }

        return id.Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    internal static byte[] Effect(short number, GamepadMotors motors)
    {
        var effect = new byte[EffectSize];
        BitConverter.TryWriteBytes(effect.AsSpan(0), RumbleEffect);
        BitConverter.TryWriteBytes(effect.AsSpan(2), number);
        BitConverter.TryWriteBytes(effect.AsSpan(10), (ushort)Math.Clamp(motors.Seconds * 1000f, 1f, 32767f));
        BitConverter.TryWriteBytes(effect.AsSpan(16), DesktopRumble.Word(motors.Low));
        BitConverter.TryWriteBytes(effect.AsSpan(18), DesktopRumble.Word(motors.High));
        return effect;
    }

    private void Play(int times)
    {
        var command = new byte[EventSize]; // struct input_event, whose time the kernel does not read
        BitConverter.TryWriteBytes(command.AsSpan(16), ForceFeedback);
        BitConverter.TryWriteBytes(command.AsSpan(18), _effect);
        BitConverter.TryWriteBytes(command.AsSpan(20), times);
        _ = Write(_file, ref command[0], EventSize);
    }

    [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int OpenFile(string path, int flags);

    [LibraryImport("libc", EntryPoint = "close")]
    private static partial int CloseFile(int file);

    [LibraryImport("libc", EntryPoint = "ioctl")]
    private static partial int Control(int file, nuint request, ref ushort data);

    [LibraryImport("libc", EntryPoint = "ioctl")]
    private static partial int Control(int file, nuint request, ref byte data);

    [LibraryImport("libc", EntryPoint = "write")]
    private static partial nint Write(int file, ref byte data, nint length);
}
