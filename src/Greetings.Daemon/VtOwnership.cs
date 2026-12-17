// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Core.Results;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class VtOwnership : IDisposable, IVtOwnership
{
    private const nuint SetModeRequest = 0x5602;

    private const nuint GetStateRequest = 0x5603;

    private const nuint ReleaseDisplayRequest = 0x5605;

    private const nuint ActivateRequest = 0x5606;

    private const nuint SetKdModeRequest = 0x4B3A;

    private const nuint GetKdModeRequest = 0x4B3B;

    private const byte ProcessMode = 1;

    private const int GraphicsMode = 1;

    private const int TextMode = 0;

    private const int ReadWrite = 2;

    private const int NoControllingTerminal = 256;

    private const int CloseOnExec = 0x80000;

    private const uint Echo = 0x00000008;

    private const uint EchoNewline = 0x00000040;

    private const int SetNow = 0;

    private static readonly byte[] ClearSequence = "\u001b[2J\u001b[0;0H\u001b[0m\u001b[?25l"u8.ToArray();

    private readonly int _descriptor;

    private VtSignalPump? _pump;

    private VtOwnership(int descriptor, int number)
    {
        _descriptor = descriptor;
        Number = number;
    }

    internal int Number { get; }

    internal static Result<VtOwnership> Claim(string device)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(device);

        if (!int.TryParse(device.AsSpan(device.LastIndexOf("tty", StringComparison.Ordinal) + 3), out var number) || number < 1)
        {
            return Result<VtOwnership>.Failure(new CoreError("vt.device", $"{device} is not a virtual terminal."));
        }

        if (!VtSignalPump.AllThreadsBlocked())
        {
            return Refused("the VT signals are not blocked on every thread");
        }

        try
        {
            var descriptor = Open(device, ReadWrite | NoControllingTerminal | CloseOnExec);
            if (descriptor < 0)
            {
                return Refused("the terminal could not be opened");
            }

            var ownership = new VtOwnership(descriptor, number);
            ownership._pump = new VtSignalPump(ownership.Acknowledge, static () => Environment.Exit(1));
            ownership._pump.Start();
            if (!ownership._pump.Invoke(ownership.SetProcessMode, TimeSpan.FromMilliseconds(500)))
            {
                ownership.Dispose();
                return Refused("the terminal refused to be owned");
            }

            if (!Silence(descriptor))
            {
                Console.Error.WriteLine("greetingsd: the terminal echo could not be disabled.");
            }

            if (!ownership.SetGraphics())
            {
                ownership.Dispose();
                return Refused("the terminal refused the graphics mode");
            }

            ownership.Clear();
            return Result<VtOwnership>.Success(ownership);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Result<VtOwnership>.Failure(new CoreError("vt.open", $"{device} could not be opened ({exception.GetType().Name})."));
        }
    }

    public bool SetGraphics() => Ioctl(_descriptor, SetKdModeRequest, GraphicsMode) == 0;

    public bool SetText() => Ioctl(_descriptor, SetKdModeRequest, TextMode) == 0;

    public bool Reclaim()
    {
        var pump = _pump;
        if (pump is null || !pump.Invoke(SetProcessMode, TimeSpan.FromMilliseconds(500)))
        {
            return false;
        }

        if (!Silence(_descriptor))
        {
            Console.Error.WriteLine("greetingsd: the terminal echo could not be disabled.");
        }

        if (!SetGraphics())
        {
            return false;
        }

        Clear();
        return true;
    }

    public int ConsoleMode()
    {
        var mode = 0;
        return IoctlRead(_descriptor, GetKdModeRequest, ref mode) == 0 ? mode : -1;
    }

    public void Clear() => _ = Write(_descriptor, ClearSequence, (nuint)ClearSequence.Length);

    internal static bool TrySetConsoleMode(string device, bool graphics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(device);

        var descriptor = Open(device, ReadWrite | NoControllingTerminal | CloseOnExec);
        if (descriptor < 0)
        {
            return false;
        }

        try
        {
            return Ioctl(descriptor, SetKdModeRequest, graphics ? GraphicsMode : TextMode) == 0;
        }
        finally
        {
            _ = Close(descriptor);
        }
    }

    public int ActiveTerminal()
    {
        var state = new VtState { Active = 0, Signal = 0, State = 0 };
        return IoctlPointer(_descriptor, GetStateRequest, ref state) == 0 ? state.Active : -1;
    }

    public bool Activate(int number)
    {
        if (Ioctl(_descriptor, ActivateRequest, number) != 0)
        {
            return false;
        }

        var deadline = Environment.TickCount64 + 1000;
        while (Environment.TickCount64 < deadline)
        {
            if (ActiveTerminal() == number)
            {
                return true;
            }

            Thread.Sleep(20);
        }

        return ActiveTerminal() == number;
    }

    public void Dispose()
    {
        var pump = _pump;
        _pump = null;
        pump?.Dispose();
        var auto = new VtMode { Mode = 0, WaitV = 0, ReleaseSignal = 0, AcquireSignal = 0, ForceSignal = 0 };
        _ = IoctlPointer(_descriptor, SetModeRequest, ref auto);
        _ = Close(_descriptor);
    }

    private bool Acknowledge(int allow) => Ioctl(_descriptor, ReleaseDisplayRequest, allow) == 0;

    private bool SetProcessMode()
    {
        var mode = new VtMode
        {
            Mode = ProcessMode,
            WaitV = 0,
            ReleaseSignal = VtSignalPump.ReleaseSignal,
            AcquireSignal = VtSignalPump.AcquireSignal,
            ForceSignal = 0,
        };

        return IoctlPointer(_descriptor, SetModeRequest, ref mode) == 0;
    }

    internal static bool Silence(int descriptor)
    {
        var termios = new Termios { Control = new byte[32] };
        if (TerminalSettings(descriptor, ref termios) != 0)
        {
            return false;
        }

        termios.Local &= ~(Echo | EchoNewline);
        return SetTerminal(descriptor, SetNow, ref termios) == 0;
    }

    private static Result<VtOwnership> Refused(string message) =>
        Result<VtOwnership>.Failure(new CoreError("vt.refused", message));

    [StructLayout(LayoutKind.Sequential)]
    private struct Termios
    {
        public uint Input;

        public uint Output;

        public uint ControlFlag;

        public uint Local;

        public byte Line;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] Control;

        public uint InputSpeed;

        public uint OutputSpeed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct VtMode
    {
        public byte Mode;

        public byte WaitV;

        public short ReleaseSignal;

        public short AcquireSignal;

        public short ForceSignal;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct VtState
    {
        public ushort Active;

        public ushort Signal;

        public ushort State;
    }

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open(string path, int flags);

    [DllImport("libc", EntryPoint = "close")]
    private static extern int Close(int descriptor);

    [DllImport("libc", EntryPoint = "write", SetLastError = true)]
    private static extern nint Write(int descriptor, byte[] buffer, nuint count);

    [DllImport("libc", EntryPoint = "ioctl")]
    private static extern int Ioctl(int descriptor, nuint request, int argument);

    [DllImport("libc", EntryPoint = "ioctl")]
    private static extern int IoctlPointer(int descriptor, nuint request, ref VtMode argument);

    [DllImport("libc", EntryPoint = "ioctl")]
    private static extern int IoctlPointer(int descriptor, nuint request, ref VtState argument);

    [DllImport("libc", EntryPoint = "ioctl")]
    private static extern int IoctlRead(int descriptor, nuint request, ref int argument);

    [DllImport("libc", EntryPoint = "tcgetattr", SetLastError = true)]
    private static extern int TerminalSettings(int descriptor, ref Termios termios);

    [DllImport("libc", EntryPoint = "tcsetattr", SetLastError = true)]
    private static extern int SetTerminal(int descriptor, int action, ref Termios termios);
}
