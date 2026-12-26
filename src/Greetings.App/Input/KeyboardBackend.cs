// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.LinuxFramebuffer.Input;
using Avalonia.Threading;

namespace Greetings.App.Input;

[SupportedOSPlatform("linux")]
internal sealed class KeyboardBackend(
    IReadOnlyList<string> devices,
    Func<IGreeterKeyboard?> keyboard,
    Action<Action>? post = null,
    InputGate? gate = null) : IInputBackend
{
    private const int EventSize = 24;

    private const int Interrupted = 4;

    internal const ushort EventKey = 0x01;

    internal const ushort BackspaceCode = 14;

    private const uint BackSpace = 0xFF08;

    private const uint Return = 0xFF0D;

    private const uint KeypadEnter = 0xFF8D;

    private const uint Up = 0xFF52;

    private const uint Down = 0xFF54;

    private const uint Left = 0xFF51;

    private const uint Right = 0xFF53;

    private const uint Escape = 0xFF1B;

    private const uint Tab = 0xFF09;

    private const uint IsoLeftTab = 0xFE20;

    private const int EffectiveModifiers = 8;

    private const uint EffectiveMods = 8;

    private const int ComposedStatus = 2;

    private const int CancelledStatus = 3;

    private const int KeyMaximum = 0x2FF;

    private const int KeyA = 30;

    private static readonly IntPtr LockName = Marshal.StringToHGlobalAnsi("Lock");

    private static readonly int[] ModifierKeys = [42, 54, 29, 97, 125, 126, 56, 100];

    private readonly Action<Action> _post = post ?? (action => Dispatcher.UIThread.Post(action));

    private readonly InputGate _gate = gate ?? new InputGate();

    private readonly object _stateLock = new object();

    private readonly List<SafeHandle> _handles = [];

    private readonly List<int> _descriptors = [];

    private IntPtr _context;

    private IntPtr _keymap;

    private IntPtr _state;

    private IntPtr _composeTable;

    private IntPtr _compose;

    private bool _capsLock;

    private long _dropped;

    private long _accepted;

    private long _synDropped;

    private int _logAfterResume;

    public void Initialize(IScreenInfoProvider screen, Action<Avalonia.Input.Raw.RawInputEventArgs> onInput)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(onInput);

        if (!InitializeKeymap())
        {
            return;
        }

        foreach (var path in devices)
        {
            try
            {
                var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var descriptor = (int)handle.DangerousGetHandle();
                if (!SupportsKeyboard(descriptor))
                {
                    handle.Dispose();
                    continue;
                }

                var clockError = EvdevClock.UseMonotonic(descriptor);
                if (clockError != 0)
                {
                    Console.Error.WriteLine($"greetings: {path} keeps the realtime clock ({clockError}); the resume gate cannot drop the session's queued keys.");
                }

                _handles.Add(handle);
                _descriptors.Add(descriptor);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"greetings: {path} is not readable ({exception.GetType().Name}).");
            }
        }

        foreach (var descriptor in _descriptors)
        {
            var reading = descriptor;
            new Thread(() => Read(reading))
            {
                IsBackground = true,
                Name = "greetings-keyboard",
            }.Start();
        }
    }

    internal bool InitializeKeymap()
    {
        _context = CreateContext(0);
        if (_context == IntPtr.Zero)
        {
            return false;
        }

        var names = new RuleNames
        {
            Rules = Marshal.StringToHGlobalAnsi("evdev"),
            Model = Marshal.StringToHGlobalAnsi(Environment.GetEnvironmentVariable("XKB_DEFAULT_MODEL") ?? string.Empty),
            Layout = Marshal.StringToHGlobalAnsi(Environment.GetEnvironmentVariable("XKB_DEFAULT_LAYOUT") ?? string.Empty),
            Variant = Marshal.StringToHGlobalAnsi(Environment.GetEnvironmentVariable("XKB_DEFAULT_VARIANT") ?? string.Empty),
            Options = Marshal.StringToHGlobalAnsi(Environment.GetEnvironmentVariable("XKB_DEFAULT_OPTIONS") ?? string.Empty),
        };

        try
        {
            _keymap = CreateKeymap(_context, ref names, 0);
        }
        finally
        {
            Marshal.FreeHGlobal(names.Rules);
            Marshal.FreeHGlobal(names.Model);
            Marshal.FreeHGlobal(names.Layout);
            Marshal.FreeHGlobal(names.Variant);
            Marshal.FreeHGlobal(names.Options);
        }

        if (_keymap == IntPtr.Zero || (_state = CreateState(_keymap)) == IntPtr.Zero)
        {
            return false;
        }

        var locale = Environment.GetEnvironmentVariable("LC_ALL")
            ?? Environment.GetEnvironmentVariable("LC_CTYPE")
            ?? Environment.GetEnvironmentVariable("LANG")
            ?? "C";
        var localePointer = Marshal.StringToHGlobalAnsi(locale);
        try
        {
            _composeTable = CreateComposeTable(_context, localePointer, 0);
            if (_composeTable != IntPtr.Zero)
            {
                _compose = CreateComposeState(_composeTable, 0);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(localePointer);
        }

        return true;
    }

    public void SetInputRoot(Avalonia.Input.IInputRoot root)
    {
    }

    private void Read(int descriptor)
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
                lock (_stateLock)
                {
                    Dispatch(buffer, offset);
                }
            }
        }
    }

    internal void Dispatch(byte[] buffer, int offset)
    {
        if (!_gate.Accepts(TimestampMilliseconds(buffer, offset)))
        {
            _ = Interlocked.Increment(ref _dropped);
            return;
        }

        _ = Interlocked.Increment(ref _accepted);
        var (type, code, value) = Decode(buffer, offset);
        if (type == 0 && code == 3)
        {
            _ = Interlocked.Increment(ref _synDropped);
        }

        if (type == EventKey && Interlocked.Exchange(ref _logAfterResume, 0) != 0)
        {
            var modifiers = _state == IntPtr.Zero ? 0 : StateMods(_state, EffectiveMods);
            Console.Error.WriteLine($"greetings: keyboard resumed; dropped={Interlocked.Read(ref _dropped)}; accepted={Interlocked.Read(ref _accepted)}; syn_dropped={Interlocked.Read(ref _synDropped)}; modifiers=0x{modifiers:x}.");
        }

        if (type != EventKey)
        {
            return;
        }

        if (value == 2)
        {
            if (RepeatsBackspace(code, value))
            {
                var repeatTarget = keyboard();
                if (repeatTarget is not null)
                {
                    _post(repeatTarget.Backspace);
                }
            }

            return;
        }

        if (value != 0 && value != 1)
        {
            return;
        }

        var keycode = code + 8;
        var pressed = value == 1;
        _ = StateUpdateKey(_state, (uint)keycode, pressed ? 1u : 0u);
        var target = keyboard();
        var caps = ModIsActive(_state, LockName, EffectiveModifiers) != 0;
        if (caps != _capsLock)
        {
            _capsLock = caps;
            if (target is not null)
            {
                _post(() => target.SetCapsLock(caps));
            }
        }

        if (!pressed || Array.IndexOf(ModifierKeys, (int)code) >= 0 || target is null)
        {
            return;
        }

        var symbol = OneSymbol(_state, (uint)keycode);

        if (symbol == BackSpace)
        {
            ResetCompose();
            _post(target.Backspace);
            return;
        }

        if (symbol is Return or KeypadEnter)
        {
            ResetCompose();
            _post(target.Submit);
            return;
        }

        if (TryMapNavigation(symbol, out var key))
        {
            ResetCompose();
            _post(() => target.Navigate(key));
            return;
        }

        if (_compose != IntPtr.Zero && Composed(symbol, out var composed))
        {
            if (composed.Length > 0)
            {
                _post(() => target.Type(composed));
            }

            return;
        }

        var text = KeyText(_state, keycode);
        if (text.Length > 0 && !char.IsControl(text[0]))
        {
            _post(() => target.Type(text));
        }
    }

    internal static bool TryMapNavigation(uint symbol, out GreeterKey key)
    {
        switch (symbol)
        {
            case Up:
                key = GreeterKey.Up;
                return true;
            case Down:
                key = GreeterKey.Down;
                return true;
            case Left:
                key = GreeterKey.Left;
                return true;
            case Right:
                key = GreeterKey.Right;
                return true;
            case Tab:
                key = GreeterKey.Tab;
                return true;
            case IsoLeftTab:
                key = GreeterKey.BackTab;
                return true;
            case Escape:
                key = GreeterKey.Escape;
                return true;
            default:
                key = default;
                return false;
        }
    }

    private bool Composed(uint symbol, out string composed)
    {
        composed = string.Empty;
        _ = Feed(_compose, symbol);
        var status = ComposeStatus(_compose);
        if (status == CancelledStatus)
        {
            ResetCompose();
            return false;
        }

        if (status != ComposedStatus)
        {
            return false;
        }

        var buffer = Marshal.AllocHGlobal(64);
        var length = Math.Min(ComposeGetUtf8(_compose, buffer, 64), 63);
        composed = length > 0 ? Marshal.PtrToStringUTF8(buffer, length) : string.Empty;
        Marshal.FreeHGlobal(buffer);
        ResetCompose();
        return true;
    }

    private void ResetCompose()
    {
        if (_compose != IntPtr.Zero)
        {
            ComposeReset(_compose);
        }
    }

    internal void Resume(long at)
    {
        _gate.ResumeAt = at;
        ResetState();
    }

    internal void ResetState()
    {
        lock (_stateLock)
        {
            if (_state != IntPtr.Zero)
            {
                StateUnref(_state);
                _state = _keymap != IntPtr.Zero ? CreateState(_keymap) : IntPtr.Zero;
            }

            ResetCompose();
            _capsLock = false;
            var target = keyboard();
            if (target is not null)
            {
                _post(() => target.SetCapsLock(false));
            }

            _ = Interlocked.Exchange(ref _dropped, 0);
            _ = Interlocked.Exchange(ref _accepted, 0);
            _ = Interlocked.Exchange(ref _synDropped, 0);
            Volatile.Write(ref _logAfterResume, 1);
        }
    }

    internal static (ushort Type, ushort Code, int Value) Decode(byte[] buffer, int offset)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        var packed = BinaryPrimitives.ReadUInt64LittleEndian(buffer.AsSpan(offset + 16, 8));
        return ((ushort)packed, (ushort)(packed >> 16), (int)(packed >> 32));
    }

    internal static bool RepeatsBackspace(ushort code, int value) => value == 2 && code == BackspaceCode;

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

    private static bool SupportsKeyboard(int descriptor)
    {
        var length = (KeyMaximum + 8) / 8;
        var bits = new byte[length];
        var request = unchecked((nuint)((2u << 30) | ((uint)length << 16) | (0x45u << 8) | (0x20u + EventKey)));
        return ControlBits(descriptor, request, bits) >= 0 && HasBit(bits, KeyA);
    }

    private static string KeyText(IntPtr state, int keycode)
    {
        var character = KeyToUtf32(state, (uint)keycode);
        return character == 0 || character > 0x10FFFF ? string.Empty : char.ConvertFromUtf32((int)character);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RuleNames
    {
        public IntPtr Rules;

        public IntPtr Model;

        public IntPtr Layout;

        public IntPtr Variant;

        public IntPtr Options;
    }

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_context_new")]
    private static extern IntPtr CreateContext(int flags);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_keymap_new_from_names")]
    private static extern IntPtr CreateKeymap(IntPtr context, ref RuleNames names, int flags);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_state_new")]
    private static extern IntPtr CreateState(IntPtr keymap);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_state_unref")]
    private static extern void StateUnref(IntPtr state);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_state_serialize_mods")]
    private static extern uint StateMods(IntPtr state, uint components);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_state_update_key")]
    private static extern uint StateUpdateKey(IntPtr state, uint keycode, uint direction);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_state_key_get_utf32")]
    private static extern uint KeyToUtf32(IntPtr state, uint keycode);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_state_key_get_one_sym")]
    private static extern uint OneSymbol(IntPtr state, uint keycode);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_state_mod_name_is_active")]
    private static extern int ModIsActive(IntPtr state, IntPtr name, uint components);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_compose_table_new_from_locale")]
    private static extern IntPtr CreateComposeTable(IntPtr context, IntPtr locale, int flags);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_compose_state_new")]
    private static extern IntPtr CreateComposeState(IntPtr table, int flags);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_compose_state_feed")]
    private static extern uint Feed(IntPtr state, uint keysym);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_compose_state_get_status")]
    private static extern int ComposeStatus(IntPtr state);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_compose_state_get_utf8")]
    private static extern int ComposeGetUtf8(IntPtr state, IntPtr buffer, nuint size);

    [DllImport("libxkbcommon.so.0", EntryPoint = "xkb_compose_state_reset")]
    private static extern void ComposeReset(IntPtr state);

    [DllImport("libc", EntryPoint = "read", SetLastError = true)]
    private static extern int ReadDescriptor(int descriptor, byte[] buffer, int count);

    [DllImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static extern int ControlBits(int descriptor, nuint request, byte[] data);
}
