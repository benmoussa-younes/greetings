// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.LinuxFramebuffer.Input;
using Avalonia.Threading;

namespace Greetings.App.Input;

[SupportedOSPlatform("linux")]
internal sealed class PointerBackend(
    IReadOnlyList<string> devices,
    Func<IPointerSink?> sink,
    Action<Action>? post = null,
    InputGate? gate = null) : IInputBackend
{
    private const int EventSize = 24;

    private const int Interrupted = 4;

    private const ushort EventKey = 0x01;

    private const ushort EventRelative = 0x02;

    private const ushort EventAbsolute = 0x03;

    private const ushort RelativeX = 0x00;

    private const ushort RelativeY = 0x01;

    private const ushort ButtonLeft = 0x110;

    private const ushort AbsolutePositionX = 0x35;

    private const ushort AbsolutePositionY = 0x36;

    private const int RelativeMaximum = 0x0F;

    private const int AbsoluteMaximum = 0x3F;

    private readonly Action<Action> _post = post ?? (action => Dispatcher.UIThread.Post(action));

    private readonly InputGate _gate = gate ?? new InputGate();

    private readonly object _trackerLock = new object();

    private readonly List<TouchpadTracker> _trackers = [];

    private readonly List<SafeHandle> _handles = [];

    private long _dropped;

    private long _accepted;

    private int _logAfterResume;

    public void Initialize(IScreenInfoProvider screen, Action<RawInputEventArgs> onInput)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(onInput);

        foreach (var path in devices)
        {
            try
            {
                var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var descriptor = (int)handle.DangerousGetHandle();
                if (!SupportsPointer(descriptor))
                {
                    handle.Dispose();
                    continue;
                }

                var clockError = EvdevClock.UseMonotonic(descriptor);
                if (clockError != 0)
                {
                    Console.Error.WriteLine($"greetings: {path} keeps the realtime clock ({clockError}); the resume gate cannot drop the session's queued events.");
                }

                _handles.Add(handle);
                var tracker = CreateTracker(descriptor);
                if (tracker is not null)
                {
                    lock (_trackerLock)
                    {
                        _trackers.Add(tracker);
                    }
                }

                new Thread(() => Read(descriptor, tracker))
                {
                    IsBackground = true,
                    Name = "greetings-pointer",
                }.Start();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"greetings: {path} is not readable ({exception.GetType().Name}).");
            }
        }
    }

    public void SetInputRoot(IInputRoot root)
    {
    }

    internal void Dispatch(byte[] buffer, int offset, TouchpadTracker? tracker = null)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        if (!_gate.Accepts(TimestampMilliseconds(buffer, offset)))
        {
            _ = Interlocked.Increment(ref _dropped);
            return;
        }

        _ = Interlocked.Increment(ref _accepted);
        if (Interlocked.Exchange(ref _logAfterResume, 0) != 0)
        {
            Console.Error.WriteLine($"greetings: pointer resumed; dropped={Interlocked.Read(ref _dropped)}; accepted={Interlocked.Read(ref _accepted)}.");
        }

        var (type, code, value) = Decode(buffer, offset);
        if (tracker is not null && tracker.Feed(type, code, value, TimestampMilliseconds(buffer, offset)) is { } action)
        {
            Deliver(action);
        }

        if (type == EventRelative && (code == RelativeX || code == RelativeY))
        {
            var delta = new Point(code == RelativeX ? value : 0, code == RelativeY ? value : 0);
            if (sink() is { } target)
            {
                _post(() => target.MoveCursor(delta));
            }

            return;
        }

        if (type == EventKey && code == ButtonLeft && sink() is { } pointer)
        {
            if (value == 1)
            {
                _post(pointer.PointerDown);
            }
            else if (value == 0)
            {
                _post(pointer.PointerUp);
            }
        }
    }

    internal static (ushort Type, ushort Code, int Value) Decode(byte[] buffer, int offset)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        var packed = BinaryPrimitives.ReadUInt64LittleEndian(buffer.AsSpan(offset + 16, 8));
        return ((ushort)packed, (ushort)(packed >> 16), (int)(packed >> 32));
    }

    internal static long TimestampMilliseconds(byte[] buffer, int offset)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        var seconds = BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(offset, 8));
        var microseconds = BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(offset + 8, 8));
        return (seconds * 1000) + (microseconds / 1000);
    }

    internal static bool HasBit(byte[] bits, int code)
    {
        ArgumentNullException.ThrowIfNull(bits);
        var index = code >> 3;
        return index < bits.Length && (bits[index] & (1 << (code & 7))) != 0;
    }

    private static bool SupportsPointer(int descriptor) =>
        Supports(descriptor, EventRelative, RelativeX, RelativeMaximum) ||
        Supports(descriptor, EventAbsolute, AbsolutePositionX, AbsoluteMaximum);

    private static bool Supports(int descriptor, ushort eventType, ushort code, int maximum)
    {
        var length = (maximum + 8) / 8;
        var bits = new byte[length];
        var request = unchecked((nuint)((2u << 30) | ((uint)length << 16) | (0x45u << 8) | (0x20u + eventType)));
        return ControlBits(descriptor, request, bits) >= 0 && HasBit(bits, code);
    }

    private static TouchpadTracker? CreateTracker(int descriptor)
    {
        var width = AxisRange(descriptor, AbsolutePositionX);
        var height = AxisRange(descriptor, AbsolutePositionY);
        return width > 0 && height > 0 ? new TouchpadTracker(width, height) : null;
    }

    private static double AxisRange(int descriptor, ushort axis)
    {
        var request = unchecked((nuint)((2u << 30) | (24u << 16) | (0x45u << 8) | (0x40u + axis)));
        var info = new int[6];
        if (ControlDevice(descriptor, request, info) < 0)
        {
            return 0;
        }

        return (double)info[2] - info[1] + 1;
    }

    internal void Resume(long at)
    {
        _gate.ResumeAt = at;
        lock (_trackerLock)
        {
            foreach (var tracker in _trackers)
            {
                tracker.Reset();
            }
        }

        _ = Interlocked.Exchange(ref _dropped, 0);
        _ = Interlocked.Exchange(ref _accepted, 0);
        Volatile.Write(ref _logAfterResume, 1);
    }

    private void Deliver(TouchpadAction action)
    {
        if (sink() is not { } target)
        {
            return;
        }

        if (action.DeltaX != 0 || action.DeltaY != 0)
        {
            _post(() => target.MoveByFraction(action.DeltaX, action.DeltaY));
        }

        if (action.Tap)
        {
            _post(target.Click);
        }
    }

    private void Read(int descriptor, TouchpadTracker? tracker)
    {
        var buffer = new byte[EventSize * 64];
        while (true)
        {
            var read = ReadDescriptor(descriptor, buffer, buffer.Length);
            if (read == 0)
            {
                return;
            }

            if (read < 0)
            {
                if (Marshal.GetLastSystemError() == Interrupted)
                {
                    continue;
                }

                return;
            }

            for (var offset = 0; offset + EventSize <= read; offset += EventSize)
            {
                Dispatch(buffer, offset, tracker);
            }
        }
    }

    [DllImport("libc", EntryPoint = "read", SetLastError = true)]
    private static extern int ReadDescriptor(int descriptor, byte[] buffer, int count);

    [DllImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static extern int ControlDevice(int descriptor, nuint request, int[] data);

    [DllImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static extern int ControlBits(int descriptor, nuint request, byte[] data);
}
