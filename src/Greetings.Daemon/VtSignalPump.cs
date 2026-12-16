// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class VtSignalPump : IDisposable
{
    internal const int ReleaseSignal = 10;

    internal const int AcquireSignal = 12;

    private const int SignalBlock = 0;

    private const int SignalSetMask = 2;

    private const int SignalSetSize = 128;

    private const int SignalBlockMask = 0x0A00;

    private const int Again = 11;

    private const int Interrupted = 4;

    private const int SignalInfoSize = 128;

    private const int NonBlock = 0x800;

    private const int CloseOnExec = 0x80000;

    private const int PollIn = 0x001;

    private const int PollError = 0x008;

    private const int PollHangUp = 0x010;

    private const int PollInvalid = 0x020;

    private const string RestartVariable = "GREETINGS_VT_SIGNALS";

    private readonly Func<int, bool> _acknowledge;

    private readonly Action? _onFatal;

    private readonly object _gate = new();

    private readonly Queue<Request> _requests = [];

    private readonly ManualResetEventSlim _started = new(false);

    private Thread? _thread;

    private int _signalDescriptor;

    private int _wakeDescriptor;

    private volatile bool _stopping;

    private int _disposed;

    internal VtSignalPump(Func<int, bool> acknowledge, Action? onFatal = null)
    {
        ArgumentNullException.ThrowIfNull(acknowledge);

        _acknowledge = acknowledge;
        _onFatal = onFatal;
    }

    internal int NativeId { get; private set; }

    internal int ManagedThreadId { get; private set; }

    internal static bool EnsureMasked()
    {
        if (!BlockCurrentThread(out var previous))
        {
            Console.Error.WriteLine("greetingsd: the VT signal mask could not be set on the main thread.");
            return false;
        }

        Marshal.FreeHGlobal(previous);
        if (AllThreadsBlocked())
        {
            return true;
        }

        if (Environment.GetEnvironmentVariable(RestartVariable) == "1")
        {
            Console.Error.WriteLine("greetingsd: a thread still does not block the VT signals.");
            return false;
        }

        return RestartWithBlockedSignals();
    }

    internal static bool BlockCurrentThread(out IntPtr previous)
    {
        previous = Marshal.AllocHGlobal(SignalSetSize);
        var set = AllocateSignalSet();
        try
        {
            var result = PthreadSignalMask(SignalBlock, set, previous);
            if (result != 0)
            {
                Marshal.FreeHGlobal(previous);
                previous = IntPtr.Zero;
                return false;
            }

            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(set);
        }
    }

    internal static void RestoreCurrentThread(IntPtr previous)
    {
        if (previous == IntPtr.Zero)
        {
            return;
        }

        try
        {
            _ = PthreadSignalMask(SignalSetMask, previous, IntPtr.Zero);
        }
        finally
        {
            Marshal.FreeHGlobal(previous);
        }
    }

    internal static bool CurrentThreadBlocked()
    {
        try
        {
            var line = File.ReadLines("/proc/thread-self/status")
                .FirstOrDefault(candidate => candidate.StartsWith("SigBlk:", StringComparison.Ordinal));
            return line is not null && ParsesBlocked(line);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static bool AllThreadsBlocked() => AllThreadsBlocked("/proc/self/task");

    internal static bool AllThreadsBlocked(string taskDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(taskDirectory);

        string[] directories;
        try
        {
            directories = Directory.GetDirectories(taskDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        var checkedThreads = 0;
        foreach (var directory in directories)
        {
            string? line;
            try
            {
                line = File.ReadLines(Path.Combine(directory, "status"))
                    .FirstOrDefault(candidate => candidate.StartsWith("SigBlk:", StringComparison.Ordinal));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            if (line is null || !ParsesBlocked(line))
            {
                return false;
            }

            checkedThreads += 1;
        }

        return checkedThreads > 0;
    }

    internal void Start()
    {
        if (_thread is not null)
        {
            return;
        }

        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "vt-signals",
        };
        _thread.Start();
        _ = _started.Wait(TimeSpan.FromSeconds(2));
    }

    internal bool Invoke(Func<bool> work, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(work);

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (_stopping || Volatile.Read(ref _disposed) != 0)
            {
                return false;
            }

            _requests.Enqueue(new Request(work, completion));
        }

        Wake();
        return completion.Task.Wait(timeout) && completion.Task.Result;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _stopping = true;
        Wake();
        var thread = _thread;
        if (thread is not null && thread != Thread.CurrentThread)
        {
            _ = thread.Join(TimeSpan.FromSeconds(2));
        }

        _started.Dispose();
    }

    private static bool RestartWithBlockedSignals()
    {
        var arguments = Environment.GetCommandLineArgs().ToList();
        if (arguments.Count == 0)
        {
            arguments.Add("/proc/self/exe");
        }

        var environment = new List<string>();
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && entry.Value is string value && key != RestartVariable)
            {
                environment.Add($"{key}={value}");
            }
        }

        environment.Add($"{RestartVariable}=1");
        environment.Sort(StringComparer.Ordinal);
        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            executablePath = "/proc/self/exe";
        }

        var executable = Marshal.StringToHGlobalAnsi(executablePath);
        using var argv = NativeVector.Create(arguments);
        using var envp = NativeVector.Create(environment);
        try
        {
            _ = Execve(executable, argv.Pointer, envp.Pointer);
            Console.Error.WriteLine($"greetingsd: the daemon could not restart with blocked VT signals ({Marshal.GetLastPInvokeError()}).");
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(executable);
        }
    }

    private static IntPtr AllocateSignalSet()
    {
        var set = Marshal.AllocHGlobal(SignalSetSize);
        var bytes = new byte[SignalSetSize];
        bytes[1] = 0x0A;
        Marshal.Copy(bytes, 0, set, SignalSetSize);
        return set;
    }

    private static bool ParsesBlocked(string line)
    {
        var value = line["SigBlk:".Length..].Trim();
        return ulong.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var mask) &&
            ((mask & SignalBlockMask) == SignalBlockMask);
    }

    private void Run()
    {
        NativeId = GetThreadId();
        ManagedThreadId = Environment.CurrentManagedThreadId;
        if (!BlockCurrentThread(out var previous) || !CurrentThreadBlocked())
        {
            Console.Error.WriteLine("greetingsd: the VT signal pump could not block its signals.");
            _stopping = true;
            _started.Set();
            _onFatal?.Invoke();
            return;
        }

        Marshal.FreeHGlobal(previous);
        var set = AllocateSignalSet();
        var info = Marshal.AllocHGlobal(SignalInfoSize);
        var signalDescriptor = -1;
        var wakeDescriptor = -1;
        try
        {
            signalDescriptor = SignalFd(-1, set, NonBlock | CloseOnExec);
            wakeDescriptor = EventFd(0, NonBlock | CloseOnExec);
            if (signalDescriptor < 0 || wakeDescriptor < 0)
            {
                Console.Error.WriteLine("greetingsd: the VT signal pump descriptors could not be created.");
                _stopping = true;
                _started.Set();
                _onFatal?.Invoke();
                return;
            }

            Volatile.Write(ref _signalDescriptor, signalDescriptor);
            Volatile.Write(ref _wakeDescriptor, wakeDescriptor);
            _started.Set();
            var descriptors = new PollFd[2];
            descriptors[0].Descriptor = signalDescriptor;
            descriptors[0].Events = PollIn;
            descriptors[1].Descriptor = wakeDescriptor;
            descriptors[1].Events = PollIn;
            while (!_stopping)
            {
                Drain();
                if (_stopping)
                {
                    break;
                }

                descriptors[0].Ready = 0;
                descriptors[1].Ready = 0;
                var ready = Poll(descriptors, 2, -1);
                if (ready < 0)
                {
                    var error = Marshal.GetLastPInvokeError();
                    if (error == Interrupted)
                    {
                        continue;
                    }

                    Console.Error.WriteLine($"greetingsd: the VT signal pump failed ({error}).");
                    _stopping = true;
                    _onFatal?.Invoke();
                    break;
                }

                if ((descriptors[0].Ready & PollIn) != 0)
                {
                    DrainSignals(signalDescriptor, info);
                }

                if ((descriptors[1].Ready & PollIn) != 0)
                {
                    DrainWake(wakeDescriptor);
                }
                else if ((descriptors[1].Ready & (PollError | PollHangUp | PollInvalid)) != 0)
                {
                    Console.Error.WriteLine("greetingsd: the VT signal pump wake descriptor failed.");
                    _stopping = true;
                    _onFatal?.Invoke();
                    break;
                }
            }
        }
        finally
        {
            Volatile.Write(ref _signalDescriptor, 0);
            Volatile.Write(ref _wakeDescriptor, 0);
            if (signalDescriptor >= 0)
            {
                _ = Close(signalDescriptor);
            }

            if (wakeDescriptor >= 0)
            {
                _ = Close(wakeDescriptor);
            }

            FailPending();
            Marshal.FreeHGlobal(set);
            Marshal.FreeHGlobal(info);
        }
    }

    private void Wake()
    {
        var descriptor = Volatile.Read(ref _wakeDescriptor);
        if (descriptor <= 0)
        {
            return;
        }

        ulong one = 1;
        _ = Write(descriptor, ref one, sizeof(ulong));
    }

    private void DrainSignals(int descriptor, IntPtr info)
    {
        while (true)
        {
            var read = Read(descriptor, info, SignalInfoSize);
            if (read < 0)
            {
                if (Marshal.GetLastPInvokeError() == Interrupted)
                {
                    continue;
                }

                return;
            }

            if (read < SignalInfoSize)
            {
                return;
            }

            var signal = Marshal.ReadInt32(info);
            if (signal == ReleaseSignal)
            {
                Acknowledge(1);
            }
            else if (signal == AcquireSignal)
            {
                Acknowledge(2);
            }
        }
    }

    private static void DrainWake(int descriptor)
    {
        var buffer = Marshal.AllocHGlobal(sizeof(ulong));
        try
        {
            _ = Read(descriptor, buffer, sizeof(ulong));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private void Acknowledge(int allow)
    {
        if (_acknowledge(allow))
        {
            return;
        }

        if (!_acknowledge(allow))
        {
            Console.Error.WriteLine($"greetingsd: the VT acknowledge {allow} was refused.");
        }
    }

    private void Drain()
    {
        while (true)
        {
            Request? request;
            lock (_gate)
            {
                request = _requests.Count > 0 ? _requests.Dequeue() : null;
            }

            if (request is null)
            {
                return;
            }

            bool result;
            try
            {
                result = request.Work();
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"greetingsd: a VT pump request failed ({exception.GetType().Name}).");
                result = false;
            }

            _ = request.Completion.TrySetResult(result);
        }
    }

    private void FailPending()
    {
        while (true)
        {
            Request? request;
            lock (_gate)
            {
                request = _requests.Count > 0 ? _requests.Dequeue() : null;
            }

            if (request is null)
            {
                return;
            }

            _ = request.Completion.TrySetResult(false);
        }
    }

    private sealed record Request(Func<bool> Work, TaskCompletionSource<bool> Completion);

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd
    {
        public int Descriptor;

        public short Events;

        public short Ready;
    }

    [DllImport("libc", EntryPoint = "pthread_sigmask")]
    private static extern int PthreadSignalMask(int how, IntPtr set, IntPtr previous);

    [DllImport("libc", EntryPoint = "signalfd", SetLastError = true)]
    private static extern int SignalFd(int descriptor, IntPtr set, int flags);

    [DllImport("libc", EntryPoint = "eventfd", SetLastError = true)]
    private static extern int EventFd(uint initial, int flags);

    [DllImport("libc", EntryPoint = "poll", SetLastError = true)]
    private static extern int Poll([In, Out] PollFd[] descriptors, nuint count, int timeout);

    [DllImport("libc", EntryPoint = "read", SetLastError = true)]
    private static extern nint Read(int descriptor, IntPtr buffer, nuint count);

    [DllImport("libc", EntryPoint = "write", SetLastError = true)]
    private static extern nint Write(int descriptor, ref ulong value, nuint count);

    [DllImport("libc", EntryPoint = "close")]
    private static extern int Close(int descriptor);

    [DllImport("libc", EntryPoint = "gettid")]
    private static extern int GetThreadId();

    [DllImport("libc", EntryPoint = "execve", SetLastError = true)]
    private static extern int Execve(IntPtr path, IntPtr arguments, IntPtr environment);
}
